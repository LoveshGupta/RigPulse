<div align="center">

<img src="docs/screenshots/rigpulse-logo.png" alt="RigPulse Logo" width="88" height="88" />

# RigPulse

**Real-time Windows hardware telemetry dashboard bundled with LibreHardwareMonitor**

[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-5b8cff?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/LoveshGupta/RigPulse/releases)
[![LibreHardwareMonitor](https://img.shields.io/badge/Bundled-LibreHardwareMonitor%20v0.9.6-2ee6a6?style=for-the-badge)](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
[![License: MIT](https://img.shields.io/badge/License-MIT-b36bff?style=for-the-badge)](LICENSE)
[![Build](https://img.shields.io/github/actions/workflow/status/LoveshGupta/RigPulse/release.yml?style=for-the-badge&label=CI%20Build)](https://github.com/LoveshGupta/RigPulse/actions)

[**Download Installer (`RigPulseSetup.exe`)**](https://github.com/LoveshGupta/RigPulse/releases/latest) · [Features](#-features) · [Screenshots](#-screenshots) · [Silent Install](#-silent-installation) · [Build from Source](#-building-from-source)

<br />

<img src="docs/screenshots/dashboard-dark.png" alt="RigPulse Dark Dashboard" width="100%" />

</div>

---

## Overview

**RigPulse** turns your live hardware sensors into a sleek, zero-configuration Windows desktop application. During installation, **RigPulse Setup** bundles [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (`v0.9.6`), automatically detects your active LAN IPv4 address and a free TCP port, configures LibreHardwareMonitor's Remote Web Server, adds the Windows Firewall & URL ACL rules, and connects the dashboard directly to `http://<IP>:<Port>/data.json`.

No manual XML editing, no guessing ports, and no browser address-bar clutter.

---

## ✨ Features

| Feature | Description |
| --- | --- |
| **Zero-Touch Installer** | Auto-detects active LAN IPv4 & free TCP port (starting at `8085`), writes `LibreHardwareMonitor.config`, adds Firewall + `urlacl` rules, launches LHM + RigPulse, and auto-closes on completion. |
| **Native WebView2 Desktop App** | Smooth 60fps glassmorphic UI with dark DWM title bar, high-DPI (`PerMonitorV2`) scaling, and persistent window geometry. |
| **Customizable Sensors Drawer** | Toggle built-in cards (`CPU`, `GPU`, `Memory`, `Storage`, `Fans`, `Cabinet Power`, `Network`), unmonitor individual drives or fans, remap AIO/cabinet fans & NICs, and pin any sensor with live sparklines. |
| **Fullscreen Sensor-Display Mode** | Dedicated **Full** button (`F11` / `Esc`) expands borderlessly across any primary or secondary mini-monitor and remembers fullscreen state across launches. |
| **Smart Tray Lifecycle** | Minimize button hides directly to the system tray; single left-click toggles Show/Hide; closing RigPulse cleanly shuts down the bundled LibreHardwareMonitor process. |
| **Cross-Restart Persistence** | Sensor customizations, theme (`Dark` / `Light` / `System`), history window (`5m` / `15m` / `30m`), and refresh rate persist in `%LocalAppData%\RigPulse\dashboard-prefs.json` + JSON Export/Import. |
| **Live Server Reconfiguration** | Press `Ctrl+,` or use the tray menu → **Configure Server IP & Port...** to switch IP/port and restart LHM's Remote Web Server anytime. |

---

## 📸 Screenshots

### Customize Sensors & Monitored Sensors Card
Search all live hardware devices and sensors reported by LibreHardwareMonitor, toggle built-in cards or drives/fans, or pin any custom sensor (`Voltage`, `VRM Temp`, `Hot Spot`, `Core Clock`) with live sparklines.

<p align="center">
  <img src="docs/screenshots/sensors-drawer.png" alt="RigPulse Customize Sensors Drawer" width="49%" />
  &nbsp;
  <img src="docs/screenshots/custom-sensors.png" alt="RigPulse Pinned Monitored Sensors" width="49%" />
</p>

### Frosted Glass Light Theme & Modern Auto-Configuring Setup
<p align="center">
  <img src="docs/screenshots/dashboard-light.png" alt="RigPulse Frosted Glass Light Theme" width="58%" />
  &nbsp;&nbsp;
  <img src="docs/screenshots/installer.png" alt="RigPulse Modern Installer" width="38%" />
</p>

---

## 🚀 Quick Install

1. Download **`RigPulseSetup.exe`** from the [**Latest Release**](https://github.com/LoveshGupta/RigPulse/releases/latest) *(and verify with `RigPulseSetup.exe.sha256` if desired)*.
2. Run **`RigPulseSetup.exe`** and accept the UAC prompt so it can configure LibreHardwareMonitor, Windows Firewall, and `Program Files\RigPulse`.
3. Click **Install** — RigPulse configures the Remote Web Server, launches LibreHardwareMonitor + RigPulse, and closes the installer automatically.

> [!WARNING]
> **Windows SmartScreen & Security Prompt ("Windows protected your PC")**
>
> Because `RigPulseSetup.exe` and `RigPulse.exe` are currently **unsigned** open-source binaries (no paid Authenticode code-signing certificate yet) and request **Administrator** privileges for LibreHardwareMonitor hardware sensor drivers, Windows may display *"Windows protected your PC"* or an *"Unknown publisher"* UAC warning—or block installation until confirmed.
>
> **How to verify & install safely:**
> 1. *(Optional)* Verify the installer checksum against `RigPulseSetup.exe.sha256`:
>    ```powershell
>    Get-FileHash .\RigPulseSetup.exe -Algorithm SHA256
>    ```
> 2. On the **Windows protected your PC** dialog, click **More info** → **Run anyway**.
> 3. On the **User Account Control** prompt, click **Yes**.
> 4. Alternatively, you can inspect the source and [build the installer locally](#%EF%B8%8F-building-from-source) in seconds.

> **Requirements:** Windows 10 or Windows 11 (64-bit). `.NET Framework 4.7.2+` and `Microsoft Edge WebView2 Runtime` are built into modern Windows 10/11 installations.

### Silent Installation

```powershell
.\RigPulseSetup.exe /S
```

Optional CLI flags:
```powershell
.\RigPulseSetup.exe /S `
  --dir="C:\Program Files\RigPulse" `
  --ip=192.168.1.11 `
  --port=8085 `
  --autostart `
  --no-launch `
  --no-firewall
```

| Flag | Description |
| --- | --- |
| `/S`, `--silent` | Run unattended installation without GUI |
| `--dir="<path>"` | Custom installation directory (default: `C:\Program Files\RigPulse`) |
| `--ip=<ipv4\|*>` | Override auto-detected listener IPv4 address |
| `--port=<1024-65535>` | Override auto-detected free TCP port |
| `--autostart` | Create sign-in Task Scheduler tasks for LibreHardwareMonitor & RigPulse |
| `--no-launch` | Do not start LibreHardwareMonitor or RigPulse after install |
| `--no-firewall` | Skip adding the Windows Firewall inbound TCP rule |

---

## ⌨️ Controls & Shortcuts

| Action | Shortcut / Trigger |
| --- | --- |
| Toggle Show / Hide from Tray | **Single left-click** on tray icon |
| Minimize to Tray | Click window **Minimize (`_`)** button |
| Exit RigPulse & LibreHardwareMonitor | Click window **Close (`✕`)** or Tray → **Exit** |
| Toggle Fullscreen | **Full** header button, **`F11`**, or Tray → **Fullscreen** |
| Exit Fullscreen / Close Drawer | **`Esc`** |
| Configure Server IP & Port | **`Ctrl+,`** or Tray → **Configure Server IP & Port...** |
| Toggle Start on Sign-in | Tray → **Start on Windows Sign-in** |
| Reload Dashboard | **`F5`** or **`Ctrl+R`** |
| Open WebView2 DevTools | **`F12`** |

---

## 🛠️ Building from Source

RigPulse compiles directly using Windows' built-in `.NET Framework 4.x` C# compiler (`csc.exe`) and PowerShell—no Visual Studio or `.NET SDK` required:

```powershell
git clone https://github.com/LoveshGupta/RigPulse.git
cd RigPulse

# 1. Download & SHA-256 verify LibreHardwareMonitor v0.9.6 + WebView2 SDK
.\scripts\fetch-deps.ps1

# 2. Build RigPulse.exe, Uninstall.exe, dist\RigPulseSetup.exe, and .sha256
.\build.ps1
```

### Repository Structure
```text
.github/workflows/       GitHub Actions CI & automated release workflow
assets/                  Dashboard HTML UI & generated multi-size app.ico
docs/screenshots/        UI & installer screenshots
scripts/fetch-deps.ps1   Downloads & SHA-256 verifies LHM v0.9.6 + WebView2 SDK
src/Common/              Shared AssemblyInfo & IP/port/XML config helper
src/DashboardApp/        RigPulse.exe (WebView2 host, local static/prefs server, tray)
src/Installer/           RigPulseSetup.exe (modern WinForms setup) & Uninstall.exe
tools/GenIcon.cs         Procedural multi-resolution .ico generator
build.ps1                End-to-end build & self-extracting packager
```

---

## 📄 License & Attributions

- **RigPulse** original code is licensed under the [**MIT License**](LICENSE).
- Bundles **LibreHardwareMonitor v0.9.6** (**MPL-2.0**) and **Microsoft Edge WebView2 SDK**. See [**THIRD-PARTY-NOTICES.md**](THIRD-PARTY-NOTICES.md) for full details.
