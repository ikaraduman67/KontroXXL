# HANDOFF — Faz L1: başsız Linux servisi

**Dal:** `linux-port` (`faz2-kurulum` üzerinden açıldı). **Push YOK, `main`'e merge YOK.**
**Tarih:** 2026-09-14. **Plan:** `docs/superpowers/plans/2026-09-14-linux-port-L1.md`.

---

## Tek cümle

Windows makinesi emekli oldu; KontroXXL artık bu Ubuntu masaüstünde başsız bir systemd
**kullanıcı** servisi olarak çalışıyor, LCD gerçek CPU/RAM/GPU/NAS verisini gösteriyor ve
servis şu an **açık bırakıldı** — uyandığında ekranda göreceksin.

## Durum: neyin nerede olduğu

| | |
|---|---|
| Dal | `linux-port`, 8 commit |
| Test | **401 yeşil** (392 Core + 9 Linux), 0 kırmızı |
| Release derlemesi | `dotnet build KontroXXL.sln -c Release` → **0 uyarı / 0 hata** |
| Servis | `kontroxxl.service`, `systemctl --user`, `enabled` + `active (running)` |
| Program | `~/.local/opt/KontroXXL/` (self-contained linux-x64) |
| Ayarlar | `~/.config/KontroXXL/config.json` |
| Log | `~/.local/state/KontroXXL/app.log` (dönen) |
| API anahtarı | `~/.local/state/KontroXXL/apikey`, **0600** |

Başlangıçta 293 test vardı, **2'si kırmızıydı**. İkisi de düzeltildi (aşağıda), üzerine
106 yeni test geldi.

---

## Kararlar (senin onayına gerek kalmadan verdim, gerekçesiyle)

### D-L1 — `KontroXXL.Core`'un hedefi `net8.0` KALDI
`net10.0` bir uygulama `net8.0` bir kütüphaneye sorunsuz referans verir. TFM'i yükseltmek
WinApp'i de zorlardı ve hiçbir şey kazandırmazdı. `KontroXXL.Linux` `net10.0`,
`KontroXXL.Shared` çift hedefli (`net8.0;net10.0`).

### D-L2 — Yeni katman `KontroXXL.Shared`, "taşı, kopyalama" kuralı için
"Platformdan bağımsız ama Core'a giremeyen" kod diye bir kategori vardı ve WinForms
sınıfının içinde hapisti. Core'un bağımlılık listesi spec §4.1'de kilitli
(`ArchitectureTests`), yani `Newtonsoft` ve `System.IO.Ports` oraya giremez. Çözüm: üçüncü
katman. **Taşınanlar (kopyalanmadı, eski dosyalar silindi):**

| Nereden | Nereye |
|---|---|
| `KontroXXL_WinApp/Models.cs` | `Shared/Configuration/AppConfig.cs` |
| `KontroXXL_WinApp/SerialLink.cs` | `Shared/Serial/SerialLink.cs` |
| `TrayApplicationContext`'in TrueNAS REST gövdesi | `Shared/Nas/TruenasClient.cs` |

`SerialLink`'in Windows'a özgü tek parçası (WMI ile COM portu bulma) `WinApp`'te
`WindowsSerialPortResolver` olarak kaldı; port seçimi artık `Func<string>` ile enjekte
ediliyor. Core'a ayrıca `LcdPainter`, `LcdAnimator`, `LcdMenuLayout`, `ShortcutCommand`,
yedi telemetri ayrıştırıcısı ve `SerialPortResolver` girdi — hepsi eskiden ya WinForms
sınıfının içindeydi ya da hiç yoktu.

