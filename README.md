# KontroXXL

A Windows tray application that puts live PC and TrueNAS telemetry on a physical
16×2 I²C character LCD, and turns a rotary encoder next to that LCD into a remote
control for the NAS.

Nothing is displayed on the PC unless you ask for it: the app lives in the system
tray, talks to an ATmega328 over USB serial, and keeps the little screen on your desk
updated with CPU load, GPU temperature, RAM, network throughput, NAS pool usage and
alerts. Click the encoder and the same screen becomes a menu — start or stop a TrueNAS
app, look at pool capacity, run a shortcut on the PC, or reboot/shut down the NAS.

**Status:** v2.2.2, in use. 293 unit tests, no hardware required to run them.

---

## What it looks like

The LCD cycles through four pages (press **Back** to advance, turn the encoder for volume):

| Page | Line 0 | Line 1 |
|---|---|---|
| 0 | `CPU:76%   3.60G` | `RAM:42%   04:35` |
| 1 | `GPU:45% 68C` | `Fan:30% 7Mbps` |
| 2 | `NAS:55% 42C` | `↑3Mb ↓0Mb` |
| 3 | `> NAS DASHBOARD` | `2 SYSTEM ALERTS!` |

Clicking the encoder opens the menu: **NAS APPS** · **NAS POOLS** · **SHORTCUTS** ·
**NAS POWER**. Turning the encoder anywhere in *Home* mode temporarily replaces the
page with a volume bar for two seconds, then returns.

The Windows side also has a full dashboard window (PC stats, NAS stats, NAS apps,
quick actions, settings) that you open from the tray icon.

---

## How it works — "thin client"

The Arduino holds no state and knows nothing about NAS pools or CPUs. It is a dumb
terminal: it draws whatever text the PC sends and reports encoder events back. All
polling, formatting and menu logic runs on the PC, which is what makes 2 KB of SRAM
enough.

```mermaid
flowchart LR
    subgraph PC["Windows PC — .NET 8"]
        T["TrayApplicationContext<br/>4 independent timers"]
        C["KontroXXL.Core<br/>formatting · menu state · config · log"]
        U["MainForm<br/>dashboard UI"]
        T <--> C
        T <--> U
    end
    W["WMI · nvidia-smi<br/>CPU / RAM / GPU / net"] --> T
    N["TrueNAS REST API<br/>pools · apps · alerts · power"] <--> T
    T -- "L0= / L1= / B1= / CLR / ON / OFF" --> A
    A -- "EV:UP / EV:DN / EV:CLICK / EV:BACK" --> T
    A["Arduino ATmega328<br/>arduino_kontrol.ino"] -- "I²C 0x27" --> L["16×2 LCD"]
```

Four independent loops drive it, each with its own period in `config.json`
(`LcdIntervalMs`, `PcIntervalMs`, `NasIntervalMs`, `ConfigFlushIntervalMs`) — a slow
NAS API call can never stall the LCD refresh. See `DOCS.md` §3.2.

---

## Hardware

| Part | Notes |
|---|---|
| Arduino Uno or Nano (ATmega328P) | Any 5 V ATmega328 board; the PC's USB supplies power |
| 16×2 character LCD with I²C backpack | PCF8574, address **0x27**, bus clocked at 400 kHz |
| Rotary encoder with push-button | KY-040 or equivalent |
| Momentary push-button | The "Back" key |

### Wiring

![KontroXXL wiring diagram](docs/images/wiring.svg)

| Arduino pin | Goes to | Firmware |
|---|---|---|
| `A4` (SDA) | LCD backpack `SDA` | `Wire` @ 400 kHz |
| `A5` (SCL) | LCD backpack `SCL` | — |
| `5V` / `GND` | LCD `VCC` / `GND` | — |
| `D2` | Encoder `CLK` | `attachInterrupt(INT0, CHANGE)` |
| `D4` | Encoder `DT` | polled inside the ISR |
| `D6` | Encoder `SW` (push) | 350 ms debounce |
| `D7` | Back button | 350 ms debounce |
| `GND` | Encoder `GND`, button's other leg | — |

All four inputs are `INPUT_PULLUP`, so each switch simply shorts its pin to ground —
no external resistors. **`D2` is the only interrupt line**; moving the encoder's `CLK`
to another pin requires changing the firmware, because `attachInterrupt` on an
ATmega328 only works on `D2`/`D3`.

Two turns of the detent are required before an event is emitted (`abs(encoderStep) >= 2`),
which is what keeps cheap encoders from firing twice per click.

### Flashing the firmware

`firmware/arduino_kontrol/arduino_kontrol.ino`, built with the Arduino IDE:
install the **LiquidCrystal_I2C** library, select your ATmega328 board, upload.
`firmware/eski-versiyon.ino.txt` is the pre-v2 firmware, kept for reference only —
it is the "fat client" version and is not compatible with this app.

