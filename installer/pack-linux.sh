#!/usr/bin/env bash
#
# KontroXXL — Linux yayin paketi (Faz L2).
#
# Uretilenler (varsayilan cikti: dist/):
#   KontroXXL-<surum>-linux-x64.tar.gz   her dagitimda calisir, sudo istemez
#   kontroxxl_<surum>_amd64.deb          Debian/Ubuntu icin, dpkg-deb varsa
#
# Neden ikisi birden: tar.gz herkese calisir ve kullanicinin ev dizinine kurar
# (bu projenin calisma modeli zaten systemd KULLANICI servisi). .deb ise "apt ile
# kurulmus" beklentisini karsilar; ikili dosyalari /opt altina, kullanici birimini
# /usr/lib/systemd/user altina koyar — birimi ETKINLESTIRMEK yine kullanicinin isi,
# cunku bir kullanici birimi paket kurulum betiginden guvenilir sekilde acilamaz.
#
# Kullanim:  installer/pack-linux.sh [cikti-dizini]
#
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT_DIR="${1:-$REPO_ROOT/dist}"
RUNTIME_ID="linux-x64"

say() { printf '\033[1;36m==>\033[0m %s\n' "$*"; }
die() { printf '\033[1;31mHATA:\033[0m %s\n' "$*" >&2; exit 1; }

command -v dotnet >/dev/null 2>&1 || die "dotnet bulunamadi."

# Surumun TEK kaynagi Directory.Build.props (spec 8.9). Windows tarafi ayni degeri
# installer/common.ps1 ile okur; iki tarafin ayni dosyayi okumasi sart, yoksa bir
# yayinda Windows 2.2.2, Linux 2.2.3 olur ve kimse fark etmez.
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$REPO_ROOT/Directory.Build.props" | head -n1)"
[ -n "$VERSION" ] || die "Directory.Build.props icinde <Version> okunamadi."
case "$VERSION" in
  [0-9]*.[0-9]*.[0-9]*) ;;
  *) die "Surum bicimi gecersiz: '$VERSION'" ;;
esac

NAME="KontroXXL-$VERSION-linux-x64"
STAGE="$OUT_DIR/$NAME"

say "Surum: $VERSION"
rm -rf "$STAGE"
mkdir -p "$STAGE/bin"

for proj in src/KontroXXL.Linux/KontroXXL.Linux.csproj \
            src/KontroXXL.Desktop/KontroXXL.Desktop.csproj; do
  say "Yayinlaniyor: $(basename "$proj")"
  dotnet publish "$REPO_ROOT/$proj" \
    -c Release -r "$RUNTIME_ID" --self-contained true \
    -p:DebugType=none -o "$STAGE/bin" --nologo
done

[ -x "$STAGE/bin/KontroXXL.Linux" ]   || die "Servis yurutulebiliri uretilmedi."
[ -x "$STAGE/bin/KontroXXL.Desktop" ] || die "Arayuz yurutulebiliri uretilmedi."

cp "$REPO_ROOT/icon.png" "$STAGE/bin/icon.png"
cp "$REPO_ROOT/installer/install-linux.sh" "$STAGE/install-linux.sh"
cp "$REPO_ROOT/installer/uninstall-linux.sh" "$STAGE/uninstall-linux.sh"
chmod +x "$STAGE/install-linux.sh" "$STAGE/uninstall-linux.sh"

cat > "$STAGE/README.txt" <<NOTE
KontroXXL $VERSION — Linux (x64)

Kurulum (sudo GEREKMEZ):

    ./install-linux.sh

Neler olur:
  ~/.local/opt/KontroXXL/                 program (kendi .NET calisma zamanini tasir)
  ~/.config/systemd/user/kontroxxl.service  servis birimi, enable + start
  ~/.local/share/applications/            masaustu girdisi
  ~/.config/autostart/                    tepsi ikonu otomatik baslar

Sonrasi:
    systemctl --user status kontroxxl                 servis calisiyor mu
    ~/.local/opt/KontroXXL/KontroXXL.Linux --set-api-key   TrueNAS anahtari
    ~/.local/opt/KontroXXL/KontroXXL.Desktop          arayuzu ac

Kaldirma:  ./uninstall-linux.sh   (ayarlariniz ve anahtariniz KALIR)

GNOME kullaniyorsaniz tepsi ikonu icin AppIndicator uzantisi gerekir:
    gnome-extensions enable ubuntu-appindicators@ubuntu.com
Wayland'de uzanti ancak oturum yeniden acilinca devreye girer.
NOTE

say "tar.gz uretiliyor"
TARBALL="$OUT_DIR/$NAME.tar.gz"
rm -f "$TARBALL"
tar -czf "$TARBALL" -C "$OUT_DIR" "$NAME"
say "Hazir: $TARBALL ($(du -h "$TARBALL" | cut -f1))"

