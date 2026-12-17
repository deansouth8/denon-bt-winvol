<p align="center"><img src="docs/logo.png" width="120" alt="Denon BT WinVol Logo"></p>

<h1 align="center">Denon BT WinVol</h1>

<p align="center">
  A native Windows 11 Bluetooth volume &amp; studio controller for Denon 500-series AV Receivers.<br>
  Brings photorealistic rotary volume control, live VFD telemetry, one-click 5.1 LPCM audio switching, and display-wake ARC recovery right to your Windows taskbar.
</p>

<p align="center">
  <a href="https://github.com/deansouth8/denon-bt-winvol/releases/latest">Download Latest Release</a> ·
  <a href="#install">Install</a> ·
  <a href="#build-from-source">Build from Source</a> ·
  <a href="CONTRIBUTING.md">Contribute</a>
</p>

> **Protocol Credit & Open Source:** Denon does not publish the Bluetooth RFCOMM control protocol used by the *Denon 500 Series Remote* mobile app. The underlying Bluetooth Serial Port Profile (RFCOMM Channel 2 `AT` framing) protocol was originally reverse-engineered in [**ckoch/denon-bluetooth**](https://git.lazypugs.com/ckoch/denon-bluetooth). **Denon BT WinVol** is a ground-up native Windows C# (.NET 8) hardware utility released under the [MIT License](LICENSE)—feel free to use, fork, modify, and share.

---

## Features

- **Native Windows 11 System Tray & Master Volume Knob Flyout.** Left-click the Obsidian D-Dial tray icon for a borderless, rounded Windows 11 flyout with a machined 37-LED halo rotary volume knob (supports mouse wheel, click-and-drag, and snap-to-mute at `0.0`).
- **Photorealistic Studio Console (VFD).** Right-click → *Open Full Denon App* for a smoked-glass Vacuum Fluorescent Display mirroring live AVR telemetry (active input, volume in absolute & relative dB, sound mode, mute state, and AM/FM tuner frequency/preset), full 10-input matrix, surround mode selectors, power on/standby, and tuner controls.
- **100% Native Windows Core Audio Switching (Zero PowerShell Scripts).** Uses Windows Core Audio COM (`IMMDeviceEnumerator` + `IPolicyConfig`) directly in C# to switch default playback devices, lock **5.1 Surround (`0x60F`) 24-bit 48 kHz Studio Quality LPCM** (preserving HDMI `FormFactor = 9` so Windows *Configure Speakers* always works), and trigger a 40 ms **Quick-Flip Audio Resync Pulse** so active browser/video streams automatically re-latch without needing to pause or restart playback.
- **Self-Validating 5.1 Audio & EDID Tamper Guard.** Automatically validates your Denon audio endpoint on startup, display wake, GPU port changes, profile switches, and on a quiet 5-minute background timer. Silently heals soft Windows format drift (2.0 / 16-bit / Spatial Sound hijack) with zero UAC prompts. When installed via `DenonBTWinVol-win-Setup.exe`, an optional silent SYSTEM task (`DenonBTWinVol-EdidGuard`) performs a `<5 ms` byte-level EDID integrity check every 5 minutes—doing nothing when healthy, and automatically repairing all Denon (`DON005B`) GPU ports with zero clicks if a port swap or NVIDIA driver reinstall ever strips or tampers with the 5.1 LPCM EDID override.
- **Gentle Display-Wake ARC Recovery.** Monitors Windows display power state (`GUID_CONSOLE_DISPLAY_STATE`). If your TV sends an HDMI-CEC/ARC signal after monitor wake that hijacks the Denon onto `TV AUDIO`, Denon BT WinVol gently restores your pre-sleep input (e.g., `GAME`)—and cancels immediately if you switch inputs manually.
- **Automatic Paired Bluetooth Discovery & Machine-Wide Hardware Config.** Scans Windows paired Bluetooth devices natively (`BluetoothAPIs.dll`) so there are no hardcoded MAC addresses. Configuration is stored machine-wide in `%PROGRAMDATA%\Denon BT WinVol\config.json` so all Windows user accounts on the PC share the same connected receiver.
- **Built-In Auto-Updater (GitHub Releases).** Quietly checks GitHub Releases for new versions on startup and every 12 hours (or on-demand via *Right-Click Tray → Check for Updates...*). Downloads the latest installer, verifies its SHA-256 checksum against `SHA256SUMS.txt`, and performs a clean in-place upgrade in `C:\Program Files\Denon BT WinVol` while preserving all settings.
- **Diagnostic Packet Shell.** Real-time hex packet inspector and CLI injector for reverse-engineering or testing receiver commands.

---

## Supported Receivers

Designed and verified on the **Denon AVR-S540BT** over Bluetooth Classic RFCOMM (Channel 2). Should also work with other Denon 500-series receivers supported by the *Denon 500 Series Remote* app (such as **AVR-S530BT**, **AVR-S550BT**, **AVR-X540BT**, **AVR-X550BT**).

---

## Install

### Prerequisites
1. **Windows 10 or Windows 11 (64-bit)** with Bluetooth.
2. **Pair your Denon receiver in Windows first:**
   - Hold the **Bluetooth** button on your Denon remote or front panel for ~3 seconds until *"Pairing..."* appears.
   - Open **Windows Settings → Bluetooth & devices → Add device → Bluetooth** and pair your **Denon AVR**.
   *(You do not need to stream audio over Bluetooth—Windows only uses Bluetooth RFCOMM for control while HDMI carries uncompressed 5.1/stereo audio.)*

### Option 1: Windows Installer (Recommended — Machine-Wide)
1. Download **`DenonBTWinVol-win-Setup.exe`** from the [Latest Release](https://github.com/deansouth8/denon-bt-winvol/releases/latest).
2. Run the installer:
   - Installs cleanly into **`C:\Program Files\Denon BT WinVol`** (with a **Browse...** option for any custom location).
   - Creates shared hardware config permissions in `%PROGRAMDATA%\Denon BT WinVol` so all Windows users on the PC share the receiver setup.
   - Optional checkboxes for **Start automatically for all Windows users at logon** and **Desktop shortcut**.
   - Registers a standard Windows **Installed Apps / Add or Remove Programs** uninstaller.
3. On first launch, Denon BT WinVol auto-detects your paired Denon receiver and sits quietly in the lower-right system tray.

### Option 2: Portable Single-File Executable
1. Download **`DenonBTWinVol-win-Portable.zip`** from the [Latest Release](https://github.com/deansouth8/denon-bt-winvol/releases/latest).
2. Extract **`DenonBTWinVol.exe`** anywhere and double-click to run (zero installation required; self-contained .NET 8 runtime included).

---

## Usage

- **Left-click tray icon:** Toggle the floating **Master Volume Knob** flyout (scroll wheel or drag; turn to `0.0` to mute; click anywhere outside or press `Esc` to dismiss).
- **Right-click tray icon:**
  - **Master Volume Knob** / **Open Full Denon App**
  - **Audio Profiles** (e.g., *Audio: Denon 5.1 (GAME)*, *LG TV*, headsets — customizable in Settings)
  - **Restore Input on Wake (ARC)** toggle
  - **Settings...** (Bluetooth receiver picker, RFCOMM channel, wake recovery, Quick-Flip resync, startup, and audio profiles)
  - **Diagnostic Packet Shell**

---

## Build from Source

Requires the **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** on Windows (and optionally **[Inno Setup 6](https://jrsoftware.org/isinfo.php)** to build `DenonBTWinVol-win-Setup.exe`):

```powershell
git clone https://github.com/deansouth8/denon-bt-winvol.git
cd denon-bt-winvol

# Quick build
dotnet build DenonBTWinVol.sln -c Release

# Full release build (produces dist\release\DenonBTWinVol-win-Setup.exe & DenonBTWinVol-win-Portable.zip)
.\scripts\build-release.ps1
```

If you only want the portable `.exe` without installing Inno Setup:

```powershell
.\scripts\build-release.ps1 -SkipInstaller
```

---

## Branding & Alternate Icons

The active logo/icon (**Option B — Obsidian D-Dial**) and alternate icon concepts (**Option A — Studio Knob** and **Option C — VFD Pulse**) are preserved with all standard PNG and multi-resolution `.ico` sizes inside [`docs/branding/`](docs/branding/).

---

## License

Released under the [MIT License](LICENSE).
