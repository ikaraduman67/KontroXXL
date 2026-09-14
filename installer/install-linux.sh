#!/usr/bin/env bash
#
# KontroXXL — Linux kurulumu (Faz L1)
#
# Uygulamayi self-contained olarak ~/.local/opt/KontroXXL altina yayinlar ve bir
# systemd KULLANICI birimi olarak kaydeder. sudo GEREKMEZ, sistem geneline hicbir
# sey yazilmaz.
#
# Neden self-contained: ana bilgisayarda .NET 8 runtime yok ve SDK'nin ilerideki
# bir surumu net10.0'i kaldirirsa framework-bagimli bir yayin sessizce acilmaz
# olurdu. Servis kendi runtime'ini tasir.
#
# Kullanim:  installer/install-linux.sh
#
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$HERE/.." && pwd)"
PROJECT="$REPO_ROOT/src/KontroXXL.Linux/KontroXXL.Linux.csproj"
DESKTOP_PROJECT="$REPO_ROOT/src/KontroXXL.Desktop/KontroXXL.Desktop.csproj"

# IKI MOD.
#  - PAKET modu: betigin yaninda hazir derlenmis bir "bin/" var (yayin tar.gz'i).
#    Kurulum yalnizca dosyalari kopyalar; .NET SDK GEREKMEZ.
#  - KAYNAK modu: depo icindeyiz, projeler derlenip yayinlanir.
# Ayrimi yapan sey dosya varligi, bir bayrak degil: kullanici hangi paketi
# indirdigini dusunmek zorunda kalmasin.
if [ -x "$HERE/bin/KontroXXL.Linux" ]; then
  MODE="package"
  PAYLOAD="$HERE/bin"
else
  MODE="source"
  PAYLOAD=""
fi

INSTALL_DIR="${KONTROXXL_INSTALL_DIR:-$HOME/.local/opt/KontroXXL}"
UNIT_DIR="$HOME/.config/systemd/user"
UNIT_FILE="$UNIT_DIR/kontroxxl.service"
DESKTOP_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
DESKTOP_FILE="$DESKTOP_DIR/kontroxxl.desktop"
AUTOSTART_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/autostart"
AUTOSTART_FILE="$AUTOSTART_DIR/kontroxxl-tray.desktop"
SERVICE="kontroxxl"
RUNTIME_ID="linux-x64"

say() { printf '\033[1;36m==>\033[0m %s\n' "$*"; }
die() { printf '\033[1;31mHATA:\033[0m %s\n' "$*" >&2; exit 1; }

command -v systemctl >/dev/null 2>&1 || die "systemctl bulunamadi; bu betik systemd gerektiriyor."

if [ "$MODE" = "source" ]; then
  command -v dotnet >/dev/null 2>&1 || die "dotnet bulunamadi. .NET SDK kurulu olmali."
  [ -f "$PROJECT" ] || die "Proje bulunamadi: $PROJECT"
fi

# Calisan bir kopya varsa once durdur: acik bir yurutulebilirin uzerine yazmak
# "Text file busy" ile duser.
if systemctl --user is-active --quiet "$SERVICE" 2>/dev/null; then
  say "Calisan servis durduruluyor (yeni dosyalar yazilabilsin diye)."
  systemctl --user stop "$SERVICE"
fi

rm -rf "$INSTALL_DIR"
mkdir -p "$INSTALL_DIR"

if [ "$MODE" = "package" ]; then
  say "Hazir dosyalar kopyalaniyor -> $INSTALL_DIR"
  cp -a "$PAYLOAD/." "$INSTALL_DIR/"
  chmod +x "$INSTALL_DIR/KontroXXL.Linux" "$INSTALL_DIR/KontroXXL.Desktop" 2>/dev/null || true
else
  say "Servis yayinlaniyor ($RUNTIME_ID, self-contained) -> $INSTALL_DIR"
  dotnet publish "$PROJECT" \
    -c Release \
    -r "$RUNTIME_ID" \
    --self-contained true \
    -p:DebugType=none \
    -o "$INSTALL_DIR" \
    --nologo
fi

EXE="$INSTALL_DIR/KontroXXL.Linux"
[ -x "$EXE" ] || die "Yayin sonrasi yurutulebilir bulunamadi: $EXE"

# Faz L2: masaustu arayuzu AYNI klasore yayinlanir. Ikisi de self-contained
# linux-x64/net10.0 oldugu icin paylasilan calisma zamani derlemeleri birebir ayni;
# ikinci yayin yalnizca kendi dosyalarini ekler.
if [ "$MODE" = "source" ]; then
  say "Masaustu arayuzu yayinlaniyor -> $INSTALL_DIR"
  dotnet publish "$DESKTOP_PROJECT" \
    -c Release \
    -r "$RUNTIME_ID" \
    --self-contained true \
    -p:DebugType=none \
    -o "$INSTALL_DIR" \
    --nologo

  cp -f "$REPO_ROOT/icon.png" "$INSTALL_DIR/icon.png"
fi

DESKTOP_EXE="$INSTALL_DIR/KontroXXL.Desktop"
[ -x "$DESKTOP_EXE" ] || die "Masaustu yurutulebiliri bulunamadi: $DESKTOP_EXE"
[ -f "$INSTALL_DIR/icon.png" ] || die "Ikon bulunamadi: $INSTALL_DIR/icon.png"

say "Masaustu girdisi yaziliyor -> $DESKTOP_FILE"
mkdir -p "$DESKTOP_DIR"
cat > "$DESKTOP_FILE" <<DESKTOP
[Desktop Entry]
Type=Application
Name=KontroXXL
Comment=LCD servisinin masaustu panosu
Exec=$DESKTOP_EXE
Icon=$INSTALL_DIR/icon.png
Terminal=false
Categories=Utility;System;Monitor;
StartupWMClass=KontroXXL.Desktop
DESKTOP

