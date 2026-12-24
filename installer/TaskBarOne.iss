; TaskBarOne setup, built by build-installer.ps1 with Inno Setup 6.
; A per-user install (no admin prompt) of a self-contained build, so it needs no .NET on the PC.

#ifndef AppVersion
  #define AppVersion "0.0.0"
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
; Inno Setup hides the welcome page unless told otherwise, and ours says how to quit.
DisableWelcomePage=no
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
; By then the old version is stopped and partly replaced; stopping half-way would leave neither.
AllowCancelDuringInstall=no

[Messages]
WelcomeLabel2=This will install TaskBarOne, a simpler taskbar for Windows 11.%n%nIt replaces the Windows taskbar while it runs. Quit it any time (right-click the bar, or Ctrl+Alt+Shift+Q) and the Windows taskbar comes straight back.

[Tasks]
; First install only. After that the app's own "Start with Windows" switch decides, and an update leaves it (and the
; desktop shortcut) as it finds it. Setup used to put back whatever was ticked the last time it ran.
Name: startup; Description: "Start TaskBarOne when I sign in"; Check: IsFirstInstall
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked; Check: IsFirstInstall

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

var
  FirstInstall, Stopped, Installed: Boolean;

function InitializeSetup: Boolean;
begin
  // Noted before anything is copied, since the answer changes then.
  FirstInstall := not FileExists(ExpandConstant('{localappdata}\Programs\TaskBarOne\TaskBarOne.exe'));
  Result := True;
end;

function IsFirstInstall: Boolean;
begin
  Result := FirstInstall;
end;

// Ends the main TaskBarOne process only. Its watchdog (the same exe, started with --watchdog) then
// restores the stock taskbar and exits by itself; killing both would leave the PC with no taskbar.
// Returns whether every copy has closed, so its files can be replaced. Other people signed in to this PC
// have their own copy, which is left alone.
function StopTaskBarOne: Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' +
    '$session = (Get-Process -Id $PID).SessionId; ' +
    'Get-CimInstance Win32_Process | ' +
    'Where-Object { $_.Name -eq ''TaskBarOne.exe'' -and $_.SessionId -eq $session -and $_.CommandLine -notmatch ''--watchdog'' } | ' +
    'ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; ' +
    'for ($i = 0; $i -lt 80; $i++) { ' +
    'if (-not (Get-Process TaskBarOne -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })) { exit 0 }; ' +
    'Start-Sleep -Milliseconds 250 }; exit 1"',
    '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Stopped := True;
  if StopTaskBarOne then
    Result := ''
  else
    Result := 'TaskBarOne is still closing, so nothing was changed. Wait a moment and run this setup again.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then Installed := True;
end;

// Closed for an install that then didn't happen: start the version that's still there.
procedure DeinitializeSetup;
var
  Code: Integer;
  App: String;
begin
  App := ExpandConstant('{localappdata}\Programs\TaskBarOne\TaskBarOne.exe');
  if Stopped and not Installed and FileExists(App) then
    Exec(App, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function InitializeUninstall: Boolean;
begin
  Result := StopTaskBarOne;
  if not Result then
    MsgBox('TaskBarOne is still closing, so nothing was removed. Wait a moment and try again.', mbError, MB_OK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'TaskBarOne');
  Data := ExpandConstant('{localappdata}\TaskBarOne');
  DelTree(Data + '\updates', True, True, True); // downloaded setups, no use without the app
  if DirExists(Data) and not UninstallSilent then
    if MsgBox('Also remove your TaskBarOne settings and pins?' + #13#10 +
              'Keep them if you might install TaskBarOne again.',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(Data, True, True, True);
end;
