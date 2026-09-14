# KontroXXL Faz L2 — Avalonia masaüstü + tepsi (Implementation Plan)

**Goal:** Windows dashboard'unun yerine bu Ubuntu masaüstünde çalışan bir Avalonia
uygulaması (`src/KontroXXL.Desktop`) gelsin: tepsi ikonu + esnek bir ana pencere.
Uygulama seri porta **dokunmaz**; servise yerel bir **Unix domain socket** üzerinden
bağlanır, durumu oradan okur ve komutları oraya gönderir.

**Bağlayıcı karar (kullanıcıdan, 2026-09-14):** seri portun tek sahibi servistir.
Arayüz `$XDG_RUNTIME_DIR/kontroxxl.sock` üzerinden **JSON satır protokolü** ile bağlanır.
Protokol tipleri Core'da yaşar ve orada test edilir. **Velopack Linux'a taşınmaz.**

**Öncül:** Faz L1 (`docs/superpowers/plans/2026-09-14-linux-port-L1.md`) ve aynı gün
yapılan L1.5 turu (masaüstü bildirimi, uyku kilidi, bellek ölçümü, kurulum notu).

**Kaynaklar:** `HANDOFF.md` (L1 devri), `PLAN-faz4.md` §D1 (Avalonia vs WinForms analizi),
`src/KontroXXL_WinApp/MainForm.cs` (görsel dil kaynağı — **taşınmaz**, yeniden yazılır).

---

## Global Constraints

- `KontroXXL.Core` hedefi **`net8.0` kalır**. `ArchitectureTests` yasak listesi aynen
  yürürlükte: Core'a `Avalonia` **giremez** (liste zaten bunu açıkça yazıyor). IPC
  protokol tipleri Core'a girer ve yalnızca `System.Text.Json`'a dokunur — o, paylaşılan
  çatının parçasıdır, yeni bir `PackageReference` **eklenmez**.
- `KontroXXL.Desktop` hedefi **`net10.0`**, `OutputType=WinExe`, `Nullable=enable`,
  `TreatWarningsAsErrors=true`. Avalonia **11.3.22** (11.x serisinin son kararlısı;
  12.x kasten alınmıyor, görev 11.x diyor), `CommunityToolkit.Mvvm` **8.4.2**.
- **Arayüz seri porta dokunmaz, `config.json`'a da yazmaz.** İki yazıcı olursa servisin
  30 saniyelik flush'ı kullanıcının kaydettiğini geri alır (Faz 2 dersinin bu fazdaki
  hali). Ayar değişikliği IPC komutuyla servise iletilir, **tek yazıcı servis kalır**.
- Arayüz, servis dinlemiyorken **çökmez**: "servis çalışmıyor" durumu gösterir, tekrar
  bağlanmayı dener, komut düğmeleri kapanır.
- Soket **yalnızca kullanıcıya** açıktır: `$XDG_RUNTIME_DIR` zaten `0700`; soket dosyası
  `0600` ile oluşturulur. Ağ soketi **yok**.
- Mutlak konum yok: `Grid`/`DockPanel`/`StackPanel`. Pencere esnek, en küçük **1000×680**
  (WinForms sürümüyle aynı taban).
- Kod tanımlayıcıları İngilizce; yorum, log ve doküman metni Türkçe. Commit mesajları
  İngilizce. **push YOK, `main`'e merge YOK.**
- `dotnet build`/`dotnet test` `DOTNET_ROLL_FORWARD=Major` ile koşar (net8.0 çıktıları
  için; makinede .NET 8 runtime yok).

## Ölçülmüş ortam gerçekleri (varsayım değil)