# Tepsi ikonu oturumla birlikte acilsin. --tray: pencere acilmaz, yalnizca ikon.
say "Otomatik baslatma yaziliyor -> $AUTOSTART_FILE"
mkdir -p "$AUTOSTART_DIR"
cat > "$AUTOSTART_FILE" <<AUTOSTART
[Desktop Entry]
Type=Application
Name=KontroXXL (tepsi)
Exec=$DESKTOP_EXE --tray
Icon=$INSTALL_DIR/icon.png
Terminal=false
X-GNOME-Autostart-enabled=true
AUTOSTART

update-desktop-database "$DESKTOP_DIR" >/dev/null 2>&1 || true

say "systemd kullanici birimi yaziliyor -> $UNIT_FILE"
mkdir -p "$UNIT_DIR"
cat > "$UNIT_FILE" <<UNIT
[Unit]
Description=KontroXXL — 16x2 LCD ve rotary encoder servisi
Documentation=https://github.com/delibo74/KontroXXL
# Ses (wpctl/PipeWire) ve masaustu oturumu hazir olduktan sonra baslasin.
After=graphical-session.target pipewire.service
PartOf=graphical-session.target

[Service]
Type=simple
ExecStart=$EXE
WorkingDirectory=$INSTALL_DIR

# Kapanista LCD'ye "BYE BYE" yazip seri portu birakmasi icin sure taniyoruz;
# varsayilan 90 sn fazla, 5 sn ise vedanin yarida kalmasina yol acabilir.
KillSignal=SIGTERM
TimeoutStopSec=15

Restart=on-failure
RestartSec=5

# Arduino cikarilip takildiginda ya da NAS kaybolunca surec zaten kendini
# toparliyor; burasi yalnizca gercek cokme icin.
StandardOutput=journal
StandardError=journal

[Install]
WantedBy=default.target
UNIT

say "Birim yukleniyor ve baslatiliyor"
systemctl --user daemon-reload
systemctl --user enable --now "$SERVICE"

sleep 2
systemctl --user --no-pager --lines=10 status "$SERVICE" || true

cat <<NOTE

Kurulum tamam.

  Durum   : systemctl --user status $SERVICE
  Log     : journalctl --user -u $SERVICE -f
  Dosya   : ~/.local/state/KontroXXL/app.log
  Ayarlar : ~/.config/KontroXXL/config.json
  Anahtar : $EXE --set-api-key
  Yollar  : $EXE --where
  Bildirim: $EXE --notify-test
  Arayuz  : $DESKTOP_EXE        (tepsi icin: --tray)
  Soket   : \${XDG_RUNTIME_DIR}/kontroxxl.sock
NOTE

# GNOME'da tepsi ikonu ancak AppIndicator uzantisiyla gorunur: Avalonia'nin TrayIcon'u
# org.kde.StatusNotifierWatcher'a kayit olur, o servisi de bu uzanti saglar. Uzanti
# kapaliyken uygulama YINE CALISIR, yalnizca ikon cikmaz — bunu sessiz birakmak
# kullanicinin "acilmadi" sanip bosuna aramasina yol acar.
if command -v gdbus >/dev/null 2>&1 &&
   [ "$(gdbus call --session --dest org.freedesktop.DBus \
        --object-path /org/freedesktop/DBus \
        --method org.freedesktop.DBus.NameHasOwner \
        org.kde.StatusNotifierWatcher 2>/dev/null)" = "(true,)" ]; then
  : # tepsi calisiyor, soylenecek bir sey yok
elif command -v gnome-extensions >/dev/null 2>&1 &&
     gnome-extensions list 2>/dev/null | grep -q appindicator; then
  IND="$(gnome-extensions list 2>/dev/null | grep appindicator | head -n1)"
  printf '\nTepsi ikonu icin AppIndicator uzantisi ETKIN DEGIL:\n\n'
  printf '  gnome-extensions enable %s\n\n' "$IND"
  printf 'Wayland oturumunda uzanti ancak OTURUM ACILIP KAPANINCA devreye girer.\n'
  printf 'O zamana kadar pencere calisir, tepsi ikonu gorunmez.\n'
else
  printf '\nTepsi ikonu icin bir AppIndicator/StatusNotifier uzantisi gerekiyor\n'
  printf '(GNOME: ubuntu-appindicators@ubuntu.com). Uzanti olmadan pencere calisir,\n'
  printf 'tepsi ikonu gorunmez.\n'
fi

# Linger: kullanici servisleri oturum kapaninca durur. Acmak sudo ister, bu yuzden
# betik DENEMEZ — sudo istemek bu kurulumun "sistem geneline hicbir sey yazmaz"
# sozunu bozar ve etkilesimli olmayan bir kurulumda asili kalir. Yalnizca durumu
# okuyup tek satirlik talimati basiyoruz.
LINGER="$(loginctl show-user "$USER" -p Linger --value 2>/dev/null || echo unknown)"
if [ "$LINGER" = "yes" ]; then
  printf '\nLinger acik: servis siz oturum kapatsaniz da calismaya devam eder.\n\n'
else
  printf '\nNot: kullanici servisleri oturum kapaninca DURUR. Makine acikken siz oturum\n'
  printf 'acmadan da calismasi icin su tek satiri SIZ calistirin (sudo ister):\n\n'
  printf '  sudo loginctl enable-linger %s\n\n' "$USER"
fi
