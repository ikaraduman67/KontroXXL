# KontroXXL Faz L1 — Başsız Linux Servisi (Implementation Plan)

**Goal:** Windows makinesi artık yok. KontroXXL'in LCD/encoder tarafı bu Ubuntu masaüstünde
(GNOME/Wayland) başsız bir systemd **kullanıcı** servisi olarak çalışsın; Core'daki
biçimlendirme/menü/politika sınıfları AYNEN kullanılsın, hiçbir mantık kopyalanmasın.

**Karar (bağlayıcı, kullanıcıdan):** yeni ana bilgisayar `net10.0`. .NET 8 runtime YOK,
SDK 10.0.112 var. Mevcut `net8.0` testleri `DOTNET_ROLL_FORWARD=Major` ile koşuyor.

**Spec kaynağı:** bu dosya (Faz L1'in ayrı spec'i yok; `docs/superpowers/specs/2026-09-01-kontroxxl-v3.md`
§4.1 katmanlama kuralı ve `2026-09-02-kontroxxl-faz2.md` §8.9 tek-sürüm kuralı yürürlükte).

---

## Global Constraints

- `KontroXXL.Core` hedefi **`net8.0` kalır** (değiştirmeye gerek yok: `net10.0` bir uygulama
  `net8.0` kütüphaneye sorunsuz referans verir). `ArchitectureTests` yasak listesi korunur:
  `System.Windows.Forms`, `System.IO.Ports`, `System.Management`, `Microsoft.Win32.Registry`,
  `AudioSwitcher.*`, `Avalonia`.
- **Yeni katman `KontroXXL.Shared`** (`net8.0;net10.0`): Core'un alamadığı ama platformdan
  bağımsız olan her şey (Newtonsoft'a bağlı `AppConfig`, `System.IO.Ports`'a bağlı `SerialLink`,
  TrueNAS REST istemcisi). Arch kuralı Shared'a uygulanmaz; Core'a sızma olmaz.
- `KontroXXL.Linux` hedefi **`net10.0`**, `OutputType=Exe`, `Nullable=enable`,
  `TreatWarningsAsErrors=true`.
- LCD'ye giden her satır tam **16 karakter**; seri protokol DONMUŞ
  (`L0=`/`L1=`/`B1=`/`CLR`/`ON`/`OFF` ↔ `EV:UP`/`EV:DN`/`EV:CLICK`/`EV:BACK`/`CMD:READY`).
  **Arduino firmware'i bu fazda değiştirilmez.**
- **Faz 2 dersi (ihlal edilemez):** kurtarılabilir kullanıcı verisi koşulsuz otomatik yazımla
  yok edilmez. Çözülemeyen `TruenasApiKeyProtected` üzerine boş değer YAZILMAZ.
- Seri okuma **kendi adanmış thread'inde ve senkron** kalır (2026-09-04 Windows dersi).
  Linux'ta aynı hata sınıfı yok ama model tek yerde, tek kod olarak korunur.
- `dotnet build`/`dotnet test` komutlarının hepsi `DOTNET_ROLL_FORWARD=Major` ile koşar
  (net8.0 çıktıları için). `net10.0` projeler doğal koşar.
- Kod tanımlayıcıları İngilizce; yorum, log ve doküman metni Türkçe. Commit mesajları İngilizce.
- `push` YOK, `main`'e merge YOK.

## Ölçülmüş ortam gerçekleri (varsayım değil)