| Şey | Ölçüm |
|---|---|
| Masaüstü | `XDG_CURRENT_DESKTOP=ubuntu:GNOME`, `XDG_SESSION_TYPE=wayland` |
| Tepsi | `ubuntu-appindicators@ubuntu.com` uzantısı listede görünüyor ⚠️ **bu ölçüm yanlış çıktı** — uzantı kuruluydu ama KAPALIYDI, `NameHasOwner org.kde.StatusNotifierWatcher` → `false`. Bkz. S-5. |
| Bildirim | `notify-send` var; sunucu id döndürüyor (L1.5'te ölçüldü) |
| `XDG_RUNTIME_DIR` | `/run/user/3000`, `drwx------` (0700) |
| Avalonia | NuGet'te 11.3.22 son 11.x kararlı; `Avalonia.Desktop`, `.Themes.Fluent`, `.Fonts.Inter` aynı sürümde |
| MVVM | `CommunityToolkit.Mvvm` 8.4.2 |
| Ekran görüntüsü aracı | `gnome-screenshot`, `grim`, `import`, `scrot`, `xwd` — **HİÇBİRİ YOK** |
| İkon | Depo kökünde `icon.png` (256×256 RGBA) ve `icon.ico` var |
| SDK | 10.0.112, runtime yalnız `Microsoft.NETCore.App 10.0.12` |
| Test tabanı | L1.5 sonrası **411 yeşil** (402 Core + 9 Linux) |

**Ekran görüntüsü kararı:** dışarıdan bir yakalayıcı yok ve `sudo apt install` bu
fazın "sudo istemez" sözünü bozar. Bunun yerine Desktop uygulamasına teşhis bayrağı
`--screenshot <yol>` eklenir: Avalonia'nın kendi `RenderTargetBitmap`'i ile **gerçekten
çizilmiş pencere** PNG'ye yazılır. Bu bir kompozitör yakalaması değildir (gölge, pencere
dekorasyonu ve tepsi görünmez) — dokümanda böyle yazılır.

---

## File Structure

**Oluşturulacak:**

| Dosya | Sorumluluk |
|---|---|
| `src/KontroXXL.Core/Ipc/IpcProtocol.cs` | Sürüm, soket adı, satır sınırı, ortak sabitler |
| `src/KontroXXL.Core/Ipc/IpcMessages.cs` | Tipli mesajlar: `HelloMessage`, `StateMessage`, `CommandMessage`, `AckMessage` + alt kayıtlar |
| `src/KontroXXL.Core/Ipc/IpcCodec.cs` | Satır ↔ mesaj; bilinmeyen tip ve bozuk satır **fırlatmaz** |
| `src/KontroXXL.Linux/Services/IpcServerService.cs` | `BackgroundService`: soketi dinler, durumu yayınlar, komutları uygular |
| `src/KontroXXL.Linux/Ipc/StateProjector.cs` | `AppConfig` + `AppState` + `LcdService` → `StateMessage` |
| `src/KontroXXL.Linux/Ipc/CommandHandler.cs` | `CommandMessage` → NAS/LCD/config eylemi, `AckMessage` |
| `src/KontroXXL.Desktop/**` | Avalonia uygulaması (aşağıda ayrıntı) |
| `tests/KontroXXL.Core.Tests/Ipc/*Tests.cs` | Protokol testleri |
| `tests/KontroXXL.Desktop.Tests/**` | ViewModel testleri |

**Değiştirilecek:** `src/KontroXXL.Linux/Services/LcdService.cs` (son kareyi ve arka
ışık durumunu dışarı açar), `Program.cs` (yeni servis), `KontroXXL.sln`,
`installer/install-linux.sh`, `installer/uninstall-linux.sh`, `README.md`, `HANDOFF.md`,
`TODO.md`.

**Değiştirilmeyecek:** Arduino firmware'i, seri protokol, `KontroXXL_WinApp`.

---

## Protokol (sözleşme)

Taşıma: `AF_UNIX` **stream** soketi, `$XDG_RUNTIME_DIR/kontroxxl.sock`.
Çerçeveleme: **satır başına bir JSON nesnesi**, UTF-8, `\n` ile biter. Satır sınırı
**256 KiB**; aşan bağlantı kapatılır (bir istemci belleği doldurmasın).

Her mesajın ayırıcı alanı `t`.

| Yön | `t` | Gövde |
|---|---|---|
| S→C | `hello` | `proto` (int), `service` (sürüm metni) — bağlantı kurulur kurulmaz |
| S→C | `state` | tam anlık görüntü; bağlanınca bir kez, sonra `StateIntervalMs`'te bir |
| S→C | `ack` | `id`, `ok`, `msg` |
| C→S | `cmd` | `id`, `name`, `args` (string→string sözlük) |

`state` gövdesi: `ts`, `pc{cpu,ram,ghz,net,gpu,gpuTemp,gpuFan}`,
`nas{online,keyUsable,enabled,cpu,temp,rx,tx,load,alertCount,uptime,memory,
pools[],apps[],alerts[],services[]}`, `lcd{connected,port,line0,line1,backlight}`,
`cfg{ip,hasKey,arduinoPort,autoDetect,baud,lcdMs,pcMs,nasMs,flushMs,notify,
nasModule,arduinoModule,shortcutModule,shortcuts[]}`.

