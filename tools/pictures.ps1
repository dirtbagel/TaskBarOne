# Runs the test copy with several settings and photographs each. For GitHub's Windows machine only.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -ReferencedAssemblies System.Drawing.Primitives @'
using System; using System.Runtime.InteropServices;
public static class Native {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(System.Drawing.Point p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
  public static string Under(int x, int y) { var s = new System.Text.StringBuilder(200); GetClassName(WindowFromPoint(new System.Drawing.Point(x, y)), s, 200); return s.ToString(); }
  public static int Notify() { int s; SHQueryUserNotificationState(out s); return s; }
}
'@
[Native]::SetProcessDPIAware() | Out-Null
$ErrorActionPreference = 'Continue'
$out = New-Item pictures -ItemType Directory -Force
$exe = Get-ChildItem src/TaskBarOne/bin/Release -Recurse -Filter TaskBarOne.exe | Select-Object -First 1 -ExpandProperty FullName
$data = Join-Path $env:LOCALAPPDATA 'TaskBarOne Test'
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
"Windows $([Environment]::OSVersion.Version), screen $screen" | Tee-Object "$out/log.txt"
Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize EnableTransparency 1


# A wallpaper like people have: soft colours, with a few edges so see-through surfaces show.
function Wallpaper($from, $to) {
    $bmp = [Drawing.Bitmap]::new($screen.Width, $screen.Height)
    $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'
    $area = [Drawing.Rectangle]::new(0, 0, $screen.Width, $screen.Height)
    $g.FillRectangle([Drawing.Drawing2D.LinearGradientBrush]::new($area, $from, $to, 35), $area)
    foreach ($c in @(200, 560, 320), @(700, 640, 260), @(900, 200, 180)) {
        $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(40, 255, 255, 255)), $c[0] - $c[2], $c[1] - $c[2], 2 * $c[2], 2 * $c[2]) }
    $paper = Join-Path $env:TEMP "paper$(Get-Random).bmp"
    $bmp.Save($paper, [Drawing.Imaging.ImageFormat]::Bmp)
    [Native]::SystemParametersInfo(20, 0, $paper, 3) | Out-Null
}
Wallpaper ([Drawing.Color]::FromArgb(43, 74, 127)) ([Drawing.Color]::FromArgb(138, 90, 134))
(New-Object -ComObject Shell.Application).MinimizeAll()

function Shot($name, $strip = 0) {
    $area = if ($strip) { [Drawing.Rectangle]::new(0, $screen.Height - $strip, $screen.Width, $strip) } else { $screen }
    $b = [Drawing.Bitmap]::new($area.Width, $area.Height)
    [Drawing.Graphics]::FromImage($b).CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $b.Save((Join-Path $out.FullName "$name.png"))
}
function Point($x, $y) { foreach ($s in 6..0) { [Native]::mouse_event(0x8001, [int](($x - $s) * 65535 / $screen.Width), [int]($y * 65535 / $screen.Height), 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 } }
function Click($kind = 'left') { $f = if ($kind -eq 'left') { 2, 4 } else { 8, 16 }; foreach ($x in $f) { [Native]::mouse_event($x, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 } }
function Away { Point 400 250; Start-Sleep -Milliseconds 700 }
# Everything on screen is found by the name a screen reader would say, which tests those too.
function Find($name) {
    $byName = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $byApp = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $script:app.Id)
    foreach ($w in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $byApp)) {
        $e = $w.FindFirst('Descendants', $byName); if ($e -and -not $e.Current.IsOffscreen) { return $e.Current.BoundingRectangle } }
    "note: couldn't find '$name'" | Out-Host
}
function On($name) { $r = Find $name; if ($r) { Point ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)) } }

New-Item $data -ItemType Directory -Force | Out-Null
$apps = [ordered]@{ 'Edge' = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"; 'Chrome' = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
    'Firefox' = "$env:ProgramFiles\Mozilla Firefox\firefox.exe"; 'Notepad' = 'C:\Windows\System32\notepad.exe'; 'Command Prompt' = 'C:\Windows\System32\cmd.exe'; 'Registry Editor' = 'C:\Windows\regedit.exe' }
function Pins($list) { @{ Version = 1; KnownWindowsPins = @(); Pins = @($list | ForEach-Object { @{ Id = "exe:$($_[0])"; Kind = 'Program'; Name = $_[0]; Path = $_[1]; Target = $_[1] } }) } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $data 'pins.json') }
$usual = @($apps.GetEnumerator() | Where-Object { Test-Path $_.Value } | ForEach-Object { , @($_.Key, $_.Value) })
Pins $usual

function Start-Bar($settings) {
    [Native]::SetCursorPos(400, 250) | Out-Null
    if ($settings) { $settings.WelcomedFor ??= '1.0.0'; $settings | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $data 'settings.json') }
    else { Remove-Item (Join-Path $data 'settings.json') -ErrorAction SilentlyContinue }
    $script:app = Start-Process $exe '--test' -PassThru
    Start-Sleep 6
}
function Stop-Bar($name) {
    "$name running: $(-not $app.HasExited), working set $([int]((Get-Process -Id $app.Id).WorkingSet64 / 1MB)) MB"
    Stop-Process -Id $app.Id -Force; Start-Sleep 3
}

# 1. The first start.
Start-Bar $null
Shot 'welcome'
On 'Daylight'; Click; Start-Sleep 3; Shot 'welcome-light'
On 'Done'; Click
Stop-Bar 'first start'

