# KontroXXL 2.2.2 - Durum Raporu 🚀

> **2026-09-14:** Windows makinesi emekli oldu. Ana bilgisayar artık Ubuntu; uygulama
> başsız bir systemd kullanıcı servisi (`kontroxxl.service`). Ayrıntı: `HANDOFF.md`.

## 🚨 KRİTİK DÜZELTMELER (TAMAMLANDI)

- [x] **Açılmama Sorunu Çözüldü:** Uygulamanın arka planda asılı kalmasını ve port çakışmalarını önlemek için **Single Instance (Mutex)** yapısı eklendi.
- [x] **Premium Tactical UI:** Dashboard tamamen baştan tasarlandı. Kenarlıksız (borderless) form, yan menü navigasyonu, neon glow efektleri ve modern taktikal fontlar (Impact/Segoe UI Semibold) eklendi.
- [x] **Bağımsız Çalışma:** Arduino veri akışı artık Dashboard açık olmasa bile Tray üzerinden kesintisiz devam ediyor.
- [x] **Kalıcı Veri:** Kısayollar ve son bilinen NAS istatistikleri `config.json` içerisinde önbelleğe alınıyor. Bu önbellek yalnızca **LCD** için açılışta doğrudan kullanılıyor (`BuildViewData`); **WinForms dashboard'u** önbelleği açılışta okumuyor — donutlar ilk telemetri tick'ine kadar 0 gösteriyor (bkz. `DOCS.md` §7).
- [x] **Türkçe Karakter Fix:** Uygulama ve kısayol isimleri LCD'ye gönderilmeden önce `KontroXXL.Core.Lcd.LcdText.Sanitize` ile ASCII (İngilizce) formatına normalize ediliyor — 12 Türkçe harf birebir karşılıkla değiştiriliyor, uzunluk korunuyor.

## ⚠️ ARDUINO & GÜÇ YÖNETİMİ

- [x] **Otomatik Kapanma/Açılma:** Bilgisayar uyku moduna geçtiğinde (`PowerModeChanged`/Suspend) veya oturum kapatıldığında (`SessionEnding`, `SessionEnded`) Arduino'ya `shutdown` sinyali gönderiliyor; LCD kararıyor ve "SYSTEM OFF" moduna geçiyor. **Not:** ekran kilitlendiğinde (`SessionSwitch`/`SessionLock`) bu sinyal gönderilmiyor — o olay hiçbir yerde dinlenmiyor.
- [x] **Bağlantı Kontrolü:** Arduino artık "ESTABLISHING..." (Bağlanıyor) modunda başlıyor ve PC'den ilk veriyi alana kadar bekliyor.
- [x] **Otomatik Dashboard (2026-09-04, F4-2 ile kapandı):** Dashboard artık esnek. `MainForm.cs`'deki `MinimumSize = MaximumSize` kilidi kaldırıldı; kenar/köşe tutamakları (WM_NCHITTEST), Büyüt/Geri Al düğmesi ve her Resize'da yeniden üretilen yuvarlak köşe var. **Avalonia'ya geçilmedi** — D1 kararı (ii) WinForms hafif fix çıktı. Ayrıntı aşağıdaki "Dashboard Yeniden Boyutlandırma" maddesinde.

---

## 🐧 FAZ L1 — LINUX'A TAŞIMA (2026-09-14, TAMAMLANDI)

