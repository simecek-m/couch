; Couch installer (Inno Setup 6). Built by build\publish.ps1:
;   iscc /DAppVersion=0.1.0 installer\couch.iss
; Expects the published artifacts\publish\Couch.exe (self-contained, single file).

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

#define AppName "Couch"
#define AppExe "Couch.exe"
#define FirewallRule "Couch Remote Control"
; Evergreen WebView2 Runtime (usually present on Windows 11; here just in case)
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
; HKCU on purpose: uninstall removes the autostart of the user who installed Couch (setup runs as that user, only elevated).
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
ShowLanguageDialog=auto
CloseApplications=force
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"

[CustomMessages]
english.LaunchCouch=Launch Couch
czech.LaunchCouch=Spustit Couch
english.DownloadingWebView2=Downloading Microsoft Edge WebView2 Runtime…
czech.DownloadingWebView2=Stahuji Microsoft Edge WebView2 Runtime…
english.WebView2InstallFailed=WebView2 Runtime could not be installed. Download it from the Microsoft website and run the Couch setup again.
czech.WebView2InstallFailed=WebView2 Runtime se nepodařilo nainstalovat. Stáhni ho ze stránek Microsoftu a spusť instalaci Couche znovu.
english.WebView2DownloadFailed=WebView2 Runtime could not be downloaded (%1). Connect the PC to the internet or install it manually.
czech.WebView2DownloadFailed=WebView2 Runtime se nepodařilo stáhnout (%1). Připoj PC k internetu nebo ho nainstaluj ručně.

[Files]
Source: "..\artifacts\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
; Couch runs as the original user, so it writes run-at-login into that user's HKCU.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchCouch}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "StopCouch"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#FirewallRule}"""; Flags: runhidden; RunOnceId: "RemoveFirewallRule"

[Registry]
; Uninstall removes run-at-login (the app itself writes the value according to its settings).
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
  WizardForm.StatusLabel.Caption := CustomMessage('DownloadingWebView2');
  try
    DownloadTemporaryFile('{#WebView2Bootstrapper}', 'MicrosoftEdgeWebview2Setup.exe', '', nil);
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Result := CustomMessage('WebView2InstallFailed');
  except
    Result := FmtMessage(CustomMessage('WebView2DownloadFailed'), [GetExceptionMessage]);
  end;
end;
