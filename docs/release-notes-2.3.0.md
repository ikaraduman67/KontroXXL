# KontroXXL 2.3.0

Linux desteği: aynı LCD, aynı firmware, artık iki ana bilgisayar.

## Yenilikler

- **Linux servisi (`KontroXXL.Linux`).** Başsız systemd kullanıcı servisi; seri portun tek
  sahibi. Telemetri `/proc`, `/sys`, `nvidia-smi`, `wpctl`; TrueNAS REST aynı istemci.
  NAS uyarıları masaüstü bildirimi (`notify-send`), uyku/uyanmada LCD kapanış-açılış
  (logind gecikme kilidi), API anahtarı 0600 dosyada (`--set-api-key`).
- **Linux masaüstü uygulaması (`KontroXXL.Desktop`, Avalonia).** Tepsi ikonu + pano:
  PC, NAS, NAS Apps (başlat/durdur), Hızlı İşlemler, Ayarlar. Porta dokunmaz; servise
  Unix soketi (`$XDG_RUNTIME_DIR/kontroxxl.sock`, JSON satır protokolü) ile bağlanır.
- **Ortak katman (`KontroXXL.Shared`).** Config, seri bağlantı ve TrueNAS istemcisi
  Windows uygulamasından çıkarılıp paylaşıldı; LCD çizim/animasyon/menü yerleşimi ve
  telemetri ayrıştırıcıları `KontroXXL.Core`'a taşındı. Windows uygulaması aynen
  çalışmaya devam eder.
- **Çift platform yayın.** `v*` etiketi GitHub Actions'ta Windows (Velopack Setup.exe)
  ve Linux (`tar.gz` + `.deb`) paketlerini tek Release'e koyar. Linux kurulumu:
  `./install-linux.sh` (sudo gerekmez).

## Düzeltmeler

- `AppPaths` ve log döndürme testleri platform bağımsız hale getirildi.

## Yükseltme

- **Windows:** tepsi menüsünden "Güncellemeleri Denetle".
- **Linux:** Release'ten `KontroXXL-2.3.0-linux-x64.tar.gz` indir, `./install-linux.sh`.

## Bilinen sınırlar

- Tepsi ikonu GNOME'da AppIndicator uzantısı ister; Wayland'de etkinleştirdikten sonra
  oturumu yeniden açmak gerekir.
- Oturum kapalıyken servisin çalışması için `loginctl enable-linger <kullanıcı>` (sudo).
- Paket imzasız; Windows yüksek DPI ölçekleme ayarlanmadı.
- Testler: 468 (421 Core + 38 Desktop + 9 Linux).