Komut adları: `catalog.refresh`, `app.start`, `app.stop`, `app.restart`,
`nas.power` (`args.action` = `REBOOT`|`SHUTDOWN`), `lcd.on`, `lcd.off`,
`config.reload`, `config.set` (yalnız gönderilen alanlar uygulanır),
`config.setApiKey` (`args.key`).

**Bilinmeyen `t` ya da bilinmeyen komut adı:** sunucu bağlantıyı kapatmaz, `ok:false`
bir `ack` döner. İleride protokol büyüdüğünde eski bir arayüz yeni bir servise
bağlandığında çökmemesi için.

---

## Task 1 — Protokol tipleri ve codec (Core, TDD)

**Dosyalar:** `src/KontroXXL.Core/Ipc/{IpcProtocol,IpcMessages,IpcCodec}.cs`,
`tests/KontroXXL.Core.Tests/Ipc/IpcCodecTests.cs`

1. Testler önce. En az: `state` gidiş-dönüş (tüm alanlar korunur) · `cmd` gidiş-dönüş ·
   bilinmeyen `t` → `null`, istisna yok · bozuk JSON → `null`, istisna yok · boş satır →
   `null` · `t` alanı olmayan nesne → `null` · kodlanan satırda **gömülü `\n` yok**
   (alarm başlığı çok satırlı olabilir, çerçevelemeyi bozmamalı) · Türkçe karakterler
   korunur · bilinmeyen EK alan taşıyan bir `state` yine çözülür (ileri uyumluluk).
2. `ArchitectureTests` yeşil kalmalı: Core'un referans listesine `Avalonia` girmez.

**Kabul:** yeni testler yeşil, `dotnet build -c Release` 0 uyarı.

## Task 2 — LCD durumunu dışarı açmak

**Dosya:** `src/KontroXXL.Linux/Services/LcdService.cs`

1. Son çizilen karenin iki satırı, bağlantı durumu, açık port ve arka ışık durumu
   okunabilir olsun (`volatile` alanlar; LCD döngüsü tek yazıcıdır, IPC yalnız okur —
   **kilit eklenmez**, A7'nin tek sahip kuralı bozulmaz).
2. `SetBacklight(bool)`: `ON`/`OFF` gönderir, durumu saklar. LCD döngüsünün dışından
   çağrılabilir; `Send` zaten `SerialLink.Send` üzerinden kilitli.

**Kabul:** mevcut LCD testleri yeşil; servis kurulup `--where` ile açılan port
loglanıyor.

## Task 3 — Soket sunucusu

**Dosyalar:** `src/KontroXXL.Linux/Services/IpcServerService.cs`,
`src/KontroXXL.Linux/Ipc/{StateProjector,CommandHandler}.cs`, `Program.cs`

1. Başlarken bayat soket dosyası silinir (`unlink`), `Bind`, `Listen(8)`,
   dosya kipi **0600**.
2. Her istemci kendi `Task`'ında; bir istemcinin hatası diğerlerini ve servisi
   etkilemez. Kapanışta soket dosyası silinir.
3. Durum yayını: bağlanınca hemen, sonra **1 sn**'de bir (`LcdIntervalMs` değil; ekran
   için 1 sn yeterli, seri döngüyü etkilemez).
4. Komutlar `CommandHandler`'a gider; NAS komutları `NasCoordinator`'daki **mevcut**
   yollardan geçer (yeni REST kodu yazılmaz). `config.setApiKey` `--set-api-key` ile
   **aynı** `ApiKeyPolicy` + `ApplyProtection` yolunu kullanır.
5. `config.set` yalnız gönderilen alanları uygular, `MarkDirty()` + `Save()`.
   **Gönderilmeyen alan dokunulmaz** — arayüzün elindeki bayat bir kopya kullanıcının
   ayarını ezemez.

