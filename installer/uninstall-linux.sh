#!/usr/bin/env bash
#
# KontroXXL — Linux kaldirma (Faz L1)
#
# Servisi durdurur, birimi ve kurulum dizinini siler.
#
# KULLANICI VERISI SILINMEZ: ~/.config/KontroXXL (ayarlar) ve
# ~/.local/state/KontroXXL (log + API anahtari) yerinde kalir. Bu, Windows
# kurulumundaki kuralin aynisi (%APPDATA% kaldirmada korunur) ve Faz 2'nin
# "kurtarilabilir kullanici verisini yok etme" kuralinin geregi.
# Gercekten silmek isteyen ikisini elle siler; betik bunu SORMADAN yapmaz.
#
set -euo pipefail

INSTALL_DIR="${KONTROXXL_INSTALL_DIR:-$HOME/.local/opt/KontroXXL}"
UNIT_FILE="$HOME/.config/systemd/user/kontroxxl.service"
SERVICE="kontroxxl"

say() { printf '\033[1;36m==>\033[0m %s\n' "$*"; }

if command -v systemctl >/dev/null 2>&1; then
  if systemctl --user list-unit-files 2>/dev/null | grep -q "^${SERVICE}.service"; then
    say "Servis durduruluyor ve devre disi birakiliyor"
    systemctl --user disable --now "$SERVICE" 2>/dev/null || true
  fi
fi

if [ -f "$UNIT_FILE" ]; then
  say "Birim siliniyor: $UNIT_FILE"
  rm -f "$UNIT_FILE"
  command -v systemctl >/dev/null 2>&1 && systemctl --user daemon-reload || true
fi

if [ -d "$INSTALL_DIR" ]; then
  say "Kurulum dizini siliniyor: $INSTALL_DIR"
  rm -rf "$INSTALL_DIR"
fi

cat <<NOTE

Kaldirildi.

Kullanici verisi KORUNDU (kasten):
  ~/.config/KontroXXL        ayarlar
  ~/.local/state/KontroXXL   log ve API anahtari

Bunlari da silmek isterseniz elle:
  rm -rf ~/.config/KontroXXL ~/.local/state/KontroXXL

NOTE