# 2. The bar in use: apps open, one in front, and everything that pops up.
Start-Process notepad; Start-Process notepad
Start-Process "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" '--no-first-run --no-default-browser-check --window-size=700,420 --window-position=150,120 about:blank'
Start-Sleep 5
$widgets = @(@{ Id = 'system'; Enabled = $true; Side = 'Apps' })
Start-Bar @{ Widgets = $widgets }
Shot 'bar'
On 'Edge'; Start-Sleep 2; Shot 'bar-hover' 160
On 'Notepad'; Start-Sleep 2; Shot 'previews'
On 'Chrome'; Click right; Start-Sleep 2; Shot 'app-menu'
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Away
Point 60 ($screen.Height - 20); Click right; Start-Sleep 2; Shot 'bar-menu'
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Away
Start-Sleep 20
On 'RAM'; Start-Sleep 2; Shot 'widget'
Away
$tray = [Windows.Forms.NotifyIcon]::new()
$tray.Icon = [Drawing.SystemIcons]::Shield; $tray.Text = 'Old app'; $tray.Visible = $true
$tray.ShowBalloonTip(5000, 'Backup finished', 'All 214 files were copied to the external drive.', 'Info')
1..30 | ForEach-Object { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
Shot 'notification'
$tray.Dispose()
Start-Process $exe '--test'; Start-Sleep 4
foreach ($page in 'Look', 'Taskbar', 'Auto-hide', 'Widgets', 'Displays', 'General') { On $page; Click; Start-Sleep 1; Shot "settings-$($page.ToLower())" }
Stop-Bar 'bar in use'

# 3. Every look, as a bar and as a dock.
$looks = [ordered]@{
    graphite = @{ BarStyle = 'Solid'; TintColor = '#1C1C1E'; SolidOpacity = 0.96 }; smoke = @{ BarStyle = 'Frosted'; TintColor = '#202226'; FrostedOpacity = 0.64 }
    midnight = @{ BarStyle = 'Frosted'; TintColor = '#14213D'; FrostedOpacity = 0.7 }; daylight = @{ Theme = 'Light'; BarStyle = 'Solid'; LightTintColor = '#F3F3F5'; SolidOpacity = 0.97 }
    mist = @{ Theme = 'Light'; BarStyle = 'Frosted'; LightTintColor = '#F6F7F9'; FrostedOpacity = 0.66 }; sand = @{ Theme = 'Light'; BarStyle = 'Solid'; LightTintColor = '#F1EAE0'; SolidOpacity = 0.97 } }
foreach ($look in $looks.Keys) {
    if ($looks[$look].Theme) { Wallpaper ([Drawing.Color]::FromArgb(169, 200, 234)) ([Drawing.Color]::FromArgb(240, 201, 180)) }
    foreach ($layout in 'Bar', 'Dock') {
        $s = $looks[$look].Clone(); $s.Layout = $layout; $s.Widgets = $widgets
        Start-Bar $s
        Shot "$($layout.ToLower())-$look" 110
        if ($look -eq 'daylight' -and $layout -eq 'Dock') {
            On 'Chrome'; Click right; Start-Sleep 2; Shot 'light-menu'
            [Windows.Forms.SendKeys]::SendWait('{ESC}'); Away
            Start-Process $exe '--test'; Start-Sleep 4; On 'Look'; Click; Start-Sleep 1; Shot 'light-settings'
        }
        Stop-Bar "$layout $look"
    }
}

# 4. More apps than fit, large icons and dots; then growing icons at the top.
Wallpaper ([Drawing.Color]::FromArgb(43, 74, 127)) ([Drawing.Color]::FromArgb(138, 90, 134))
$more = 'mspaint', 'charmap', 'control', 'dfrgui', 'magnify', 'mmc', 'msinfo32', 'narrator', 'osk', 'perfmon', 'taskmgr', 'cleanmgr', 'msconfig', 'mstsc', 'calc', 'odbcad32', 'iexpress', 'winver', 'eventvwr', 'colorcpl', 'dxdiag'
Pins ($usual + @($more | Where-Object { Test-Path "C:\Windows\System32\$_.exe" } | ForEach-Object { , @($_, "C:\Windows\System32\$_.exe") }))
Start-Bar @{ IconSize = 'Large'; Indicator = 'Dot'; Widgets = $widgets }
Shot 'overflow' 110
On 'More apps'; Click; Start-Sleep 2; Shot 'overflow-open'
Stop-Bar 'overflow'
Pins $usual
Start-Bar @{ Layout = 'Dock'; Position = 'Top'; Magnify = $true; BarSize = 1.2 }
On 'Edge'; Start-Sleep 1; Shot 'magnify-top'
Stop-Bar 'magnify'

# 5. After a crash the bar should come back by itself.
Start-Bar @{ Layout = 'Bar' }
Add-Type 'using System; using System.Runtime.InteropServices; public static class Crash { [DllImport("kernel32.dll")] public static extern bool TerminateProcess(IntPtr p, uint code); }'
[Crash]::TerminateProcess($app.Handle, 3221225477) | Out-Null; Start-Sleep 8
$back = @(Get-CimInstance Win32_Process -Filter "Name='TaskBarOne.exe'" | Where-Object { $_.CommandLine -notmatch 'watchdog' })
"note: after a crash, bars running: $($back.Count) $($back.CommandLine -replace '.*TaskBarOne.exe')"

"--- log"; Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue

# The pictures again, as text in the log, for a reader who can open the log but not the attached files.
foreach ($file in Get-ChildItem $out -Filter *.png) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.BaseName) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