**Kabul:** servis çalışırken `socat`/`nc` ile bağlanıp `hello` + `state` satırı alınır
(gerçek çıktı HANDOFF'a yapıştırılır).

## Task 4 — `KontroXXL.Desktop` iskeleti + IPC istemcisi

**Dosyalar:** `src/KontroXXL.Desktop/{KontroXXL.Desktop.csproj,Program.cs,App.axaml,
App.axaml.cs,Services/IpcClient.cs}`

1. Avalonia 11.3.22, Fluent tema, `CommunityToolkit.Mvvm` 8.4.2.
2. `IpcClient`: bağlan, satır oku, `StateMessage` olayı yay; kopunca **2 sn**'de bir
   yeniden dene, sessizce. `SendAsync(CommandMessage)` → `AckMessage`.
3. **Servis yok** durumu birinci sınıf: `IsConnected=false`, son bilinen durum ekranda
   kalır ama "servis çalışmıyor" şeridi görünür ve komutlar kapanır.

**Kabul:** `dotnet build -c Release` 0 uyarı.

## Task 5 — ViewModel'ler (TDD)

**Dosyalar:** `src/KontroXXL.Desktop/ViewModels/*.cs`,
`tests/KontroXXL.Desktop.Tests/*.cs`

ViewModel'ler **Avalonia tipine dokunmaz** (yalnız `CommunityToolkit.Mvvm`), böylece
ekran olmadan test edilirler.

Zorunlu testler:
1. `state` mesajı → `MainViewModel` alanları (PC yüzdeleri, NAS özeti, uygulama listesi,
   havuzlar, uyarılar, LCD satırları).
2. Komut gönderimi: "Başlat" düğmesi `app.start` + doğru `args.name` üretir.
3. Servis yok: `IsConnected=false` iken komutlar **çalışmaz** ve durum metni "servis
   çalışmıyor" olur.
4. Ayarlar: kullanıcı yalnız IP'yi değiştirdiyse `config.set` **yalnız** `ip` taşır.
5. Boş/`null` alan taşıyan bir `state` VM'i düşürmez.

**Kabul:** en az 15 yeni test, hepsi yeşil, ekran gerektirmeden koşuyor.

## Task 6 — Pencere ve tepsi

**Dosyalar:** `src/KontroXXL.Desktop/Views/*.axaml`, `Assets/icon.png`

1. Tepsi: Avalonia `TrayIcon` + menü (`Arayüzü Aç`, `Yeniden Yükle`, `Çıkış`).
   GNOME'da AppIndicator uzantısı gerekir → **README'ye yazılır** (bu makinede kurulu).
2. Ana pencere: sol gezinme (`PC`, `NAS`, `NAS APPS`, `HIZLI İŞLEMLER`, `AYARLAR`),
   üst şerit (başlık, sürüm, bağlantı rozeti), içerik `Grid`/`DockPanel`.
   `MinWidth=1000`, `MinHeight=680`, açılış boyutu aynı.
3. Görsel dil: WinForms'un "tactical" koyu teması **ruhu** korunur (arka plan `#0A0A0F`,
   panel `#14141C`/`#1C1C26`, vurgu `#0078D7`/`#00BFFF`, durum renkleri LimeGreen /
   OrangeRed / Tomato), ama yerleşim Avalonia'nın kendi düzeni. Donut'lar `Path` +
   `ArcSegment`, geçmiş grafikleri `Polyline`.
4. PC: CPU/RAM/GPU/GPU sıcaklık/GPU fan + CPU GHz + ağ hızı ve **küçük geçmiş grafikleri**
   (istemci tarafında 60 örneklik halka tampon).