| Şey | Ölçüm |
|---|---|
| SDK | `10.0.112`, runtime yalnız `Microsoft.NETCore.App 10.0.12` |
| Arduino | `/dev/ttyUSB0`, mod `crw-rw-rw-` (dialout üyeliği GEREKMİYOR) |
| by-id | `usb-1a86_USB2.0-Serial-if00-port0` — **"CH340" metni YOK**, VID `1a86` var |
| GPU | `nvidia-smi ... → "0, 35, 43"` |
| Ses | `wpctl get-volume @DEFAULT_AUDIO_SINK@ → "Volume: 0.81"` |
| `secret-tool` | **KURULU DEĞİL** → anahtar 0600 dosyaya yazılacak |
| D-Bus araçları | `busctl`, `gdbus` var; `systemctl --user` var |
| Varsayılan rota | `enp42s0` (`/proc/net/route`'tan okunacak, `ip` çağrılmayacak) |
| NAS | `192.168.50.163` ping'liyor, 443 açık |
| Test tabanı | 293 test, **291 yeşil / 2 kırmızı** (ikisi de Windows varsayımı) |

---

## File Structure

**Oluşturulacak:**

| Dosya | Sorumluluk |
|---|---|
| `src/KontroXXL.Core/Telemetry/ProcStatParser.cs` | `/proc/stat` iki örnek → CPU % |
| `src/KontroXXL.Core/Telemetry/MemInfoParser.cs` | `/proc/meminfo` → RAM % |
| `src/KontroXXL.Core/Telemetry/CpuFrequencyParser.cs` | `cpuinfo`/`scaling_cur_freq` → GHz |
| `src/KontroXXL.Core/Telemetry/NvidiaSmiParser.cs` | `nvidia-smi` CSV → yük/sıcaklık/fan |
| `src/KontroXXL.Core/Telemetry/WpctlVolumeParser.cs` | `wpctl get-volume` → %, mute; set argümanı |
| `src/KontroXXL.Core/Telemetry/NetworkThroughput.cs` | bayt sayacı farkı → Mbps |
| `src/KontroXXL.Core/Telemetry/ProcNetRouteParser.cs` | `/proc/net/route` → varsayılan arayüz |
| `src/KontroXXL.Core/Serial/SerialPortResolver.cs` | config/by-id/ttyUSB → açılacak yol |
| `src/KontroXXL.Core/Lcd/LcdPainter.cs` | kare → seri komut farkı (L0/L1/B1 diff) |
| `src/KontroXXL.Core/Lcd/LcdAnimator.cs` | kaydırma sayacı + alarm ticker ömrü (zaman enjekte) |
| `src/KontroXXL.Core/Lcd/LcdMenuLayout.cs` | menüde hangi girdiler var (boş kısayol = gizli) |
| `src/KontroXXL.Shared/Configuration/AppConfig.cs` | **WinApp'ten TAŞINDI** (Models.cs) |
| `src/KontroXXL.Shared/Serial/SerialLink.cs` | **WinApp'ten TAŞINDI**, port çözümü enjekte |
| `src/KontroXXL.Shared/Nas/TruenasClient.cs` | **WinApp'ten TAŞINDI** (REST + JSON ayrıştırma) |
| `src/KontroXXL.Linux/**` | Host, 4 BackgroundService, /proc okuyucuları, sır deposu |
| `installer/install-linux.sh`, `uninstall-linux.sh` | self-contained publish + systemd user unit |
| `tests/.../Telemetry/*Tests.cs`, `Lcd/LcdPainterTests.cs`, ... | yeni birim testler |

**Değiştirilecek:** `AppPaths.cs` (+XDG), `AppPathsTests.cs`, `RollingFileLoggerTests.cs`,
`LcdFormatter.cs`/`LcdMenuModel.cs` (layout parametresi, varsayılan davranış AYNEN korunur),
`KontroXXL.sln`, `KontroXXL_WinApp.csproj` + `TrayApplicationContext.cs` + `MainForm.cs`
(taşınan sınıflara referans), `README.md`, `HANDOFF.md`, `TODO.md`.

**Silinecek:** `src/KontroXXL_WinApp/Models.cs`, `src/KontroXXL_WinApp/SerialLink.cs` (taşındı).

---

## Task 1 — İki kırmızı Core testini platform bağımsız yap

- [x] `AppPaths`: `Root` (config) yanına **`StateRoot`** ve `LogDir` alanları. Windows'ta eski
      davranış birebir (`%APPDATA%\KontroXXL`, `logs/app.log`). Linux'ta
      `$XDG_CONFIG_HOME/KontroXXL` ?? `~/.config/KontroXXL`, log
      `$XDG_STATE_HOME/KontroXXL` ?? `~/.local/state/KontroXXL/app.log`.
- [x] `AppPathsTests.Config_and_logs_have_the_expected_names`: sabit `\` yerine `Path.Combine`.
      **Ne yakalar:** yol birleştirmenin ayırıcı hatası (dosya adları hâlâ birebir doğrulanır).
- [x] YENİ testler: `ForCurrentUser` Linux'ta XDG'ye uyar; `XDG_CONFIG_HOME` doluyken ona,
      boşken `~/.config`'e gider; log kökü config kökünden AYRI.
- [x] `RollingFileLoggerTests.Retries_rotation_...`: Windows'a özgü zorunlu dosya kilidi yerine
      **`app.1.log` adında bir DİZİN** ile rotasyonu engelle (her iki platformda da `File.Move`
      hedefi dizin olduğu için patlar). **Ne yakalar:** rotasyon başarısız olduğunda `_size`
      sıfırlanırsa, engel kalkınca tek satırlık yazımda rotasyon tetiklenmez → test kırmızı.
- [x] `DOTNET_ROLL_FORWARD=Major dotnet test` → **293/293 yeşil**.

## Task 2 — `KontroXXL.Shared` katmanı (TAŞIMA, kopyalama değil)

- [x] `src/KontroXXL.Shared` projesi (`net8.0;net10.0`, Newtonsoft, ref Core).
- [x] `AppConfig`/`ShortcutItem`/`SecretApplyResult` → `Models.cs`'ten TAŞINIR, namespace
      `KontroXXL.Shared.Configuration`. `Models.cs` SİLİNİR.
- [x] `SerialLink` → TAŞINIR; WMI'ye bağlı `DetectArduinoPort`/`ResolvePort` dışarı çıkar,
      ctor `Func<string?> resolvePort` alır. WinApp'te `WindowsSerialPortResolver` kalır.
- [x] `TruenasClient` → `TrayApplicationContext`'teki REST/JSON gövdesi TAŞINIR
      (`PollAsync`, `FetchCatalogAsync`, `AppActionAsync`, `PowerAsync`, `ServiceActionAsync`,
      `DismissAlertsAsync`, `ToNasAlerts`). WinApp bunları çağırır, kendi kopyasını tutmaz.
- [x] WinApp `-p:EnableWindowsTargeting=true` ile Linux'ta **derlenerek** doğrulanır
      (bu makinede ÇALIŞTIRILAMAZ — HANDOFF'a yazılır).

## Task 3 — Core telemetri ayrıştırıcıları (TDD)

- [x] Her ayrıştırıcı için gerçek örnek çıktıyla test (bu makinenin `/proc`, `nvidia-smi`,
      `wpctl` çıktıları teste gömülür), sonra implementasyon.
- [x] Kenar durumlar: sayaç sıfırlanması, `dt<=0`, `[N/A]`, çok GPU'lu satır, `MemAvailable`
      yoksa `MemFree+Buffers+Cached`, `00000000` hedefli birden çok rota (en düşük metrik).

## Task 4 — LCD çizim katmanı (TDD)

- [x] `LcdPainter`: `lastL0/lastL1` farkı, `B1=` anahtarı, `forced` davranışı, `Reset()`.
- [x] `LcdAnimator`: 400 ms kaydırma, 300 ms ticker kaydırma, ticker ömrü — zaman parametre.
- [x] `LcdMenuLayout`: boş kısayolda SHORTCUTS menüden düşer, numaralandırma kayar.
      `LcdMenuModel.Apply`/`LcdFormatter.Render` **varsayılanı tam layout** → Windows davranışı
      ve mevcut 293 test aynen geçer.

## Task 5 — `KontroXXL.Linux` uygulaması

- [x] `Program.cs`: `Host.CreateApplicationBuilder`, `AddHostedService` × 4 (+ uyku izleyici).
- [x] `AppState`: telemetri + NAS + `LcdMenuState` tek kilit altında; yazan/okuyan servisler.
- [x] `PcTelemetryService` (`PcIntervalMs`), `NasPollService` (`NasIntervalMs`),
      `LcdRenderService` (`LcdIntervalMs`), `SerialReaderService` (kendi thread'i),
      `ConfigFlushService` (`ConfigFlushIntervalMs`).
- [x] Sır: `secret-tool` varsa oraya, yoksa `0600` dosya (`~/.local/state/KontroXXL/apikey`).
      **Çözülemeyen anahtarın üzerine boş yazılmaz** (Faz 2 dersi, `ApplyProtection` kuralı).
- [x] SIGTERM/SIGINT → `SendGoodbye()` + port kapat. `PrepareForSleep` D-Bus ile denenir;
      olmazsa HANDOFF'a yazılır.
- [x] SHORTCUTS → `/bin/sh -c <komut>`.

## Task 6 — Kurulum

- [x] `installer/install-linux.sh`: `dotnet publish -r linux-x64 --self-contained` →
      `~/.local/opt/KontroXXL/`, `~/.config/systemd/user/kontroxxl.service`,
      `systemctl --user daemon-reload && enable --now`.
- [x] `installer/uninstall-linux.sh`: servisi durdur/disable, birim ve opt dizinini sil,
      **`~/.config/KontroXXL` ve `~/.local/state/KontroXXL` DOKUNULMAZ** (Faz 2 kuralı).

## Task 7 — Gerçek donanım doğrulaması (kanıt zorunlu)

- [x] `dotnet run --project src/KontroXXL.Linux`, ≥60 sn, seri trafiği loglanır; CPU/RAM/GPU
      sayfalarının gerçek değerleri log alıntısıyla HANDOFF'a girer.
- [x] Encoder olayları elle üretilemez → mock/birim testle kapatılır, HANDOFF'ta böyle yazılır.
- [x] NAS: anahtar çözülemiyorsa modülün **sessiz** kaldığı (401 döngüsü yok) doğrulanır.
- [x] `install-linux.sh` gerçekten koşturulur, `systemctl --user status kontroxxl` çıktısı
      kanıt olarak alınır, servis **çalışır bırakılır**.

## Task 8 — Dokümanlar

- [x] `README.md` Linux bölümü, `HANDOFF.md` baştan yazılır, `TODO.md` güncellenir.

---

## Uygulama sonrası: plandan SAPMALAR (dürüst kayıt)

1. **`KontroXXL.Shared`'ın kapsamı planlandığından genişledi.** Plan yalnızca `AppConfig`,
   `SerialLink` ve `TruenasClient`'ı listeliyordu; uygulamada `SerialLink`'in port seçimi
   de dışarı çıkarıldı (`WindowsSerialPortResolver`), çünkü WMI Shared'a da giremezdi.
2. **WinApp Linux'ta derlenebilir yapıldı** (`EnableWindowsTargeting`). Plan "WinApp'i
   derlemek zorunda değilsin" diyordu; derlenebilir olması taşımanın kör yapılmamasını
   sağladığı için bilerek eklendi. Çalıştırma yine doğrulanmadı.
3. **`ShortcutCommand` Core'a alındı** (planda yoktu): kabuk komutunun kurulması saf bir
   fonksiyon ve test edilebilir; Linux projesinde bırakılsaydı Core testlerinden
   erişilemezdi.
4. **`tests/KontroXXL.Linux.Tests` eklendi** (planda yoktu): sır deposu bir POLITIKADIR ve
   Faz 2 dersinin testi orada yaşamalı, ama `net10.0` olduğu için Core testlerine giremezdi.
5. **NAS canlı doğrulandı.** Plan "anahtar yoksa sessizliği doğrula" diyordu; depo
   kökündeki gitignore'lu `config.json`'da geçerli bir anahtar çıktı, bu yüzden **her iki**
   durum da doğrulandı.
6. **Mutasyon kanıtı düzeltildi.** Rotasyon testi için ilk seçtiğim mutasyon
   (`Rotate()`'in catch'inde `_size = 0`) testi öldürmedi — o satır ölü kod, hemen
   ardından `Open()` boyutu diskten yeniden okuyor. Gerçek mutasyon `Open()` içinde
   bulundu. Kayda geçiyor ki "mutasyon denendi" iddiası yanlış bir güven vermesin.