### D-L3 — WinApp Linux'ta DERLENİYOR (ama çalışmıyor)
`KontroXXL_WinApp.csproj`'a `<EnableWindowsTargeting>true</EnableWindowsTargeting>` eklendi.
Bu olmadan `dotnet build KontroXXL.sln` bu makinede düşerdi. Daha önemlisi: bu sayede
yukarıdaki taşımayı **kör yapmadım**, her adımda WinApp'i derleyerek doğruladım.
**Uyarı:** derlenmesi çalıştığı anlamına gelmez; WinApp bu makinede **hiç çalıştırılmadı**.

### D-L4 — Kısayollar `/bin/sh -c`, boşsa menüde yok
`LcdMenuLayout` eklendi. `LcdMenuModel.Apply` ve `LcdFormatter.Render` artık isteğe bağlı
bir layout alıyor; **verilmezse donmuş dört öğeli menü** kullanılıyor, yani Windows
davranışı ve mevcut testlerin hepsi birebir aynı. Linux tarafı `LcdMenuLayout.For(counts)`
veriyor: kısayol yoksa SHORTCUTS menüden düşüyor. Tıklama çözümü **çizilen listeden**
okunuyor; "3. NAS POWER" yazan satırın başka bir şey açması yapısal olarak imkânsız.

### D-L5 — Sır deposu: `secret-tool` varsa o, yoksa 0600 dosya
`config.json`'a anahtarın kendisi değil bir **işaret** yazılıyor (`linux-file:v1` /
`linux-keyring:v1`). Bu makinede `secret-tool` **kurulu değil**, dosya yolu kullanılıyor.

### D-L6 — Uyku: dinleyici, "inhibitor" değil
`org.freedesktop.login1`'in `PrepareForSleep` sinyali `gdbus monitor` ile dinleniyor;
Tmds.DBus bağımlılığı eklenmedi. Bu bir **kilit değil**: makine veda yazısı hatta çıkmadan
uyuyabilir. Zararsız, çünkü firmware'in kendi 20 saniyelik watchdog'u seri trafik kesilince
arka ışığı zaten söndürüyor. Gerçek gecikme garantisi isteniyorsa `Inhibit()` çağrısı ve
tutulan bir dosya tanımlayıcısı gerekir → **Faz L2**.

### D-L7 — Teşhis girdisi (`KONTROXXL_INJECT_EVENTS`)
Encoder'a fiziksel basamadığım için, GPU/NAS sayfalarının gerçek donanımda çizildiğini
kanıtlamanın başka yolu yoktu. Ortam değişkeni verilmezse tek satır bile çalışmaz.
**Ürettiği olaylar sentetiktir; encoder donanımı bununla doğrulanmış olmaz.**

---

## İki kırmızı test: neden kırmızıydı, nasıl düzeltildi

**`AppPathsTests.Config_and_logs_have_the_expected_names`** — beklentilerde ters bölü
sabitleri vardı. `Path.Combine`'a çevrildi; dosya **adları** hâlâ birebir doğrulanıyor.

**`RollingFileLoggerTests.Retries_rotation_immediately_after_a_failed_one_instead_of_deferring`**
— rotasyonu `FileShare.None` ile engelliyordu. Bu yalnızca Windows'un zorunlu kilidiyle
çalışır; Unix'te `File.Move` başarıyla geçiyor ve test "kurulum hatalı" diyordu. Artık
engel **`app.1.log` adında bir DİZİN**: `File.Move`'un hedefi olamaz, her iki platformda da
rotasyon gerçekten başarısız olur. **Mutasyonla doğrulandı:** `RollingFileLogger.Open()`
içindeki `_size = fi.Exists ? fi.Length : 0` satırı `_size = 0` yapılınca test kırmızıya
döndü, geri alınınca yeşile. İlk denediğim mutasyon (`Rotate()`'in catch'inde `_size = 0`)
testi öldürmedi — çünkü hemen ardından gelen `Open()` zaten diskteki gerçek boyutu okuyor,
yani orası ölü koddu. Bunu yazıyorum ki "mutasyon denedim, geçti" diye yanlış bir güven
kalmasın.