5. NAS: CPU/sıcaklık, load, ağ, bellek, **uptime** (WinForms'ta gösterilmiyordu), havuzlar,
   uyarılar, servisler.
6. NAS Apps: listele + başlat/durdur/yeniden başlat.
7. Hızlı işlemler: NAS güç (onay ister), LCD aç/kapa, katalog tazele.
8. Ayarlar: NAS adresi, API anahtarı (yalnız yazma), Arduino portu + otomatik algıla,
   baud, dört aralık, bildirim aç/kapa, modül anahtarları. **Kaydet** → `config.set`.

**Kabul:** `--screenshot` ile üretilen PNG `docs/images/linux-dashboard.png` olarak
depoya girer.

## Task 7 — Kurulum

**Dosya:** `installer/install-linux.sh`, `installer/uninstall-linux.sh`

1. Desktop uygulaması da `~/.local/opt/KontroXXL/KontroXXL.Desktop` olarak yayınlanır
   (aynı klasör, self-contained).
2. `~/.local/share/applications/kontroxxl.desktop` (ikon `~/.local/opt/KontroXXL/icon.png`).
3. `~/.config/autostart/kontroxxl-tray.desktop` → tepsi oturumla birlikte açılır.
4. `uninstall-linux.sh` bu üçünü de kaldırır; **kullanıcı verisine dokunmaz**.

**Kabul:** betik gerçekten koşturulur, `KontroXXL.Desktop` süreci açılır ve log'da
soketten canlı veri aldığı görülür.

## Task 8 — Gerçek çalıştırma kanıtı

Zorunlu: `pgrep -a KontroXXL.Desktop` çıktısı · Desktop log'undan "soket bağlandı" ve
ilk `state` satırı · `docs/images/linux-dashboard.png` · servis log'unda IPC istemcisinin
bağlandığı satır. Alınamayan her kanıt **HANDOFF'a "doğrulanamadı" olarak yazılır**.

## Task 9 — Dokümanlar

`README.md` (Linux bölümüne "Desktop" alt başlığı, tepsi/AppIndicator notu, soket
protokolü tablosu), `HANDOFF.md` (L2 devri), `TODO.md`.

---

## Uygulama sonrası: plandan SAPMALAR (dürüst kayıt)

**S-1 — Ekran görüntüsü headless değil, canlı pencereden alındı.**
Plan `RenderTargetBitmap` diyordu ve o kaldı, ama ilk deneme `Avalonia.Headless`
paketini gerektirdi. Sevk edilen uygulamaya yalnızca teşhis için bir paket eklemek
yerine, uygulama **normal açılıyor**, beş saniye canlı veri bekliyor, sonra pencereyi
yazıp çıkıyor. Yan etkisi iyi oldu: görüntülerde **gerçek** NAS verisi var, uydurma
bir demo kare değil.

**S-2 — `--page` eklendi (planda yoktu).**
Tek bir sayfanın görüntüsü "NAS Apps listeliyor mu" sorusunu cevaplamıyordu. Bayrak
teşhis amaçlı, üretim davranışını değiştirmiyor.

**S-3 — Kenar çubuğu 200 değil 230 px.**
"HIZLI İŞLEMLER" 200 px'e sığmıyordu (ilk ekran görüntüsünde kesildiği görüldü).
Ayrıca `RadioButton`'ın kendi yuvarlak işareti gizlenip yerine WinForms'taki 4 px'lik
vurgu şeridi konuldu ve seçim `Page`'e bağlandı — hardcoded `IsChecked` sayfayı başka
bir yerden değiştirince yanlış öğeyi gösteriyordu.

**S-4 — `NasCoordinator.AppActionAsync` eklendi.**
Sınıfta yalnızca `ToggleAppAsync(index)` vardı (encoder için). Arayüzün ayrı
START/STOP/RESTART düğmeleri var. `ToggleAppAsync` artık yeni metoda düşüyor: iki giriş
yolu, tek kod.

**S-5 — Task 8'in bir kanıtı alınamadı: tepsi ikonu.**
AppIndicator uzantısı kuruluydu ama **kapalıydı**. Açıldı, ama Wayland'de oturum
yeniden açılana kadar `org.kde.StatusNotifierWatcher` sahipsiz kalıyor. Uygulamanın
uzantısız da sorunsuz çalıştığı doğrulandı; **ikon görülmedi**. `install-linux.sh`
artık uzantının kurulu olmasına değil, watcher'ın gerçekten **sahibi olup olmadığına**
bakıyor — "kurulu" ile "çalışıyor" aynı şey değil.

**S-6 — Kapsam büyüdü: iki platformlu yayın (planda yoktu).**
Uygulama sırasında bağlayıcı yeni bir gereksinim geldi: depoyu gören biri hangi
platformdaysa onun paketini indirebilmeli. `installer/pack-linux.sh` (tar.gz + .deb),
`.github/workflows/release.yml` ve `install-linux.sh`'ın iki modlu hale gelmesi bu
yüzden. `.deb` "zor olursa atla" denmişti; `dpkg-deb` ile sorunsuz çıktı, atlanmadı.

**S-7 — Bellek turunda plan dışı bir bulgu, kasten DÜZELTİLMEDİ.**
`dotnet-counters` saniyede 2 `TimeoutException` + 2 `TaskCanceledException` gösterdi.
Kaynağı `SerialLink.ReadTimeoutMs = 500` — Arduino sessizken senkron okuma her yarım
saniyede zaman aşımına düşüyor, kodda bunun normal olduğu zaten yazılı. Bellek sorunu
değil. Zaman aşımını büyütmek ucuz bir kazanç olurdu ama seri okuma modeline dokunmak
2026-09-04 regresyon sınıfına girer; HANDOFF'a yazıldı, koda dokunulmadı.
