# Contributing to Denon BT WinVol

Contributions, bug reports, receiver compatibility confirmations, and new Bluetooth protocol discoveries are warmly welcome!

## Development Setup

1. Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows 10/11.
2. (Optional) Install [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`) if you want to test building the Windows installer.
3. Clone and build:
   ```powershell
   git clone https://github.com/deansouth8/denon-bt-winvol.git
   cd denon-bt-winvol
   dotnet build DenonBTWinVol.sln -c Release
   ```

## Project Layout

- `src/DenonBTWinVol/` — Native C# (.NET 8 WinForms) application:
  - `MainForm.cs` — System tray, flyout, studio console, Bluetooth RFCOMM client, and display-wake ARC recovery.
  - `NativeAudioSwitcher.cs` — Native Windows Core Audio endpoint switching, 5.1 LPCM formatting, and Quick-Flip resync.
  - `BluetoothDiscovery.cs` — Native Win32 paired Bluetooth device enumeration.
  - `AppConfig.cs` — Machine-wide (`%PROGRAMDATA%`) / portable (`%LOCALAPPDATA%`) JSON configuration.
  - `SettingsForm.cs` — Dark-mode Windows 11 settings dialog.
  - `VfdDisplayPanel.cs` & `RotaryVolumeKnob.cs` — Custom GDI+ hardware-inspired controls.
- `installer/DenonBTWinVol.iss` — Inno Setup 6 installer script (`C:\Program Files\Denon BT WinVol`).
- `scripts/build-release.ps1` — Builds both `DenonBTWinVol-win-Setup.exe` and `DenonBTWinVol-win-Portable.zip`.
- `docs/branding/` — Multi-resolution `.ico` and PNG branding assets (plus alternate designs).

## Testing New Protocol Commands

Open **Right-Click Tray → Diagnostic Packet Shell** to inspect live `SENT` / `RECV` hex frames and send raw `AT` packets (for example: `00 06` or `vol 45.0` or `input 56`).