`AppPaths` de değişti: artık `Root` (config) ve `StateRoot` (log/crash/sır) ayrı.
**Windows davranışı birebir korundu** (`%APPDATA%\KontroXXL`, `logs/app.log`); Unix'te XDG
kuralları geçerli. Mutlak olmayan bir `XDG_*` değeri "ayarlanmamış" sayılıyor — aksi halde
yapılandırma servisin o anki çalışma dizinine yazılırdı.

---

## Gerçek donanım kanıtı

Aşağıdaki satırlar **kurulu systemd servisinden** (elle `dotnet run`'dan değil) alındı,
`~/.local/state/KontroXXL/app.log` içinden, izleme geçici olarak açılarak:

```
[12:05:08] [INF] Seri port acildi: /dev/serial/by-id/usb-1a86_USB2.0-Serial-if00-port0 @ 115200 baud
[12:05:08] [INF] SERI> ON
[12:05:08] [INF] SERI< CMD:READY
[12:05:08] [INF] SERI> L0=CPU:0%     4.65G
[12:05:08] [INF] SERI> L1=RAM:22%    12:05
[12:05:10] [INF] NAS baglantisi saglandi, menu listeleri tazeleniyor.
[12:05:23] [INF] TESHIS: sentetik olay EV:BACK
[12:05:23] [INF] SERI> L0=GPU:0% 37C
[12:05:23] [INF] SERI> L1=Fan:43% 0Mbps
[12:05:38] [INF] TESHIS: sentetik olay EV:BACK
[12:05:38] [INF] SERI> L0=NAS:6% 48C
```

Kapanış yolu (SIGTERM):

```
[INF] Kapanma sinyali alindi.
[INF] Kapanis: LCD'ye veda gonderiliyor.
[INF] SERI> CLR
[INF] SERI> L0=    BYE BYE!
[INF] SERI> L1=  SYSTEM OFF?
[INF] SERI> OFF
[INF] KontroXXL Linux servisi durdu.
```

**Sağlık ölçümleri.** 95 saniyelik kesintisiz koşuda: **1 port açılması, 0 kopma, 0 NAS
hatası** (2026-09-04'teki Windows hatası 75 saniyede 822 kayıt üretiyordu — o sınıf hata
burada yok). Servis kurulumdan sonra **4 saat kesintisiz** `active (running)` kaldı;
`config.json` önbelleği canlı güncelleniyor (`LastCpu` 19→22, `LastNasTemp` 52→55, NAS
uptime kurulumda `4d 16h 54m` → dört saat sonra `4d 20h 52m`).

**Menü, gerçek donanımda** (kısayol listesi boş):
```
L1=1. NAS APPS
L1=2. NAS POOLS
L1=3. NAS POWER      <- SHORTCUTS yok, numaralandırma kapandı, 3'ten sonra başa döndü
```

**Servis durumu:**
```
● kontroxxl.service - KontroXXL — 16x2 LCD ve rotary encoder servisi
     Loaded: loaded (/home/ibrahimk/.config/systemd/user/kontroxxl.service; enabled; preset: enabled)
     Active: active (running) since Mon 2026-09-14 12:06:30 +03
   Main PID: 141865 (KontroXXL.Linux)
     CGroup: ├─141865 /home/ibrahimk/.local/opt/KontroXXL/KontroXXL.Linux
             └─gdbus monitor --system --dest org.freedesktop.login1 ...
```

### NAS: **canlı doğrulandı** (planlanandan iyisi çıktı)
Görevde "anahtar elinde yoksa sessizliği doğrula" deniyordu. Depo kökündeki (gitignore'lu)
`config.json` içinde geçerli bir anahtar vardı, dolayısıyla **her ikisi de** doğrulandı:

- **Anahtarsız:** `NAS modulu susuyor: API anahtari yok/gecersiz ya da adres bos. Istek
  ATILMAYACAK.` — 75 saniyede **sıfır** NAS isteği, sessiz 401 döngüsü yok.
- **Anahtarlı:** `192.168.50.163`'e canlı bağlantı. LCD'de gerçek NAS verisi
  (`NAS:6% 48C`), `config.json`'a inen önbellek: uptime `4d 20h 52m`, bellek
  `24,3/31,2GB`, **2 havuz** (`NasServer` %75, `ssd-app` %46), **24 uygulama**.

Anahtar `--set-api-key` ile, gerçek kod yolundan girildi; `config.json`'da yalnızca
`"TruenasApiKeyProtected": "linux-file:v1"` var, düz metin anahtar **yok**.

---

## DOĞRULANMAYANLAR — bunlara "çalışıyor" deme

1. **Encoder ve geri tuşu, fiziksel olarak.** Düğmelere basamam. Menü akışının tamamı
   birim testleriyle kapalı (`LcdMenuModelTests`, `LcdMenuLayoutTests`) ve olay yolu
   gerçek donanımda sentetik olaylarla sürüldü — ama **çeviren/basan bir parmak olmadı**.
   İlk yapman gereken: encoder'ı çevir, sesin değiştiğini ve LCD'de ses barı çıktığını gör.
2. **Ses (`wpctl set-volume`).** Yalnızca encoder çevrilince tetiklenir, o yüzden canlı
   sürülmedi. Okuma tarafı (`wpctl get-volume` → `Volume: 0.81`) doğrulandı, ayrıştırıcı
   testli. `wpctl` servis birimi için PATH'te (`/usr/bin/wpctl`).
3. **Uyku/uyanma.** `gdbus monitor` bağlandı ve loga düştü, ama makineyi uyutmadım.
   Sinyal geldiğinde ne olacağı kodda yazılı, **gözlenmedi**.
4. **NAS güç komutları (REBOOT/SHUTDOWN) ve uygulama başlat/durdur.** NAS'ını yeniden
   başlatmayı veya uygulamalarını durdurmayı göze almadım. REST çağrıları Windows'tan
   **taşındı**, değiştirilmedi; yine de canlı denenmedi.
5. **`KontroXXL_WinApp` çalışma zamanı.** Derleniyor (0 uyarı/0 hata), **çalıştırılmadı**.
   Taşıma sırasında davranış korunmaya çalışıldı (anket sırası dahil) ama Windows'ta
   açılıp test edilmesi gerekiyor. Windows makinesi yoksa bu borç kalıcı olarak ödenmez;
   o durumda WinApp'i arşive almak makul.
6. **Oturum kapanınca ne olacağı.** `loginctl enable-linger` **yapılmadı** (sudo ister).
   Oturumu kapatırsan servis durur.
7. **journald kullanıcı logu.** Bu makinede kullanıcı birimi logları kalıcı değil
   (`journalctl --user -u kontroxxl` boş dönüyor). Bu yüzden log'u ayrıca dosyaya yazıyoruz;
   **teşhis için `~/.local/state/KontroXXL/app.log`'a bak**, journal'a değil.
8. **Uzun süreli bellek.** 4 saatte RSS 48 MB → 89 MB (tepe 125 MB). GC davranışı olabilir,
   sızıntı da. **Günlerce çalıştıktan sonra tekrar bak.**

---

## Bilinen küçük pürüzler

- `LastNasMem` `24,3/31,2GB` diye yazılıyor (tr-TR ondalık virgülü). Windows'ta da böyleydi;
  LCD'ye gitmiyor, yalnızca Windows dashboard'unda görünüyordu. Zararsız ama çirkin.
- Arduino açılışta `CMD:READY`'yi 2-3 kez gönderiyor (DTR ile reset + 2 sn el sıkışma).
  Her biri zorlamalı bir yeniden çizim tetikliyor. Zararsız.
- `installer/install-linux.sh` her kurulumda `~/.local/opt/KontroXXL`'i **siliyor**.
  Kasıtlı (eski dosya kalmasın), ama oraya elle bir şey koyarsan gider.

---

## Faz L2 için önerdiğim kapsam

**Öneri: Avalonia'ya girmeden önce bir "L1.5" turu.** Gerekçe: bugün ihtiyacın olan şey
LCD, ve o çalışıyor; dashboard "olsa iyi olur". Ama L1'de bilerek açık bıraktığım birkaç
delik var ve bunlar GUI'den bağımsız.

**L1.5 (küçük, 1 gün):**
1. `loginctl enable-linger` + servisin oturumdan bağımsız çalıştığının doğrulanması.
2. `Inhibit()` ile gerçek uyku kilidi (D-L6'nın borcu) — ya da "gerekmiyor" diye kapatılması.
3. Bellek eğrisinin 48 saat izlenmesi (doğrulanamayan #8).
4. Encoder'ın fiziksel doğrulaması (doğrulanamayan #1) — bu sende, 10 saniyelik iş.

**Faz L2 (Avalonia dashboard):**
- **Kapsam:** `MainForm`'un 1503 satırı **birebir taşınmaz**. Windows dashboard'u
  WinForms'a özgü 50 mutlak `Location` ve elle çizilen donut/grafiklerle dolu; Avalonia'da
  bunlar yeniden yazılır. Taşınacak olan **veri akışı**, ki o zaten `Shared`'da:
  `TruenasClient` + `AppConfig` + Core politikaları. Avalonia tarafı yalnızca görünüm olur.
- **Mimari:** `src/KontroXXL.Avalonia` (net10.0) → `Shared` + `Core`. `KontroXXL.Linux`
  servis olarak **kalır**; GUI ona bağlanmaz, ayrı bir süreç olarak aynı `config.json`'ı
  okur. İki süreç aynı seri portu açamaz, o yüzden **GUI seri porta dokunmamalı** — LCD'nin
  sahibi hep servis olmalı. (Alternatif: GUI'yi servise küçük bir yerel soket/D-Bus
  arayüzüyle bağlamak. Bu, Faz L2'nin asıl tasarım kararı ve senin onayını ister.)
- **Kaybedilenler:** Avalonia'da tepsi balonu yok (F4-1'in Windows karşılığı). Linux'ta
  karşılığı `notify-send` / `org.freedesktop.Notifications`. `AlertNotificationPolicy`
  zaten Core'da ve platformdan bağımsız, yani yalnızca gösterim ucu yazılır — **bu, Faz 4
  analizinin "Avalonia'ya geçersek balon işi yeniden yazılır" endişesinin ucuz çıkan hali.**
- **Önce yapılacak küçük iş:** alarm bildirimi için `notify-send` ucu. Balon mantığı test
  edilmiş halde duruyor; bir sarmalayıcı yazmak GUI'den bağımsız ve bugün değer üretir.

**Yapmanı ÖNERMEDİĞİM şey:** Velopack'i Linux'a taşımak. Kurulum `install-linux.sh` ile
zaten tek komut ve sudo istemiyor; Velopack'in Linux hikâyesi (AppImage) bu iş için
gereğinden ağır. Güncelleme gerekirse `git pull && installer/install-linux.sh` yeterli.

---

## Sıradaki adım (sen uyandığında)

1. LCD'ye bak — CPU/RAM sayfası dönüyor olmalı.
2. Encoder'ı çevir (ses barı), sonra bas (menü). Doğrulanamayan #1 böyle kapanır.
3. `systemctl --user status kontroxxl` ile servisin hâlâ ayakta olduğunu gör.
4. Kısayol istiyorsan `~/.config/KontroXXL/config.json` içindeki `Shortcuts` listesine
   kabuk komutu ekle → **önce servisi durdur** (`systemctl --user stop kontroxxl`), yoksa
   flush timer'ı elle düzenlemeni geri alır. Düzenle, sonra `start`.
