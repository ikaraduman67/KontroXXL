# KontroXXL

Live PC and TrueNAS telemetry on a physical 16×2 I²C character LCD, with the rotary
encoder next to that LCD acting as a remote control for the NAS.

Two hosts, one brain: a **Windows tray application** (the original) and, on Linux, a
**headless service** (Phase L1) with an **Avalonia desktop app** beside it (Phase L2).
All of them drive the same firmware over the same frozen serial protocol and share the
same formatting, menu state machine and alert policy — the logic lives in
`KontroXXL.Core` and `KontroXXL.Shared`, not in any front end.

Nothing is displayed on the PC unless you ask for it: the app lives in the system
tray, talks to an ATmega328 over USB serial, and keeps the little screen on your desk
updated with CPU load, GPU temperature, RAM, network throughput, NAS pool usage and
alerts. Click the encoder and the same screen becomes a menu — start or stop a TrueNAS
app, look at pool capacity, run a shortcut on the PC, or reboot/shut down the NAS.

**Status:** v2.3.0, in use. 468 unit tests (421 Core + 38 Desktop + 9 Linux), no
hardware required to run them. The Windows machine has been retired; the Linux service
is what runs today, and every release ships for both platforms.

---

## Installing

Grab the latest [release](https://github.com/delibo74/KontroXXL/releases). Each one
carries both platforms.

### Windows

Download **`KontroXXL-win-Setup.exe`** and run it. The installer pulls the .NET 8
Desktop runtime itself if the machine does not have it. Updates arrive in-app through
Velopack (tray → *Güncellemeleri Denetle*).

### Linux (x64)

Download **`KontroXXL-<version>-linux-x64.tar.gz`**, unpack it and run the installer.
No `sudo`, no .NET needed — the package carries its own runtime.

```bash
tar xzf KontroXXL-<version>-linux-x64.tar.gz
cd KontroXXL-<version>-linux-x64
./install-linux.sh
```

It publishes into `~/.local/opt/KontroXXL`, registers a **systemd user service**
(`kontroxxl.service`, enabled and started), adds a desktop entry and starts the tray
icon at login. Then:

```bash
systemctl --user status kontroxxl                        # is the service up
~/.local/opt/KontroXXL/KontroXXL.Linux --set-api-key     # your TrueNAS key
~/.local/opt/KontroXXL/KontroXXL.Desktop                 # open the dashboard
```

Debian and Ubuntu can use the `.deb` instead. It installs to `/opt/kontroxxl` and
ships the unit at `/usr/lib/systemd/user/kontroxxl.service`; **enabling it is yours
to do**, because a package script cannot reliably enable a user unit:

```bash
sudo apt install ./kontroxxl_<version>_amd64.deb
systemctl --user enable --now kontroxxl
```

Two things worth knowing up front. A user service **stops when you log out** — `sudo
loginctl enable-linger $USER` keeps it running without a session. And the tray icon
needs an AppIndicator extension on GNOME (see *The desktop app* below); without it the
window still works, only the tray icon is missing.

Building from a clone instead: `installer/install-linux.sh` from the repository root
does the same thing, compiling as it goes. `installer/pack-linux.sh` builds the
release artifacts.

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
    subgraph PC["PC — Windows tray app or Linux service"]
        T["TrayApplicationContext (Win)<br/>KontroXXL.Linux hosted services<br/>4 independent loops"]
        C["KontroXXL.Core + .Shared<br/>formatting · menu state · config · log · parsers"]
        U["MainForm<br/>dashboard UI (Windows only)"]
        T <--> C
        T <--> U
    end
    W["WMI (Win) · /proc, /sys (Linux)<br/>nvidia-smi · CPU / RAM / GPU / net"] --> T
    N["TrueNAS JSON-RPC (wss)<br/>pools · apps · alerts · power"] <--> T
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
DOTNET_ROLL_FORWARD=Major dotnet build KontroXXL.sln -c Release
DOTNET_ROLL_FORWARD=Major dotnet test KontroXXL.sln
dotnet run --project src/KontroXXL.Linux      # Linux service
```

`KontroXXL.Core`, `KontroXXL.Shared` and the Core tests target **net8.0**;
`KontroXXL.Linux` and its tests target **net10.0**. The development machine has SDK
10.0.x and **no .NET 8 runtime**, which is why the net8.0 test assembly needs
`DOTNET_ROLL_FORWARD=Major` — it is a runtime-selection flag, not a workaround for a
build problem. Install a .NET 8 runtime and it becomes unnecessary.

`KontroXXL_WinApp` targets `net8.0-windows`. It carries `EnableWindowsTargeting` so
the solution still *builds* on Linux (the reference packs come from NuGet); it of
course still only *runs* on Windows.

The Windows app allows only one instance: it is guarded by a mutex, and a second
`dotnet run` exits immediately. The Linux service relies on systemd for the same
guarantee.

---

## Installing on Windows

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

## Running on Linux

The Linux side is a **headless systemd user service** plus a **separate desktop app**.
The service opens the serial port, drives the LCD and answers the encoder; everything
the Windows tray did with four timers is done here by six hosted services (PC
telemetry, NAS poll, LCD render + serial, config flush, sleep watcher, IPC server).
The desktop app is optional — the LCD works whether or not anything is watching.

```bash
installer/install-linux.sh                 # publish + enable + start
systemctl --user status kontroxxl          # is it running
journalctl --user -u kontroxxl -f          # live log (if journald keeps user logs)
tail -f ~/.local/state/KontroXXL/app.log   # the durable log, always written
installer/uninstall-linux.sh               # remove (keeps your settings and key)
```

The installer publishes **self-contained** `linux-x64` into `~/.local/opt/KontroXXL`,
writes `~/.config/systemd/user/kontroxxl.service` and runs `systemctl --user enable
--now`. No `sudo`, nothing outside your home directory. User services stop when you log
out; `sudo loginctl enable-linger $USER` keeps it alive without a session.

### Where things live

| What | Path |
|---|---|
| Settings | `$XDG_CONFIG_HOME/KontroXXL/config.json` → `~/.config/KontroXXL/config.json` |
| Log (rotating) | `$XDG_STATE_HOME/KontroXXL/app.log` → `~/.local/state/KontroXXL/app.log` |
| API key | `secret-tool` if installed, otherwise `~/.local/state/KontroXXL/apikey`, mode `0600` |
| Program | `~/.local/opt/KontroXXL/` |

`KontroXXL.Linux --where` prints all four plus the serial device it would open.

### The API key

`config.json` never contains the key itself, only a pointer (`linux-file:v1` or
`linux-keyring:v1`). Set it without a GUI:

```bash
~/.local/opt/KontroXXL/KontroXXL.Linux --set-api-key    # reads one line from stdin
```

A `config.json` carried over from Windows holds a **DPAPI blob**, which cannot be
decrypted here. The service says so, disables the NAS module — and **leaves the blob
alone**. Go back to Windows and your key is still there. A plaintext `TruenasApiKey`
from a pre-Phase-2 file is migrated into the secret store on first start, exactly as
Windows does it.

### Telemetry sources

| Reading | Source |
|---|---|
| CPU % | `/proc/stat`, difference of two samples, `iowait` counted as idle |
| CPU GHz | `/sys/.../cpufreq/scaling_cur_freq`, falling back to `/proc/cpuinfo` |
| RAM % | `/proc/meminfo`, `MemAvailable` (**not** `MemFree`) |
| Network | `/sys/class/net/<if>/statistics`, interface from `/proc/net/route` |
| GPU | `nvidia-smi --query-gpu=utilization.gpu,temperature.gpu,fan.speed` |
| Volume | `wpctl get-volume` / `set-volume @DEFAULT_AUDIO_SINK@` |

Every parser is a pure function in `KontroXXL.Core/Telemetry`, tested against output
captured from a real machine. All of them parse with the invariant culture: on a
`tr-TR` desktop a culture-sensitive parse reads `0.81` as `81`.

### Serial port

Leave `ArduinoPort` empty and the service prefers `/dev/serial/by-id/…` (stable across
reboots) over `/dev/ttyUSB0` (renumbers by plug order). Detection matches vendor ids and
adapter families, not just the string `CH340` — the CH340 on this desk enumerates as
`usb-1a86_USB2.0-Serial-if00-port0`, with no `CH340` anywhere in the name. The resolved
path is written back to `config.json` so the next start does not have to search.

You need write access to the device; on many systems that means being in `dialout`.
Here `/dev/ttyUSB0` is mode `crw-rw-rw-`, so no group change was needed.

### Shortcuts

The `Shortcuts` list is interpreted as **shell commands** and run with `/bin/sh -c`
(`Path` plus `Arguments`, joined by a space):

```json
"Shortcuts": [
  { "Name": "Obsidian", "Path": "flatpak run md.obsidian.Obsidian", "Arguments": "" }
]
```

When the list is empty the **SHORTCUTS entry disappears from the menu** and the
numbering closes up — `1. NAS APPS`, `2. NAS POOLS`, `3. NAS POWER`.

### Shutdown and sleep

`SIGTERM`/`SIGINT` (so `systemctl --user stop`, logout, reboot) flushes the config,
writes `BYE BYE` to the LCD, sends `OFF` and releases the port. Sleep and wake are
picked up from `org.freedesktop.login1`'s `PrepareForSleep` signal, watched through
`gdbus monitor` rather than a D-Bus library dependency.

Since Phase L1.5 the service also **holds a delay inhibitor** (`systemd-inhibit
--what=sleep --mode=delay`), so the order is guaranteed: flush the config, write the
goodbye, *then* release the lock and let the machine suspend. Without
`systemd-inhibit` on `PATH` it degrades to the Phase L1 behaviour — the goodbye is
attempted but not guaranteed, which is harmless because the firmware's own 20-second
watchdog fades the backlight when serial traffic stops.

New NAS alerts also raise a **desktop notification** through `notify-send`
(`AlertNotificationPolicy` decides, exactly as on Windows; `NotifyOnNasAlerts` turns
it off). Check the wiring with `KontroXXL.Linux --notify-test`.

### Diagnostics

| Variable | Effect |
|---|---|
| `KONTROXXL_TRACE_SERIAL=1` | logs every byte-line sent to and received from the Arduino |
| `KONTROXXL_INJECT_EVENTS="BACK:15,CLICK:5"` | feeds synthetic encoder events into the real input path, for verifying page rendering on a machine nobody is sitting at |

Both are off unless the variable is set.


## The desktop app (Phase L2)

![The PC page](docs/images/linux-dashboard.png)

`KontroXXL.Desktop` is an Avalonia 11 application: a tray icon and a resizable window
with five pages — **PC** (CPU/RAM/GPU gauges, CPU clock, network, small history
charts), **NAS** ([pools, alerts, services, uptime](docs/images/linux-nas.png)),
**[NAS Apps](docs/images/linux-apps.png)** (list, start, stop, restart), **Quick
actions** (NAS power, LCD backlight, refresh) and **Settings**.

It is a rewrite, not a port. `MainForm`'s 1503 lines are full of absolute `Location`
values and hand-drawn WinForms controls; what carried over is the visual language, laid
out in `Grid`/`DockPanel` so the window actually stretches (minimum 1000×680).

### It never touches the serial port

Two processes cannot own one serial port, and two writers cannot own one
`config.json`. So the app opens neither. It connects to the service over a **Unix
domain socket** at `$XDG_RUNTIME_DIR/kontroxxl.sock` (mode `0600`, no network socket)
and speaks a JSON line protocol — one object per line, UTF-8, defined and unit-tested
in `KontroXXL.Core/Ipc`.

| Direction | `t` | Meaning |
|---|---|---|
| server → client | `hello` | protocol version, service version |
| server → client | `state` | full snapshot: PC, NAS, the LCD's current two lines, config |
| server → client | `ack` | result of a command |
| client → server | `cmd` | `catalog.refresh`, `app.start/stop/restart`, `nas.power`, `lcd.on/off`, `config.reload`, `config.set`, `config.setApiKey` |

A snapshot is pushed on connect and then once a second. Malformed lines and unknown
message types are skipped rather than fatal, in both directions, so an older UI can
talk to a newer service.

With no service listening the window still opens, keeps the last state it saw, says so
and disables every command. Watch it yourself:

```bash
socat - UNIX-CONNECT:$XDG_RUNTIME_DIR/kontroxxl.sock
```

### Settings

The app never writes `config.json`; it sends `config.set` with **only the fields you
edited**, and an arriving snapshot refreshes **only the fields you have not touched**.
Neither side overwrites the other mid-edit, and the service stays the single writer.
The API key is write-only: the service reports whether one exists, never what it is,
and a new key walks the same policy and secret store as `--set-api-key`.

### The tray icon needs an extension on GNOME

Avalonia's `TrayIcon` registers with `org.kde.StatusNotifierWatcher`, which GNOME does
not provide on its own. Install and enable an AppIndicator extension:

```bash
gnome-extensions enable ubuntu-appindicators@ubuntu.com
```

On Wayland a newly enabled extension only takes effect after you log out and back in.
`install-linux.sh` asks the session bus whether the watcher actually has an owner and
prints this line if it does not. Without it the app runs fine — window, dashboard,
commands, notifications — you just launch it from the applications menu instead of a
tray icon.

---

## Configuration

> This section describes the **Windows** app. For the Linux paths, the secret store and
> shell shortcuts see *Running on Linux* above; the JSON schema is identical on both.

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
| `src/KontroXXL.Core` | Platform-independent logic with **no package dependencies at all** — LCD formatting and painting, menu state machine and layout, telemetry parsers, serial port resolution, logging, config paths, policies, the IPC protocol |
| `src/KontroXXL.Shared` | Platform-independent but *dependent* code that Core may not take: `AppConfig` (Newtonsoft), `SerialLink` (System.IO.Ports), `TruenasClient` (HTTP). `net8.0;net10.0`, used by both front ends |
| `src/KontroXXL_WinApp` | WinForms UI, tray icon and Windows hardware access |
| `src/KontroXXL.Linux` | Headless service: hosted services, `/proc` and `/sys` readers, secret store, systemd integration, the socket server |
| `src/KontroXXL.Desktop` | Avalonia 11 dashboard and tray icon; talks to the service over the socket, never to the hardware |
| `tests/KontroXXL.Core.Tests` | xUnit, 421 tests, no hardware needed |
| `tests/KontroXXL.Desktop.Tests` | xUnit, 38 ViewModel tests, no display needed |
| `tests/KontroXXL.Linux.Tests` | xUnit, 9 tests for the Linux-specific parts |
| `firmware/arduino_kontrol` | ATmega328 firmware (`.ino`) |
| `installer/` | `publish.ps1` + `pack.ps1` (Windows, Velopack) · `install-linux.sh` + `uninstall-linux.sh` (systemd user service) · `pack-linux.sh` (tar.gz + .deb) |
| `.github/workflows/release.yml` | One tag, one release, both platforms' artifacts |
| `docs/` | Release notes, specs and phase plans |

### Layering rule

`KontroXXL.Core` may not reference `System.Windows.Forms`, `System.IO.Ports`,
`System.Management`, `Microsoft.Win32.Registry`, `AudioSwitcher.*` or `Avalonia`.
Code that is platform-independent but needs one of those (or Newtonsoft) goes to
`KontroXXL.Shared` instead — never copied into a front end. The IPC message types are
in Core deliberately: both ends of the socket must agree on them, and `System.Text.Json`
is part of the shared framework rather than a package.
The rule is enforced by `ArchitectureTests`; because it matches on prefixes, sub-assemblies
such as `AudioSwitcher.AudioApi.CoreAudio` and `Avalonia.Controls`/`Avalonia.Base` are
caught too.

---

## More documentation

`DOCS.md` covers the architecture, the startup sequence, the LCD protocol internals and
troubleshooting; `HANDOFF.md` is the current state of play; `TODO.md` is the open work
list; `docs/superpowers/plans/2026-09-14-linux-port-L1.md` and `…-L2.md` are the Linux port
plans. All of those, along with the specs and phase plans under `docs/superpowers/`,
are written in Turkish.
