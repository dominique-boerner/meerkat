; Setup of Meerkat, built by build/Publish-Release.ps1 with Inno Setup 6.3 or later:
;   ISCC /DAppVersion=1.2.0 /DNumericVersion=1.2.0 /DSourceDir=<publish folder> /DOutputDir=<folder> Meerkat.iss
;
; It installs for the current user only, so it never asks for administrator rights, and the folder of
; the program stays writable for the updater of Meerkat, which replaces Meerkat.exe in place.

#ifndef AppVersion
  #error AppVersion is not defined
#endif
#ifndef NumericVersion
  #error NumericVersion is not defined
#endif
#ifndef SourceDir
  #error SourceDir is not defined
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif

#define AppName "Meerkat"
#define AppExe "Meerkat.exe"
#define AppUrl "https://github.com/dominique-boerner/meerkat"

[Setup]
; Never change the AppId: it is how an update finds the installed version, and Meerkat looks its own
; entry up by it (SetupRegistration.cs).
AppId={{6F2B8C1E-4D7A-4E3B-9A5C-2E8D1F0B7A46}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Meerkat contributors
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#NumericVersion}
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Meerkat-{#AppVersion}-win-x64-setup
SetupIconFile=..\..\src\Meerkat.App\Assets\meerkat-app.ico
; Without the version: Meerkat updates itself, and a name with a version in it would go stale.
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; An update closes the running Meerkat, also when it runs without a window, as winget runs it.
CloseApplications=force
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent
; A silent update, as from winget, has no last page to start Meerkat from; it starts it again if it ran.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: ShouldStartAgain

[InstallDelete]
; What the updater of Meerkat leaves behind until the next start.
Type: files; Name: "{app}\{#AppExe}.old"
; A build from the source that was once copied here. Versions up to 2.10.0 took its presence to mean
; that they cannot update themselves, and what is started should be what was installed.
Type: files; Name: "{app}\Meerkat.dll"

[UninstallDelete]
Type: files; Name: "{app}\{#AppExe}.old"
Type: filesandordirs; Name: "{localappdata}\Meerkat\updates"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'Meerkat';

var
  WasRunning: Boolean;

function InitializeSetup(): Boolean;
begin
  // Asked before the running Meerkat is closed. The name is the one in App.xaml.cs.
  WasRunning := CheckForMutexes('Meerkat.SingleInstance');
  Result := True;
end;

function ShouldStartAgain(): Boolean;
begin
  Result := WasRunning and WizardSilent();
end;

// Ends the Meerkat that runs from the folder being removed, and no other copy of it.
procedure CloseInstalledProgram();
var
  Locator, Services, Processes: Variant;
  Path: String;
  Index: Integer;
begin
  Path := ExpandConstant('{app}\{#AppExe}');
  StringChangeEx(Path, '\', '\\', True);
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Services := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Services.ExecQuery('SELECT * FROM Win32_Process WHERE ExecutablePath = "' + Path + '"');
    for Index := 0 to Processes.Count - 1 do
      Processes.ItemIndex(Index).Terminate();
    if Processes.Count > 0 then
      Sleep(1000);
  except
    // Without it the files in use stay behind, which the uninstaller reports.
  end;
end;

// "Start with Windows" is a setting of Meerkat, which the setup did not write. It is removed only if
// it starts the copy being uninstalled; it may belong to another one.
procedure RemoveAutostart();
var
  Command: String;
begin
  if RegQueryStringValue(HKEY_CURRENT_USER, RunKey, RunValue, Command)
    and (CompareText(Command, '"' + ExpandConstant('{app}\{#AppExe}') + '"') = 0) then
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, RunValue);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    CloseInstalledProgram();
    RemoveAutostart();
  end;
end;
