# HANDOFF — Faz L1.5 + L2: masaüstü arayüzü, uyku kilidi, iki platformlu yayın

**Dal:** `linux-port` (`faz2-kurulum` üzerinden açıldı). **Push YOK, `main`'e merge YOK.**
**Tarih:** 2026-09-14. **Planlar:** `docs/superpowers/plans/2026-09-14-linux-port-L1.md`,
`…-L2.md`.

---

## Tek cümle

LCD servisi bu Ubuntu masaüstünde çalışmaya devam ediyor; yanına seri porta **hiç
dokunmayan** bir Avalonia panosu geldi (servise yerel bir soketle bağlanıyor), uyku artık
gerçek bir kilitle bekletiliyor, NAS alarmları masaüstü bildirimi olarak çıkıyor ve her
yayın hem Windows hem Linux paketini taşıyor.

## Durum

| | |
|---|---|
| Dal | `linux-port`, bugünkü turda **9 commit** (`a6d10c5` → `b50c7f2` + doküman) |
| Test | **468 yeşil** (421 Core + 38 Desktop + 9 Linux), 0 kırmızı |
| Release derlemesi | `dotnet build KontroXXL.sln -c Release` → **0 uyarı / 0 hata** |
| Servis | `kontroxxl.service`, `enabled` + `active (running)` |
| Arayüz | `~/.local/opt/KontroXXL/KontroXXL.Desktop`, çalıştırıldı, soketten canlı veri aldı |
| Soket | `$XDG_RUNTIME_DIR/kontroxxl.sock`, kip **0600** |
| Yayın paketi | `dist/KontroXXL-2.2.2-linux-x64.tar.gz` (44 MB) + `kontroxxl_2.2.2_amd64.deb` (35 MB) |

---

## L1.5 — dört küçük iş

### 1. NAS alarm bildirimi (`notify-send`) ✅

`DesktopNotifier` (`src/KontroXXL.Linux/Platform/DesktopNotifier.cs`) `NasCoordinator`'ın
zaten var olan `ShouldNotify` dalına takıldı. Karar mantığı **değişmedi** —
`AlertNotificationPolicy` Core'da duruyor, F4-1'de olduğu gibi. `NotifyOnNasAlerts`
ayarı iki platformda da aynı anlamı taşıyor; kapalıyken LCD ticker'ı yine çalışır.

