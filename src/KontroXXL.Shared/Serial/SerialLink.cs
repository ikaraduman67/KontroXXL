using System;
using System.IO.Ports;
using System.Threading;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Serial;

namespace KontroXXL.Shared.Serial
{
    /// <summary>
    /// Seri bağlantıyı kendi başına ayakta tutar. v2'de (A2) port bir kez açılıyordu;
    /// Arduino çıkarılınca uygulama sessizce ölüyordu.
    /// </summary>
    /// <remarks>
    /// 2026-09-04 CANLI HATA — okuma NEDEN kendi thread'inde ve SENKRON:
    /// Eskiden okuma <c>_port.BaseStream.ReadAsync(...)</c> ile bir ThreadPool
    /// devamlilik zincirinde yapiliyordu. Windows'ta seri portun okumasi ORTAK
    /// (overlapped) G/C'dir ve isletim sistemi bekleyen bir okumayi, onu BASLATAN
    /// thread sonlandiginda iptal eder. ThreadPool thread'i geri donusturuldugu anda
    /// okuma "The I/O operation has been aborted because of either a thread exit or an
    /// application request." (ERROR_OPERATION_ABORTED) ile duserdi. Sonuc: port aciliyor,
    /// AYNI SANIYE kopuyor, 2 saniye sonra tekrar — sonsuz acil-kop dongusu
    /// (app.log'da 822 kayit) ve LCD hicbir zaman kararli veri gormuyordu.
    /// OLCUM: ayni porttan SENKRON okuyan bagimsiz bir istemci 26 saniye kesintisiz
    /// calisti; yani donanim/surucu saglamdi, hata bizim okuma modelimizdeydi.
    /// Bu yuzden okuma artik OMRU BOYUNCA yasayan tek bir adanmis thread'de, senkron
    /// yapiliyor: okumayi baslatan thread okuma bitene kadar yasiyor.
    ///
    /// Faz L1 (2026-09-14): sinif WinApp'ten <c>KontroXXL.Shared</c>'a TASINDI ve
    /// Windows'a ozgu TEK parcasi (WMI ile COM portu bulma) disari cikarildi. Port
    /// SECIMI artik <c>resolvePort</c> ile enjekte edilir: Windows tarafi WMI
    /// cozumleyicisini, Linux tarafi <c>/dev/serial/by-id</c> cozumleyicisini verir.
    /// Ustteki Windows dersi Linux'ta da gecerli degil ama tek kod olarak korunur —
    /// iki platform ayni okuma modelini paylasir, ikinci bir kopya yoktur.
    /// </remarks>
    public sealed class SerialLink : IDisposable
    {
        const int ReconnectBaseDelayMs = 2000;
        const int ReconnectMaxDelayMs = 30000;
        const int ReadBufferSize = 256;

        // Senkron okumanin iptal bayragini ne siklikta gorecegi. Kisa tutulur ki
        // Stop() beklemede takilmasin; timeout normal bir olaydir, hata degil.
        const int ReadTimeoutMs = 500;

        readonly ILog _log;
        readonly Func<string> _resolvePort;     // config + platform kesfi, anlik okunur
        readonly Func<int> _baud;
        readonly SerialLineBuffer _lineBuffer = new();
        readonly object _writeGate = new();
        readonly SerialReconnectPolicy _reconnect =
            new SerialReconnectPolicy(ReconnectBaseDelayMs, ReconnectMaxDelayMs);

        CancellationTokenSource _cts;
        SerialPort _port;
        Thread _loop;
        string _lastOpenError = "";

        public event Action<string> LineReceived;
        public event Action Connected;

        public bool IsConnected => _port != null && _port.IsOpen;
        public string CurrentPort { get; private set; }

        /// <param name="resolvePort">
        /// Acilacak port adini/yolunu dondurur; uygun bir aday yoksa null ya da bos.
        /// HER denemede yeniden cagrilir — kablo baska bir porta takilirsa yakalanir.
        /// </param>
        public SerialLink(ILog log, Func<string> resolvePort, Func<int> baud)
        {
            _log = log ?? NullLog.Instance;
            _resolvePort = resolvePort ?? (() => null);
            _baud = baud ?? (() => 115200);
        }

        public void Start()
        {
            if (_loop != null) return;
            _cts = new CancellationTokenSource();

            // ADANMIS thread — ThreadPool DEGIL. Bekleyen seri okuma onu baslatan
            // thread'in omrune bagli (bkz. sinif aciklamasi).
            _loop = new Thread(() => Run(_cts.Token))
            {
                IsBackground = true,
                Name = "KontroXXL.SerialLink"
            };
            _loop.Start();
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }

