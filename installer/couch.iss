; Instalátor Couche (Inno Setup 6). Sestavuje ho build\publish.ps1:
;   iscc /DAppVersion=0.1.0 installer\couch.iss
; Očekává publikovaný artifacts\publish\Couch.exe (self-contained, jeden soubor).

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

#define AppName "Couch"
#define AppExe "Couch.exe"
#define FirewallRule "Couch Remote Control"
; Evergreen WebView2 Runtime (na Windows 11 už bývá; tady jen pro jistotu)
#define WebView2Client "{{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
#define WebView2Bootstrapper "https://go.microsoft.com/fwlink/p/?LinkId=2124703"

[Setup]
AppId={{6B0E8C1E-6A1F-4C55-9C1B-2E4B2A7C0C42}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Couch
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
; HKCU záměrně: odinstalace maže autostart uživatele, který Couch instaloval (instalace běží pod ním, jen zvýšeně).
UsedUserAreasWarning=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=CouchSetup-{#AppVersion}
SetupIconFile=..\src\Couch.Host\Assets\couch.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no

[Languages]
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"

[Files]
Source: "..\artifacts\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
; Couch se spouští pod původním uživatelem: zapíše si spuštění po přihlášení do jeho HKCU.
Filename: "{app}\{#AppExe}"; Description: "Spustit Couch"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "StopCouch"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#FirewallRule}"""; Flags: runhidden; RunOnceId: "RemoveFirewallRule"

[Registry]
; Odinstalace uklidí spuštění po přihlášení (hodnotu zapisuje sama aplikace podle nastavení).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: deletevalue uninsdeletevalue

[Code]
function WebView2Installed(): Boolean;
var
  Version: String;
begin
  Result :=
    (RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{#WebView2Client}', 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{#WebView2Client}', 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  if WebView2Installed() then
    Exit;
  WizardForm.StatusLabel.Caption := 'Stahuji Microsoft Edge WebView2 Runtime…';
  try
    DownloadTemporaryFile('{#WebView2Bootstrapper}', 'MicrosoftEdgeWebview2Setup.exe', '', nil);
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Result := 'WebView2 Runtime se nepodařilo nainstalovat. Stáhni ho ze stránek Microsoftu a spusť instalaci Couche znovu.';
  except
    Result := 'WebView2 Runtime se nepodařilo stáhnout (' + GetExceptionMessage + '). Připoj PC k internetu nebo ho nainstaluj ručně.';
  end;
end;