# --- .deb (istege bagli) ---------------------------------------------------
if ! command -v dpkg-deb >/dev/null 2>&1; then
  say ".deb ATLANDI: dpkg-deb yok."
  exit 0
fi

say ".deb uretiliyor"
DEB_ROOT="$OUT_DIR/deb"
rm -rf "$DEB_ROOT"
mkdir -p "$DEB_ROOT/DEBIAN" \
         "$DEB_ROOT/opt/kontroxxl" \
         "$DEB_ROOT/usr/bin" \
         "$DEB_ROOT/usr/lib/systemd/user" \
         "$DEB_ROOT/usr/share/applications" \
         "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps"

cp -a "$STAGE/bin/." "$DEB_ROOT/opt/kontroxxl/"
cp "$REPO_ROOT/icon.png" "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps/kontroxxl.png"

ln -sf /opt/kontroxxl/KontroXXL.Linux   "$DEB_ROOT/usr/bin/kontroxxl"
ln -sf /opt/kontroxxl/KontroXXL.Desktop "$DEB_ROOT/usr/bin/kontroxxl-desktop"

# Kullanici birimi /usr/lib/systemd/user altina: paketlerin kullanici birimlerini
# koydugu standart yer. Etkinlestirmeyi kullanici yapar (asagidaki postinst yazar).
cat > "$DEB_ROOT/usr/lib/systemd/user/kontroxxl.service" <<UNIT
[Unit]
Description=KontroXXL — 16x2 LCD ve rotary encoder servisi
Documentation=https://github.com/delibo74/KontroXXL
After=graphical-session.target pipewire.service
PartOf=graphical-session.target

[Service]
Type=simple
ExecStart=/opt/kontroxxl/KontroXXL.Linux
WorkingDirectory=/opt/kontroxxl
KillSignal=SIGTERM
TimeoutStopSec=15
Restart=on-failure
RestartSec=5

[Install]
WantedBy=default.target
UNIT

cat > "$DEB_ROOT/usr/share/applications/kontroxxl.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=KontroXXL
Comment=LCD servisinin masaustu panosu
Exec=/opt/kontroxxl/KontroXXL.Desktop
Icon=kontroxxl
Terminal=false
Categories=Utility;System;Monitor;
StartupWMClass=KontroXXL.Desktop
DESKTOP

SIZE_KB="$(du -sk "$DEB_ROOT" | cut -f1)"
cat > "$DEB_ROOT/DEBIAN/control" <<CONTROL
Package: kontroxxl
Version: $VERSION
Section: utils
Priority: optional
Architecture: amd64
Maintainer: KontroXXL <noreply@example.invalid>
Installed-Size: $SIZE_KB
Depends: libc6, libicu74 | libicu72 | libicu70
Recommends: gnome-shell-extension-appindicator
Description: KontroXXL — 16x2 LCD ve rotary encoder servisi + masaustu panosu
 Arduino'ya bagli 16x2 bir LCD'ye PC ve TrueNAS telemetrisi yazan bassiz bir
 servis, yaninda Avalonia ile yazilmis bir masaustu panosu. Servis bir systemd
 KULLANICI birimidir; kurulumdan sonra kendi kullaniciniz icin etkinlestirin.
CONTROL

cat > "$DEB_ROOT/DEBIAN/postinst" <<'POSTINST'
#!/bin/sh
set -e
if [ "$1" = "configure" ]; then
    command -v systemctl >/dev/null 2>&1 && systemctl daemon-reload >/dev/null 2>&1 || true
    command -v update-desktop-database >/dev/null 2>&1 && \
        update-desktop-database /usr/share/applications >/dev/null 2>&1 || true
    cat <<'NOTE'

KontroXXL kuruldu. Servis bir systemd KULLANICI birimidir; kendi kullaniciniz icin:

    systemctl --user daemon-reload
    systemctl --user enable --now kontroxxl
    kontroxxl --set-api-key        # TrueNAS API anahtari

NOTE
fi
exit 0
POSTINST
chmod 0755 "$DEB_ROOT/DEBIAN/postinst"

cat > "$DEB_ROOT/DEBIAN/prerm" <<'PRERM'
#!/bin/sh
set -e
# Paket kaldirilirken calisan kullanici birimini durdurmayi DENE. Kullanici
# oturumu yoksa bu sessizce basarisiz olur; paket kaldirmayi dusurmemeli.
if [ "$1" = "remove" ] && command -v systemctl >/dev/null 2>&1; then
    systemctl --user stop kontroxxl >/dev/null 2>&1 || true
fi
exit 0
PRERM
chmod 0755 "$DEB_ROOT/DEBIAN/prerm"

DEB="$OUT_DIR/kontroxxl_${VERSION}_amd64.deb"
rm -f "$DEB"
dpkg-deb --root-owner-group --build "$DEB_ROOT" "$DEB" >/dev/null
rm -rf "$DEB_ROOT"

say "Hazir: $DEB ($(du -h "$DEB" | cut -f1))"