            // Takili bir okumayi gercekte cozen sey portun dispose edilmesidir.
            // Beklemeden ONCE kapat, yoksa cikista UI ReadTimeout kadar donuyor.
            ClosePort();

            try { _loop?.Join(3000); } catch { }
            _loop = null;
        }

        public void Send(string msg)
        {
            lock (_writeGate)
            {
                var p = _port;
                if (p == null || !p.IsOpen) return;
                try { p.Write(msg + "\n"); }
                catch (Exception ex) { _log.Debug("Seri yazma hatasi: " + ex.Message); ClosePort(); }
            }
        }

        void Run(CancellationToken ct)
        {
            var buffer = new byte[ReadBufferSize];

            while (!ct.IsCancellationRequested)
            {
                if (!IsConnected)
                {
                    if (!TryOpen())
                    {
                        Backoff("port acilamadi (" + _lastOpenError + ")", ct);
                        continue;
                    }
                    _reconnect.OnConnected();
                    Connected?.Invoke();
                }

                try
                {
                    // SENKRON okuma, bu adanmis thread'in uzerinde. ReadTimeout dolarsa
                    // TimeoutException gelir — bu NORMALDIR, sadece iptal bayragini
                    // kontrol edip devam ederiz; baglanti kopmus sayilmaz.
                    int n = _port.Read(buffer, 0, buffer.Length);
                    if (n <= 0) continue;

                    foreach (string line in _lineBuffer.Feed(buffer.AsSpan(0, n)))
                    {
                        try { LineReceived?.Invoke(line); }
                        catch (Exception ex) { _log.Error("Seri satir isleme hatasi", ex); }
                    }
                }
                catch (TimeoutException) { /* veri yok; kopma degil */ }
                catch (Exception ex)
                {
                    // Stop() portu dispose ettiginde de buraya duseriz; o bir hata degil.
                    if (ct.IsCancellationRequested) break;

                    ClosePort();
                    Backoff(ex.Message, ct);
                }
            }

            ClosePort();
        }

        /// <summary>
        /// Basarisiz denemeyi politikaya bildirir, kararina gore loglar ve bekler.
        /// </summary>
        /// <remarks>
        /// Gecikme ve log kismasi kararlari <see cref="SerialReconnectPolicy"/> icinde,
        /// birim testleriyle. Burasi yalnizca o karari uygular: ayni hata art arda
        /// tekrarlarken loga tek satir yazilir, gecikme ustel olarak buyur.
        /// </remarks>
        void Backoff(string error, CancellationToken ct)
        {
            var decision = _reconnect.OnFailure(error);
            if (decision.ShouldLog) _log.Info(decision.Message);
            else _log.Debug("Seri yeniden deneme #" + _reconnect.ConsecutiveFailures +
                            " (" + decision.DelayMs + " ms): " + error);
            Sleep(decision.DelayMs, ct);
        }

        static void Sleep(int ms, CancellationToken ct)
        {
            try { ct.WaitHandle.WaitOne(ms); } catch { }
        }

        bool TryOpen()
        {
            string target;
            try { target = _resolvePort(); }
            catch (Exception ex) { _lastOpenError = "port cozumlenemedi: " + ex.Message; return false; }

            if (string.IsNullOrEmpty(target)) { _lastOpenError = "uygun port bulunamadi"; return false; }

            SerialPort p = null;
            try
            {
                p = new SerialPort(target, _baud())
                {
                    DtrEnable = true,
                    RtsEnable = true,
                    ReadTimeout = ReadTimeoutMs
                };
                p.Open();
                _port = p;
                CurrentPort = target;
                _lineBuffer.Reset();
                _lastOpenError = "";
                _log.Info($"Seri port acildi: {target} @ {_baud()} baud");
                return true;
            }
            catch (Exception ex)
            {
                // Acilamayan port nesnesi sizmasin — bu yol 2 saniyede bir tekrarlaniyor.
                try { p?.Dispose(); } catch { }
                _lastOpenError = ex.Message;
                _log.Debug($"Seri port acilamadi ({target}): {ex.Message}");
                return false;
            }
        }

        /// <summary>Platform cozumleyicilerinin kullandigi guvenli port listesi.</summary>
        public static string[] SafePortNames()
        {
            try { return SerialPort.GetPortNames(); } catch { return Array.Empty<string>(); }
        }

        void ClosePort()
        {
            lock (_writeGate)
            {
                var p = _port;
                _port = null;
                if (p == null) return;
                try { p.Dispose(); } catch { }
                _lineBuffer.Reset();
            }
        }

        public void Dispose() { Stop(); _cts?.Dispose(); }
    }
}
