#define MyAppName "Denon BT WinVol"
#define MyAppVersion "1.2.0"
#define MyAppPublisher "deansouth8"
#define MyAppURL "https://github.com/deansouth8/denon-bt-winvol"
#define MyAppExeName "DenonBTWinVol.exe"

[Setup]
AppId={{8F9E3C24-71B6-4A42-9C18-6D4E52B70E1A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist\release
OutputBaseFilename=DenonBTWinVol-win-Setup
SetupIconFile=..\src\DenonBTWinVol\Assets\denon-bt-winvol.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern dynamic
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
CloseApplications=force
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Start {#MyAppName} automatically for all Windows users at logon"; GroupDescription: "Windows Integration:"
Name: "edidunlock"; Description: "Unlock 5.1 / 7.1 24-bit LPCM on all Denon HDMI GPU ports (recommended for AVR-S540BT)"; GroupDescription: "Denon 5.1 Audio:"
Name: "edidguard"; Description: "Install silent background 5.1 EDID tamper guard (auto-repairs after GPU port swaps or NVIDIA updates)"; GroupDescription: "Denon 5.1 Audio:"
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Shortcuts:"

[Dirs]
; Machine-wide hardware config shared across all Windows accounts on this PC
Name: "{commonappdata}\{#MyAppName}"; Permissions: users-modify

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commonprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{commondesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Machine-wide Run key so any user logging into this PC gets Denon BT WinVol in the taskbar tray
Root: HKLM; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DenonBTWinVol"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--repair-edid --silent"; StatusMsg: "Configuring 5.1 / 7.1 24-bit LPCM EDID override on Denon HDMI ports..."; Flags: runhidden waituntilterminated; Tasks: edidunlock
Filename: "schtasks.exe"; Parameters: "/Create /TN ""DenonBTWinVol-EdidGuard"" /RU SYSTEM /RL HIGHEST /SC MINUTE /MO 5 /TR ""\""{app}\{#MyAppExeName}\"" --check-and-repair-edid --silent"" /F"; StatusMsg: "Registering silent background 5.1 EDID tamper guard..."; Flags: runhidden waituntilterminated; Tasks: edidguard
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName} now (starts quietly in the system tray)"; Flags: nowait postinstall skipifsilent

[Code]
procedure StopRunningInstances();
var
  ResultCode: Integer;
begin
  Exec('taskkill.exe', '/F /IM DenonBTWinVol.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec('taskkill.exe', '/F /IM DenonRemote.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningInstances();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopRunningInstances();
    Exec('schtasks.exe', '/Delete /TN "DenonBTWinVol-EdidGuard" /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;