If your LCD stays blank, the backpack is probably at `0x3F` instead of `0x27`; change
the address in the `LiquidCrystal_I2C lcd(0x27, 16, 2);` line.

---

## Serial protocol

115200 baud, `\n`-terminated ASCII lines.

**PC → Arduino**

| Command | Meaning | Example |
|---|---|---|
| `L0=<16 chars>` | Write top line (padded/truncated to 16) | `L0=CPU:76%   3.60G` |
| `L1=<16 chars>` | Write bottom line | `L1=RAM:42%   04:35` |
| `B1=<0-100>` | Draw a progress bar on the bottom line | `B1=72` |
| `CLR` | Clear the display | — |
| `ON` / `OFF` | Backlight fade in / out (`OFF` is sent on exit) | — |

**Arduino → PC**

| Message | Trigger |
|---|---|
| `EV:UP` | Encoder turned clockwise |
| `EV:DN` | Encoder turned counter-clockwise |
| `EV:CLICK` | Encoder button pressed |
| `EV:BACK` | Back button pressed |
| `CMD:READY` | Boot, or no serial traffic within the first 2 s |

The firmware also runs a watchdog: 20 seconds with no incoming byte and it fades the
backlight out; the next byte wakes it up again. So the LCD goes dark by itself when the
PC sleeps, without any shutdown handshake.

---

## Building

```bash
dotnet build KontroXXL.sln -c Debug
dotnet test
dotnet run --project src/KontroXXL_WinApp
```

Requires the .NET SDK 8.0 (this repository is built and tested with 8.0.301).

Only one instance runs: the app is guarded by a mutex, and a second `dotnet run` exits
immediately.

---

## Installing

Running `installer/pack.ps1` produces `releases/KontroXXL-win-Setup.exe` (Velopack).
Double-click it; the app installs into `%LOCALAPPDATA%\KontroXXL` and gets Start-menu
and desktop shortcuts.

- **Expect a SmartScreen warning** — the package is unsigned. *More info* → *Run anyway*.
- The build is framework-dependent; on a clean machine the bootstrapper installs the
  .NET 8 Desktop runtime first (`--framework net8.0-x64-desktop`).
- **Uninstalling** removes the app and its shortcuts but deliberately keeps
  `%APPDATA%\KontroXXL\` — your settings and API key survive.
- Updates: tray → **Check for Updates**. No update feed (`UpdateFeedUrl`) is configured
  yet, so today it only reports that.

`<Version>` in `Directory.Build.props` is the single source of the version number; the
installer package and the Settings → *About* line both read it.

---

## Configuration

`config.json` lives in **`%APPDATA%\KontroXXL\config.json`**, together with the log and
crash files. If an old `config.json` is found next to the executable it is migrated once
on first start — copied only if the target does not exist, never overwritten.

The **TrueNAS API key is encrypted with DPAPI** (`TruenasApiKeyProtected`, bound to your
Windows user profile); the plaintext field is no longer written. If the key cannot be
decrypted — a new machine, a different profile — the Settings tab shows a red warning and
asks for it again instead of silently running without one. Either way, don't commit
`config.json`; it is in `.gitignore`.

The COM port can be left empty in Settings: `SerialLink.DetectArduinoPort` then looks for
an Arduino/CH340/CP210x device through WMI and picks it. The link also repairs itself —
a two-second watcher loop reconnects after the cable is pulled and plugged back in.

**Close the app before editing `config.json` by hand** (tray → Exit). While it runs, the
flush timer rewrites the file from memory within `ConfigFlushIntervalMs` (30 s by default),
so hand edits made on a running app are reverted a few seconds later. Close, edit, restart.

---

## Repository layout

| Path | Contents |
|---|---|
| `src/KontroXXL.Core` | Platform-independent logic — LCD formatting, menu state machine, logging, config. **Contains no Windows API.** |
| `src/KontroXXL_WinApp` | WinForms UI, tray icon and hardware access (to be replaced by Avalonia in Phase 4) |
| `tests/KontroXXL.Core.Tests` | xUnit, 293 tests, no hardware needed |
| `firmware/arduino_kontrol` | ATmega328 firmware (`.ino`) |
| `installer/` | `publish.ps1` (release profile) + `pack.ps1` (Velopack setup package) |
| `docs/` | Release notes, specs and phase plans |

### Layering rule

`KontroXXL.Core` may not reference `System.Windows.Forms`, `System.IO.Ports`,
`System.Management`, `Microsoft.Win32.Registry`, `AudioSwitcher.*` or `Avalonia`.
The rule is enforced by `ArchitectureTests`; because it matches on prefixes, sub-assemblies
such as `AudioSwitcher.AudioApi.CoreAudio` and `Avalonia.Controls`/`Avalonia.Base` are
caught too.

---

## More documentation

`DOCS.md` covers the architecture, the startup sequence, the LCD protocol internals and
troubleshooting; `TODO.md` is the open work list. Both of those, along with the specs and
phase plans under `docs/superpowers/`, are written in Turkish.
