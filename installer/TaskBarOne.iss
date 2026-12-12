; TaskBarOne setup, built by build-installer.ps1 with Inno Setup 6.
; A per-user install (no admin prompt) of a self-contained build, so it needs no .NET on the PC.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{99F32CF9-207F-4651-B86A-C36AD3CCA8DA}
AppName=TaskBarOne
AppVersion={#AppVersion}
AppVerName=TaskBarOne {#AppVersion}
AppPublisher=TaskBarOne
; The same folder install.ps1 uses, so either one upgrades the other.
DefaultDirName={localappdata}\Programs\TaskBarOne
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\artifacts
OutputBaseFilename=TaskBarOne-Setup-{#AppVersion}
SetupIconFile=..\src\TaskBarOne\TaskBarOne.ico
UninstallDisplayIcon={app}\TaskBarOne.exe
UninstallDisplayName=TaskBarOne
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
; TaskBarOne is closed by the code below, which leaves its watchdog to bring the stock taskbar back.
CloseApplications=no
RestartApplications=no

[Messages]
WelcomeLabel2=This will install TaskBarOne, a simpler taskbar for Windows 11.%n%nIt replaces the Windows taskbar while it runs. Quit it any time (right-click the bar, or Ctrl+Alt+Shift+Q) and the Windows taskbar comes straight back.

[Tasks]
Name: startup; Description: "Start TaskBarOne when I sign in"
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[InstallDelete]
; Clear out the previous version's files first (an older build may have had a different set).
Type: filesandordirs; Name: "{app}\*"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\TaskBarOne"; Filename: "{app}\TaskBarOne.exe"
Name: "{userdesktop}\TaskBarOne"; Filename: "{app}\TaskBarOne.exe"; Tasks: desktopicon

[Registry]
; The same value the app's own "Start with Windows" toggle uses.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "TaskBarOne"; ValueData: """{app}\TaskBarOne.exe"""; Tasks: startup

[Run]
Filename: "{app}\TaskBarOne.exe"; Description: "Start TaskBarOne now"; Flags: nowait postinstall

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

// Ends the main TaskBarOne process only. Its watchdog (the same exe, started with --watchdog) then
// restores the stock taskbar and exits by itself; killing both would leave the PC with no taskbar.
procedure StopTaskBarOne;
var
  Code, I: Integer;
begin
  Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' +
    'Get-CimInstance Win32_Process | ' +
    'Where-Object { $_.Name -eq ''TaskBarOne.exe'' -and $_.CommandLine -notmatch ''--watchdog'' } | ' +
    'ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; ' +
    'for ($i = 0; $i -lt 40 -and (Get-Process TaskBarOne -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }"',
    '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopTaskBarOne;
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Unticking "Start when I sign in" on an upgrade turns it off.
  if (CurStep = ssPostInstall) and not WizardIsTaskSelected('startup') then
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'TaskBarOne');
end;

function InitializeUninstall: Boolean;
begin
  StopTaskBarOne;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'TaskBarOne');
  Data := ExpandConstant('{localappdata}\TaskBarOne');
  if DirExists(Data) and not UninstallSilent then
    if MsgBox('Also remove your TaskBarOne settings and pins?' + #13#10 +
              'Keep them if you might install TaskBarOne again.',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(Data, True, True, True);
end;