- [x] **Başsız Linux servisi:** `src/KontroXXL.Linux` (net10.0). Windows tepsi
  uygulamasının dört zamanlayıcı döngüsü beş `BackgroundService`'e dönüştü (PC telemetri,
  NAS anketi, LCD çizim + seri, config flush, uyku izleyici). LCD durumunun tek sahibi
  var (Windows'taki "yalnızca UI thread'i" kuralının Linux karşılığı): seri okuma kendi
  adanmış thread'inde kalıyor, satırları sınırlı bir kanaldan LCD döngüsüne bırakıyor.
- [x] **"Taşı, kopyalama":** yeni `src/KontroXXL.Shared` katmanı. `AppConfig`, `SerialLink`
  ve TrueNAS REST istemcisi WinApp'ten **taşındı**, eski dosyalar silindi. Core'a
  `LcdPainter`, `LcdAnimator`, `LcdMenuLayout`, `ShortcutCommand`, yedi telemetri
  ayrıştırıcısı ve `SerialPortResolver` eklendi. `ArchitectureTests` katman kuralı korundu.
- [x] **İki kırmızı test yeşile döndü** (`AppPaths`, `RollingFileLogger` rotasyon yeniden
  denemesi). İkisi de Windows varsayımıydı; düzeltmeler platform bağımsız. Rotasyon testi
  mutasyonla doğrulandı.
- [x] **XDG yolları:** config `~/.config/KontroXXL`, log ve sır `~/.local/state/KontroXXL`.
  Windows yolu (`%APPDATA%`) birebir korundu.
- [x] **API anahtarı:** `secret-tool` varsa anahtar zinciri, yoksa **0600** dosya.
  `config.json`'da anahtar değil işaret duruyor. Windows'tan gelen DPAPI blob'u
  çözülemediğinde **üzerine yazılmıyor** (Faz 2 dersi).
- [x] **Kısayollar:** `/bin/sh -c`. Liste boşsa SHORTCUTS menüde görünmüyor, numaralandırma
  kapanıyor. Gerçek donanımda doğrulandı.
- [x] **Kurulum:** `installer/install-linux.sh` (self-contained publish + systemd kullanıcı
  birimi), `uninstall-linux.sh` (**kullanıcı verisini silmez**). Gerçekten koşturuldu.
- [x] **Canlı doğrulama:** LCD gerçek CPU/RAM/GPU/NAS verisini gösteriyor; 95 sn'de 1 port
  açılması, **0 kopma**, 0 NAS hatası; servis 4 saat kesintisiz ayakta. NAS **canlı**
  doğrulandı (`192.168.50.163`: 2 havuz, 24 uygulama, gerçek uptime).

### Faz L1'de DOĞRULANMAYANLAR
- [ ] **Encoder ve geri tuşuna fiziksel basış** — menü akışı birim testli, olay yolu
  sentetik olaylarla gerçek donanımda sürüldü, ama düğmelere basılmadı.
- [ ] **`wpctl set-volume`** — yalnızca encoder çevrilince tetikleniyor, canlı sürülmedi.
- [ ] **Uyku/uyanma** — `gdbus monitor` bağlandı, makine uyutulmadı.
- [ ] **NAS güç/uygulama komutları** — REST çağrıları taşındı ama canlı denenmedi.
- [ ] **`KontroXXL_WinApp` çalışma zamanı** — Linux'ta derleniyor (0 uyarı/0 hata),
  hiç çalıştırılmadı. Windows makinesi yoksa bu borç kapanmaz; arşive alınması makul.
- [ ] **`loginctl enable-linger`** yapılmadı (sudo ister): oturum kapanınca servis durur.
- [ ] **Uzun süreli bellek**: 4 saatte 48 MB → 89 MB. Günlerce sonra tekrar bakılmalı.

## 🎯 SIRADAKI — Faz L2 (öneri)
- [ ] **L1.5 (küçük):** linger, gerçek uyku kilidi (`Inhibit()`), bellek eğrisi, encoder'ın
  fiziksel doğrulaması.
- [ ] **Alarm bildirimi:** `notify-send` ucu. `AlertNotificationPolicy` zaten Core'da ve
  platformdan bağımsız; yalnızca gösterim ucu yazılacak. GUI'den bağımsız, bugün değerli.
- [ ] **Avalonia dashboard:** `MainForm`'un 1503 satırı taşınmaz, yeniden yazılır; veri
  akışı zaten `Shared`'da. **Açık tasarım kararı:** iki süreç aynı seri portu açamaz —
  GUI porta dokunmamalı, LCD'nin sahibi servis kalmalı. Detay `HANDOFF.md`.
- [ ] **Velopack Linux'a taşınmasın** (öneri): kurulum zaten tek komut ve sudo'suz.

---

## 🛠️ GELECEK PLANLARI (TODO)

- [x] **NAS Alert Bildirimleri (Faz 4 — F4-1 tamamlandı):** Yeni TrueNAS uyarıları artık Windows tepsi balonu olarak da çıkıyor. Karar mantığı Core'da test edilebilir bir politikada: `AlertNotificationPolicy` (kimlik tabanlı takip, `level` eşiği, açılışta taban alma, kısma). Ayarlar → "NAS uyarılarını bildir" ile kapatılabilir; balona tıklamak NAS sekmesini açar.
- [x] **Config Şifreleme (Faz 2 — tamamlandı):** API anahtarı DPAPI ile şifreleniyor (`TruenasApiKeyProtected`); mevcut düz metin anahtar ilk açılışta bir kez göç ettiriliyor. Çözülemezse Ayarlar'da uyarı çıkar.
- [x] **Versiyon Kontrolü (Faz 2 — tamamlandı):** Velopack entegre; tray → "Güncellemeleri Denetle", `installer/pack.ps1` kurulum paketi üretiyor. `UpdateFeedUrl` Task 7'de dolduruldu. **v2.2.0 YAYINLANDI** (2026-09-04): 6 varlık, draft/prerelease **false**, depo public. Feed anonim olarak okunabiliyor — uygulamanın kendi `GithubSource` çağrısıyla doğrulandı. **Kalan:** GUI'den güncelleme tıklaması ve 2.2.1 ile ikinci tur (çalışan eski kopyanın kapatılması gerekiyor), `PLAN-faz4.md` §5.3.
- [x] **Arduino seri port döngüsü + sayfa yerleşimi (2026-09-04, v2.2.2):** Seri port her ~2 sn açılıp kopuyordu (822 kayıt) çünkü okuma ThreadPool devamlılığında yapılıyordu ve Windows bekleyen seri okumayı onu başlatan thread ölünce iptal ediyor; okuma artık kendi thread'inde ve senkron, yeniden deneme üstel geri çekilmeli (`SerialReconnectPolicy`, Core). Ölçüm: 75 sn'de 0 kopma. Ayrıca `Dock.Top` tersliği yüzünden NAS Dashboard ve NAS Apps sayfaları başaşağı görünüyordu (`DockTopStack`, Core); sürüm rozeti sabit "v2.0" yerine assembly sürümünden okunuyor.
- [x] **API anahtarı çökmesi (F4-5 — 2026-09-04, v2.2.1):** Yapıştırılan TrueNAS anahtarındaki satır sonu `AuthenticationHeaderValue`'yu fırlatıyor, istisna `TrayApplicationContext` kurucusunda atıldığı için uygulama **hiç açılmıyordu**. Anahtar artık girişte ve okumada `ApiKeyPolicy` ile normalize ediliyor; kullanılamaz anahtar yalnızca NAS modülünü susturuyor (tepsi + Arduino/LCD + Ayarlar yaşıyor), kurucu yine de düşerse güvenli mod tepsi ikonu bırakıyor. Anahtar yok/geçersizken NAS'a istek atılmıyor (sessiz 401 döngüsü kalktı); durum tepsi ipucunda ve Ayarlar'da yazılı.
- [x] **Dashboard Yeniden Boyutlandırma (Faz 4 — F4-2 tamamlandı):** D1 kararı **(ii) WinForms hafif fix** çıktı, Avalonia'ya geçilmedi. Pencere artık esniyor: kenar/köşe tutamakları (WM_NCHITTEST), Büyüt/Geri Al düğmesi, her Resize'da yeniden üretilen yuvarlak köşe. İçerik de büyüyor (ağ grafikleri, havuz/uyarı/servis listeleri, NAS özet paneli). En küçük boyut 1000x680; 1000x680'de görünüm birebir aynı.

---
**Teknik Not (Windows):** `net8.0-windows`, framework-bağımlı (`installer/publish.ps1`), Velopack paketi. Loglar `%APPDATA%\KontroXXL\app.log`.

**Teknik Not (Linux, güncel ana bilgisayar):** `KontroXXL.Linux` `net10.0` hedefler ve
self-contained `linux-x64` olarak `~/.local/opt/KontroXXL`'e yayınlanır. Core/Shared
`net8.0` kaldığı için o testler `DOTNET_ROLL_FORWARD=Major` ile koşar (makinede .NET 8
runtime yok). Log `~/.local/state/KontroXXL/app.log`. Test: **401 yeşil**.

**Faz 4 planı:** `PLAN-faz4.md` (öncelikler, Avalonia vs WinForms karar analizi, release akışı).