D-Bus kütüphanesi yerine `notify-send`: servis bir systemd **kullanıcı** birimi olduğu
için `DBUS_SESSION_BUS_ADDRESS` ortamda hazır geliyor (ölçüldü). Argümanlar tek tek
veriliyor (`ProcessRunner`'a `ArgumentList` aşırı yüklemesi eklendi) — alarm başlığı
NAS'tan gelir ve bir kabuk satırına gömülmemelidir.

**Kanıt:** `KontroXXL.Linux --notify-test` → log'a `Masaustu bildirimi gonderildi`;
aynı argümanlarla `notify-send -p` bildirim sunucusundan **id 2** döndürdü, yani
sunucu kabul etti. (Ekranda görüldüğü doğrulanmadı — bkz. doğrulanamayanlar.)

### 2. Gerçek uyku kilidi ✅ (D-L6'nın borcu kapandı)

İki parça:

- **Core'da ayrıştırıcı.** Faz L1 kararı `line.Contains("true")` ile veriyordu; bu
  satırın TAMAMINA bakar, oysa `gdbus monitor` satırı göndereni, nesne yolunu ve arayüz
  adını da taşır. `PrepareForSleepParser` yalnızca **üye adından sonraki argümana** bakar
  ve `true`/`false`'u **tam kelime** olarak arar; belirsiz satır `None` döner. 10 test.
- **Kilit.** `SleepInhibitor`, `systemd-inhibit --what=sleep --mode=delay` ile bir
  gecikme kilidi tutar. Sıra artık garantili: config diske iner → LCD'ye veda yazılır →
  **sonra** kilit bırakılır. Uyanışta kilit geri alınır.

`Inhibit()` bir **dosya tanımlayıcısı** döndürür; `gdbus call` onu çağırana veremez,
.NET'te almak Tmds.DBus bağımlılığı demek. `systemd-inhibit` fd'yi kendi tutar, onu
öldürmek kilidi bırakmaktır. Servis çökerse kilit de gider (aynı cgroup'ta).

`gdbus` yoksa kilit **bilerek alınmaz**: bırakacak kimse olmadan tutulan bir gecikme
kilidi her uykuyu `InhibitDelayMaxSec` kadar geciktirir, karşılığında hiçbir şey vermez.

**Kanıt:** `systemd-inhibit --list` çıktısında bizim kilit duruyor:
```
KontroXXL   3000 ibrahimk 175124 systemd-inhibit  sleep  LCD'ye veda yaziliyor  delay
```
Bu makinede `InhibitDelayMaxUSec` = **30 s**, yani veda için bol bol süre var.

### 3. Bellek: **GC, sızıntı değil** ✅

`/proc/<pid>/status` ile 30 sn'de bir, **21,5 dakika** (43 örnek) + `dotnet-counters`
ile 160 sn GC sayaçları.

| Ölçüm | Sonuç |
|---|---|
| `VmRSS` | ilk 101 MB → son 71 MB, min **60**, max **101** |
| `RssAnon` (gerçek yığın) | 34–59 MB arası **testere dişi**, tek yönlü artış yok |
| `RssFile` (mmap'lenmiş DLL'ler) | 59 MB → **15 MB** — çekirdek geri aldı |
| GC gen2 yığını | 16,3 MB → **2,5 MB** (gen2 toplamaları gerçekten geri alıyor) |
| GC commit | 26–53 MB arası salınıyor |
| Thread | 17–24, kararlı |
| Açık fd | ~190, kararlı — **192'si self-contained yayının kendi DLL'leri** |

**Yorum.** HANDOFF-L1'deki "4 saatte 48 → 89 MB" eğrisinin büyük kısmı **dosya
destekli** sayfalar: self-contained yayın 79 derlemeyi mmap'liyor ve bunlar yavaş yavaş
sayfalanıyor, sonra çekirdek gerektiğinde geri alıyor. Anonim kısım (asıl yığın) bir
testere dişi çiziyor ve gen2 toplamaları sonrası 2,5 MB'a düşüyor. **Sızıntı yok,
düzeltilecek bir şey bulunmadı.** Bakılacak doğru metrik `VmRSS` değil `RssAnon`.

**Yan bulgu (düzeltilmedi, bilerek):** `dotnet-counters` saniyede **2 `TimeoutException`
+ 2 `TaskCanceledException`** gösteriyor. Kaynağı `SerialLink.ReadTimeoutMs = 500`:
Arduino sessizken senkron `SerialPort.Read` her yarım saniyede zaman aşımına düşüyor.
Kodda bunun "normal" olduğu **zaten yazılı**. Bellek sorunu değil, yalnızca boşa giden
bir fırlatma/yakalama. Zaman aşımını büyütmek 4 kat azaltırdı ama seri okuma modeline
dokunmak 2026-09-04 regresyon sınıfına girer; **kasten dokunulmadı**, buraya not edildi.

### 4. `loginctl enable-linger` ✅

Betik zaten deniyordu değil, **talimat basıyordu**. Şimdi durumu da okuyor: linger
açıksa onaylıyor, kapalıysa tek satırı basıyor. Denemiyor — sudo istemek bu kurulumun
"ev dizini dışına hiçbir şey yazmaz" sözünü bozar. Bu makinede `Linger=no`.

---

## L2 — Avalonia panosu

### Bağlayıcı karar, uygulandığı gibi

**Seri portun ve `config.json`'ın tek sahibi servistir.** Arayüz ikisine de dokunmaz;
`$XDG_RUNTIME_DIR/kontroxxl.sock` üzerinden JSON satır protokolüyle konuşur.

Neden `config.json`'a da dokunmuyor: servis kirli config'i 30 saniyede bir diske
indiriyor. Arayüz de yazsaydı, kullanıcının kaydettiği ayar bir sonraki flush'ta
sessizce geri alınırdı. Faz 2 dersinin bu fazdaki hali.

### Protokol (`src/KontroXXL.Core/Ipc`, 19 test)

Satır başına bir JSON nesnesi. `hello` / `state` / `ack` (S→C), `cmd` (C→S).
Testle kilitlenen iki davranış:

1. **Kodlanan satırın içinde gerçek satır sonu bulunmaz.** Alarm gövdeleri çok satırlı
   (`AlertNotificationPolicy` `Environment.NewLine` ile birleştiriyor); kaçışlanmasaydı
   çerçeve bölünürdü.
2. **Bilinmeyen tip / alan / bozuk JSON ölümcül değil.** Eski bir arayüz yeni bir
   servise bağlandığında çökmesin.

`config.set` yalnızca gönderilen alanları uygular ve **hepsini önce doğrular**: bozuk
tek bir değer yarım yazılmış bir yapılandırma bırakmaz.

### Arayüz

`MainForm`'un 1503 satırı **taşınmadı**, yeniden yazıldı. Korunan şey görsel dil (koyu
"tactical" palet, kenar çubuğu, donut'lar); yerleşim `Grid`/`DockPanel`, mutlak konum
yok, pencere gerçekten esniyor (min 1000×680). Donut ve grafik kendi boyutlarından
hesaplıyor — WinForms sürümünde sabit 100×100 bir dikdörtgen vardı.

ViewModel'ler **hiçbir Avalonia tipine dokunmuyor**, bu yüzden 38 testin hiçbiri ekran
istemiyor.

İki kural testlerle kilitli:
- Ayarlar yalnızca **düzenlenen** alanı gönderir; gelen kare yalnızca **dokunulmamış**
  alanı tazeler.
- Onay fonksiyonu verilmemişse yıkıcı komut (NAS kapat) **geçmez**.

### Çalışma zamanı kanıtı

Kurulum betiği gerçekten koşturuldu, servis ayağa kalktı:
```
[12:50:38] [INF] IPC soketi dinleniyor: /run/user/3000/kontroxxl.sock
[12:50:38] [INF] Uyku kilidi alindi (logind delay inhibitor).
[12:50:38] [INF] systemd-logind PrepareForSleep izleniyor (gdbus).
[12:50:38] [INF] Seri port acildi: /dev/serial/by-id/usb-1a86_USB2.0-Serial-if00-port0 @ 115200 baud
```

Ham bir soket istemcisiyle (`python3`, AF_UNIX) **canlı** veri okundu:
```
{'proto': 1, 'service': '2.2.2', 't': 'hello'}
lcd: 'CPU:21%    3.62G' / 'RAM:18%    12:51'   nas online: True   apps: 24   pools: 2
```

Komut turu — **gerçek donanımda**:
```
lcd.off            -> ok=True   "LCD kapatildi."      (arka ışık gerçekten söndü)
lcd.on             -> ok=True   "LCD acildi."
gelecekten.komut   -> ok=False  "bilinmeyen komut"    (bağlantı KAPANMADI)
nas.power FORMAT   -> ok=False  "gecersiz guc komutu: FORMAT"
catalog.refresh    -> ok=True   "Listeler tazelendi."
<bozuk satır>      -> atlandı; sonraki komut yine çalıştı
```

Arayüz süreci açık ve bağlı:
```
$ pgrep -af KontroXXL.Desktop
179117 /home/ibrahimk/.local/opt/KontroXXL/KontroXXL.Desktop
$ grep -c "IPC: arayuz baglandi" ~/.local/state/KontroXXL/app.log
12
```
stderr'e tek satır bile yazmadı.

### Ekran görüntüleri

`docs/images/linux-dashboard.png` (PC), `linux-nas.png`, `linux-apps.png` —
hepsinde **canlı** veri (gerçek NAS uptime, 24 gerçek uygulama, gerçek seri port yolu).

**Nasıl alındı, dürüstçe:** bu makinede hiçbir ekran görüntüsü aracı yok
(`gnome-screenshot`, `grim`, `import`, `scrot`, `xwd` — hiçbiri kurulu değil) ve
kurmak sudo ister. Bunun yerine uygulamaya `--screenshot <yol> [--page <sayfa>]`
teşhis bayrağı eklendi: Avalonia'nın `RenderTargetBitmap`'i **gerçek görsel ağacı**
rasterleştiriyor. Yani ekranda ne varsa o — ama **kompozitör yakalaması değil**:
pencere dekorasyonu, gölge ve tepsi ikonu bu görüntülerde yok.

---

## Yayın: tek etiket, iki platform

`.github/workflows/release.yml` — `v*` etiketinde üç iş:

| İş | Runner | Çıktı |
|---|---|---|
| `version` | ubuntu | Etiket ile `Directory.Build.props` uyuşmuyorsa **yayın başlamadan düşer** |
| `linux` | ubuntu | `dotnet test` + `installer/pack-linux.sh` → `.tar.gz` + `.deb` |
| `windows` | windows | Mevcut `publish.ps1` + `pack.ps1` (Velopack) → Setup.exe + nupkg'ler |
| `publish` | ubuntu | Hepsini **tek** GitHub Release'e koyar |

Velopack zinciri korundu: `draft` ve `prerelease` **false** (GithubSource ikisini de
okumaz) ve paketlemeden önce `vpk download github` ile önceki release indiriliyor —
yoksa delta üretilemez ve her güncelleme tam paket indirir.

Sürüm zaten **tek kaynaktan** geliyor (`Directory.Build.props`): servisin `hello`
mesajı `2.2.2` diyor, panonun üst şeridi `v2.2.2` yazıyor, `pack-linux.sh` aynı
dosyayı okuyor.

### Yerelde birebir koşturulanlar

- `installer/pack-linux.sh` → `KontroXXL-2.2.2-linux-x64.tar.gz` (44 MB, 262 dosya) ve
  `kontroxxl_2.2.2_amd64.deb` (35 MB). `tar tzf` ve `dpkg-deb -c` ile içerik doğrulandı.
- **tar.gz gerçekten kuruldu:** `PATH=/usr/bin:/bin` ile (yani **dotnet görünmezken**)
  `./install-linux.sh` koştu, servis `/tmp/kx-test`'ten ayağa kalktı, seri portu açtı,
  NAS'a bağlandı ve soketten canlı veri verdi. Sonra depo kurulumu geri yüklendi.
  → `install-linux.sh` artık iki modlu: yanında hazır `bin/` varsa **kopyalar**, yoksa
  kaynaktan derler. Ayrımı bir bayrak değil, dosya varlığı yapıyor.
- **Windows çapraz yayını denendi:** `dotnet publish -r win-x64` bu Linux makinesinde
  çalışıyor ve gerçek bir `PE32+ executable for MS Windows (GUI), x86-64` üretiyor.
  `vpk pack` burada koşturulamaz → **CI'da doğrulanacak.**

`.deb` tasarımı: ikili dosyalar `/opt/kontroxxl`, birim `/usr/lib/systemd/user/` (paketlerin
kullanıcı birimi koyduğu standart yer), `/usr/bin/kontroxxl` sembolik bağları.
**Etkinleştirme kullanıcıya bırakıldı** — bir paket bakım betiği kullanıcı birimini
güvenilir şekilde açamaz; `postinst` komutu ekrana basıyor.

---

## DOĞRULANMAYANLAR — bunlara "çalışıyor" deme

1. **Tepsi ikonu.** Avalonia'nın `TrayIcon`'u `org.kde.StatusNotifierWatcher`'a kayıt
   olur. Bu makinede `ubuntu-appindicators@ubuntu.com` **kuruluydu ama KAPALIYDI**;
   `gnome-extensions enable` ile **açtım**, ama Wayland'de uzantı ancak oturum yeniden
   açılınca devreye giriyor — watcher hâlâ sahipsiz (`NameHasOwner` → `false`).
   **Yani tepsi ikonu gözle görülmedi.** Oturumu kapatıp açtığında bakman gereken ilk
   şey bu. Uygulama uzantısız da sorunsuz çalışıyor (kanıtlandı), yalnızca ikon yok.
2. **Bildirimin ekranda görünmesi.** Sunucu bildirimi kabul etti ve bir id döndürdü;
   balonun gerçekten çıktığını **görmedim**.
3. **Uyku/uyanma.** Kilit alındı ve `systemd-inhibit --list`'te görünüyor, ama
   **makineyi uyutmadım**. Sinyal geldiğinde ne olacağı kodda yazılı ve ayrıştırıcı
   testli; gözlenmedi.
4. **Encoder ve geri tuşu, fiziksel olarak.** Faz L1'den devreden borç. Menü akışı
   birim testli, olay yolu sentetik olaylarla sürüldü — basan bir parmak olmadı.
5. **Ses (`wpctl set-volume`).** Yalnızca encoder çevrilince tetikleniyor; canlı
   sürülmedi.
6. **NAS güç komutları (REBOOT/SHUTDOWN).** Arayüzden de soketten de **denenmedi** —
   NAS'ı yeniden başlatmayı göze almadım. Reddedilen geçersiz komut (`FORMAT`)
   doğrulandı, gerçek bir `REBOOT` gönderilmedi. Uygulama başlat/durdur da öyle:
   `catalog.refresh` canlı koştu, `app.start`/`app.stop` koşmadı.
7. **`KontroXXL_WinApp` çalışma zamanı.** Linux'ta derleniyor ve win-x64'e çapraz
   yayınlanıyor (gerçek exe çıkıyor), ama **Windows'ta hiç çalıştırılmadı**.
8. **GitHub Actions iş akışı.** Dosya dalda duruyor, **hiç koşmadı** (etiket atılmadı,
   push yok). Linux işinin adımları yerelde birebir koşturuldu; Windows işinin
   `vpk pack` adımı koşturulamadı.
9. **`.deb` kurulumu.** Paket üretildi ve içeriği doğrulandı, ama `sudo apt install`
   ile **kurulmadı** (sistem geneline yazma).
10. **Uzun süreli bellek.** 21,5 dakika ölçüldü ve sızıntı yok diyor; **günlerce**
    çalıştıktan sonra `RssAnon`'a tekrar bak (`VmRSS`'e değil).

---

## Bilinen küçük pürüzler

- `LastNasMem` `24,3/31,2GB` diye yazılıyor (tr-TR ondalık virgülü). Artık arayüzde de
  böyle görünüyor. Zararsız ama çirkin.
- Arduino açılışta `CMD:READY`'yi 2-3 kez gönderiyor; her biri zorlamalı yeniden çizim
  tetikliyor. Zararsız.
- `installer/install-linux.sh` her kurulumda `~/.local/opt/KontroXXL`'i **siliyor**.
  Kasıtlı, ama oraya elle bir şey koyarsan gider.
- Aralık ayarları (`LcdIntervalMs` vb.) döngülerin başında bir kez okunuyor; arayüzden
  değiştirmek servisi yeniden başlatmayı gerektiriyor. Ayarlar sayfası bunu yazıyor.
- `journalctl --user -u kontroxxl` **artık çalışıyor** (Faz L1'de boş dönüyordu).
  Kalıcı log yine `~/.local/state/KontroXXL/app.log`.

---

## Sıradaki adımlar

1. **Oturumu kapatıp aç**, tepsi ikonuna bak (doğrulanamayan #1).
2. Encoder'ı çevir ve bas (doğrulanamayan #4 ve #5 birlikte kapanır).
3. Makineyi bir kez uyut, `app.log`'da `Uykuya gidiliyor` + `Uyku kilidi birakildi`
   satırlarını gör (#3).
4. Arayüzden bir NAS uygulamasını durdurup başlat (#6).
5. Yayın istiyorsan: `Directory.Build.props` içindeki sürümü yükselt, commit'le,
   `git tag v<sürüm>` ve **sen** push et. İş akışı geri kalanını yapar.
