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

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO_ROOT/src/KontroXXL.Linux/KontroXXL.Linux.csproj"

INSTALL_DIR="${KONTROXXL_INSTALL_DIR:-$HOME/.local/opt/KontroXXL}"
UNIT_DIR="$HOME/.config/systemd/user"
UNIT_FILE="$UNIT_DIR/kontroxxl.service"
SERVICE="kontroxxl"
RUNTIME_ID="linux-x64"

say() { printf '\033[1;36m==>\033[0m %s\n' "$*"; }
die() { printf '\033[1;31mHATA:\033[0m %s\n' "$*" >&2; exit 1; }

command -v dotnet  >/dev/null 2>&1 || die "dotnet bulunamadi. .NET SDK kurulu olmali."
command -v systemctl >/dev/null 2>&1 || die "systemctl bulunamadi; bu betik systemd gerektiriyor."
[ -f "$PROJECT" ] || die "Proje bulunamadi: $PROJECT"

# Calisan bir kopya varsa once durdur: acik bir yurutulebilirin uzerine yazmak
# "Text file busy" ile duser.
if systemctl --user is-active --quiet "$SERVICE" 2>/dev/null; then
  say "Calisan servis durduruluyor (yeni dosyalar yazilabilsin diye)."
  systemctl --user stop "$SERVICE"
fi

say "Yayinlaniyor ($RUNTIME_ID, self-contained) -> $INSTALL_DIR"
rm -rf "$INSTALL_DIR"
mkdir -p "$INSTALL_DIR"
dotnet publish "$PROJECT" \
  -c Release \
  -r "$RUNTIME_ID" \
  --self-contained true \
  -p:DebugType=none \
  -o "$INSTALL_DIR" \
  --nologo

EXE="$INSTALL_DIR/KontroXXL.Linux"
[ -x "$EXE" ] || die "Yayin sonrasi yurutulebilir bulunamadi: $EXE"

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
NOTE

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
