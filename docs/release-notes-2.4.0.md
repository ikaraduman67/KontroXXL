# KontroXXL 2.4.0

TrueNAS JSON-RPC (WebSocket) istemcisi; REST 26.04'te kalkıyor; geri dönüş UseLegacyRestApi=true.

## Değişiklikler

- TrueNAS bağlantısı artık WebSocket üzerinden JSON-RPC 2.0 (`reporting.realtime`); Windows ve Linux.
- Eski REST istemcisi duruyor: `config.json` içinde `UseLegacyRestApi` değerini `true` yapıp uygulamayı/servisi yeniden başlatın.

## Yükseltme

- **Windows:** tepsi menüsünden "Güncellemeleri Denetle".
- **Linux:** Release'ten `KontroXXL-2.4.0-linux-x64.tar.gz` indir, `./install-linux.sh`.

## Testler

491 (421 Core + 23 Shared + 38 Desktop + 9 Linux).
