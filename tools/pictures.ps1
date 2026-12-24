param($part)
# Runs the test copy with several settings and photographs each. For GitHub's Windows machine only.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -ReferencedAssemblies System.Drawing.Primitives @'
using System; using System.Runtime.InteropServices;
public static class Native {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int a, int b, IntPtr c, int d);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; public override string ToString() { return L + "," + T + " " + (Rt - L) + "x" + (B - T); } }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  public static string Rect(IntPtr h) { R r; GetWindowRect(h, out r); return r.ToString(); }
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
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

# Frames in quick succession, side by side on one sheet: the only way to see movement in a still.
function Burst($name, $x, $y, $w, $h, $frames, $every, $columns, [scriptblock]$start) {
    $shots = @(1..$frames | ForEach-Object { [Drawing.Bitmap]::new($w, $h) }); $times = @()
    & $start
    $clock = [Diagnostics.Stopwatch]::StartNew()
    foreach ($b in $shots) {
        $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x, $y, 0, 0, $b.Size); $g.Dispose()
        $times += [int]$clock.ElapsedMilliseconds
        while ($clock.ElapsedMilliseconds -lt $times.Count * $every) { }
    }
    $sheet = [Drawing.Bitmap]::new($w * $columns, $h * [Math]::Ceiling($frames / $columns)); $g = [Drawing.Graphics]::FromImage($sheet)
    for ($i = 0; $i -lt $frames; $i++) { $g.DrawImage($shots[$i], $w * ($i % $columns), $h * [Math]::Floor($i / $columns), $w, $h) }
    $sheet.Save((Join-Path $out.FullName "$name.jpg"), [Drawing.Imaging.ImageFormat]::Jpeg)
    "$name frames at ms: $($times -join ' ')" | Out-Host
}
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


[Native]::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3) | Out-Null   # animation effects on
[Native]::SystemParametersInfo(0x1003, 0, [IntPtr]1, 3) | Out-Null
$anim = [int[]](8, 1)
Set-ItemProperty 'HKCU:\Control Panel\Desktop\WindowMetrics' MinAnimate 1
$env:TASKBARONE_DEBUG_MOTION = '1'

$folder = New-Item (Join-Path $env:TEMP 'Downloads') -ItemType Directory -Force
$n = 0
foreach ($f in 'Invoice March.txt', 'holiday photos.zip', 'setup-tool.exe', 'budget 2026.csv', 'notes.md', 'a file with quite a long name that will not fit beside its icon.txt', 'song.mp3', 'photo.jpg', 'page.html', 'script.ps1', 'archive.zip', 'letter.rtf', 'readme.txt', 'data.json', 'old.log') {
    $p = Join-Path $folder $f; Set-Content $p 'x'; (Get-Item $p).LastWriteTime = (Get-Date).AddMinutes(-(++$n)) }

function Pin($name, $path, $group = '') { @{ Id = "exe:$name"; Kind = 'Program'; Name = $name; Path = $path; Target = $path; Folder = $group } }
$s32 = 'C:\Windows\System32'
$list = @(
    (Pin 'Edge' $apps['Edge']), (Pin 'Chrome' $apps['Chrome']), (Pin 'Firefox' $apps['Firefox']),
    @{ Id = 'gap:1'; Kind = 'Divider'; Name = 'Divider' },
    (Pin 'Notepad' "$s32\notepad.exe"), (Pin 'Command Prompt' "$s32\cmd.exe" 'tools'), (Pin 'Registry Editor' 'C:\Windows\regedit.exe' 'tools'), (Pin 'Task Manager' "$s32\taskmgr.exe" 'tools'), (Pin 'System Information' "$s32\msinfo32.exe" 'tools'),
    @{ Id = 'gap:2'; Kind = 'Spacer'; Name = 'Spacer' },
    (Pin 'Character Map' "$s32\charmap.exe"))
function Save-Pins { @{ Version = 1; KnownWindowsPins = @(); Pins = $list; Folders = @(@{ Id = 'tools'; Name = 'Tools' }) } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $data 'pins.json') }
Save-Pins
$box = [Native]::FindWindow([NullString]::Value, 'System Properties'); if ($box -ne [IntPtr]::Zero) { [Native]::PostMessage($box, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
$stacks = @(@{ Path = "$folder"; Sort = 'Newest'; View = 'Fan' })
$tall = $screen.Height

if ($part -eq 'fan') {
# 1. The dock with a group, a divider, a spacer and a stack; the fan.
Start-Bar @{ Layout = 'Dock'; BarStyle = 'Frosted'; Stacks = $stacks }
Shot 'dock'
On 'Downloads'; Start-Sleep 1
$r = Find 'Downloads'; $fx = if ($r) { [Math]::Max(0, [int]$r.X - 260) } else { 500 }
Burst 'fan-opening' $fx 60 420 ($tall - 60) 12 40 6 { Click }
Start-Sleep 1; Shot 'fan'
On 'budget 2026.csv'; Start-Sleep -Milliseconds 500; Shot 'fan-hover'
Burst 'fan-closing' $fx 60 420 ($tall - 60) 6 35 6 { Point 60 300; Click }
Start-Sleep 1
On 'Tools'; Start-Sleep 2; Shot 'group-hover' 160
Click; Start-Sleep 1; Shot 'group-fan'
On 'Registry Editor'; Click; Start-Sleep 3; Shot 'group-launched'
Get-Process regedit -ErrorAction SilentlyContinue | Stop-Process -Force
On 'Tools'; Click right; Start-Sleep 1; Shot 'group-menu'; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Away
On 'Character Map'; Click right; Start-Sleep 1; On 'Group with'; Start-Sleep 1; Shot 'app-menu'; [Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}'); Away
Stop-Bar 'fan'

}
if ($part -eq 'open') {
# 2. Launch bounce, and windows opening in each style.
foreach ($style in 'Rise', 'Drop', 'Glide', 'Spring', 'Windows') {
    Start-Bar @{ Layout = 'Dock'; WindowOpening = $style; WindowFocus = 'Settle' }
    $r = Find 'Character Map'
    if ($r) {
        On 'Character Map'
        if ($style -eq 'Rise') { Burst 'bounce' ([int]$r.X - 40) ($tall - 110) 130 110 14 60 7 { Click } } else { Click }
        Start-Sleep 3; Get-Process charmap -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    }
    # Where the window is, as often as can be asked.
    $p = Start-Process notepad -PassThru; $track = @(); $clock = [Diagnostics.Stopwatch]::StartNew(); $last = ''
    while ($clock.ElapsedMilliseconds -lt 3500) {
        $h = [Native]::FindWindow('Notepad', [NullString]::Value)
        if ($h -ne [IntPtr]::Zero) { $now = [Native]::Rect($h); if ($now -ne $last) { $track += "$($clock.ElapsedMilliseconds):$now"; $last = $now } }
        Start-Sleep -Milliseconds 4
    }
    "TRACK $style $($track -join ' | ')"
    if ($style -eq 'Spring') { Shot 'after-opening' }
    Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    Stop-Bar $style
}
Start-Bar @{ Layout = 'Dock'; WindowOpening = 'Rise' }
Burst 'opening-rise' 0 0 $screen.Width $tall 12 45 4 { Start-Process notepad; while ([Native]::FindWindow('Notepad', [NullString]::Value) -eq [IntPtr]::Zero) { } }
Start-Sleep 2

Stop-Bar 'opening'
}
if ($part -eq 'use') {
Start-Bar @{ Layout = 'Dock' }; Start-Process notepad; Start-Sleep 2
# 3. Switching windows.
Start-Process "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" '--no-first-run --no-default-browser-check --window-size=700,420 --window-position=150,120 about:blank'
Start-Sleep 6
On 'Notepad'; Burst 'focus-settle' 0 0 $screen.Width $tall 9 30 3 { Click }
Start-Sleep 1; Shot 'after-focus'
On 'Chrome'; Click; Start-Sleep 1

# 4. Previews: name, cards, peek, close with the middle button.
Start-Process notepad; Start-Sleep 3
On 'Notepad'; Start-Sleep 1; Shot 'previews'
if ($r = Find 'Notepad') { Point ([int]($r.X + $r.Width / 2 - 110)) ($tall - 150); Start-Sleep -Milliseconds 520; Shot 'peek-fading'; Start-Sleep 1; Shot 'peek'; Point 60 120; Start-Sleep 1; Shot 'peek-gone'; On 'Notepad'; Start-Sleep 1; Point ([int]($r.X + $r.Width / 2 - 110)) ($tall - 150); Start-Sleep 1 }
$before = @(Get-Process notepad).Count
foreach ($x in 0x20, 0x40) { [Native]::mouse_event($x, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 60 }
Start-Sleep 2; "note: middle click on a preview, notepads $before -> $(@(Get-Process notepad -ErrorAction SilentlyContinue).Count)"; Shot 'after-middle'
Away

# A maximised window: opening, switching to it, peeking at one while minimised.
Away; $m = Start-Process mspaint -PassThru -WindowStyle Maximized; Start-Sleep 5; On 'Chrome'; Click; Start-Sleep 1
On 'Paint'; Burst 'focus-maximised' 0 0 $screen.Width $tall 6 30 3 { Click }; Start-Sleep 1; On 'Chrome'; Click; Start-Sleep 1; On 'Chrome'; Click; Start-Sleep 1; Away; On 'Chrome'; Start-Sleep 1
if ($r = Find 'Chrome') { Point ([int]($r.X + $r.Width / 2)) ($tall - 150); Start-Sleep 2; Shot 'peek-minimised' }; Away; Start-Sleep 1
$m | Stop-Process -Force -ErrorAction SilentlyContinue; Get-Process mspaint -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
# 5. Dragging: to another place, then onto an app to make a group.
$a = Find 'Edge'; $b = Find 'Firefox'
if ($a -and $b) {
    On 'Edge'; [Native]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); $y = [int]($a.Y + $a.Height / 2)
    $to = [int]($b.X + $b.Width / 2 + 14); $from = [int]($a.X + $a.Width / 2)
    foreach ($i in 1..20) { [Native]::mouse_event(0x8001, [int](($from + ($to - $from) * $i / 20) * 65535 / $screen.Width), [int]($y * 65535 / $tall), 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 25; if ($i -eq 12) { Shot 'drag' 120 } }
    [Native]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1; Shot 'dragged' 120
    $a = Find 'Chrome'; $b = Find 'Firefox'
    On 'Chrome'; [Native]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); $to = [int]($b.X + $b.Width / 2 - 4); $from = [int]($a.X + $a.Width / 2)
    foreach ($i in 1..16) { [Native]::mouse_event(0x8001, [int](($from + ($to - $from) * $i / 16) * 65535 / $screen.Width), [int]($y * 65535 / $tall), 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 25 }
    Start-Sleep -Milliseconds 700; Shot 'drag-group' 120
    [Native]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 1; Shot 'grouped' 120
    "note: pins now $((Get-Content (Join-Path $data 'pins.json') -Raw | ConvertFrom-Json).Pins | ForEach-Object { "$($_.Name)[$($_.Folder.Substring(0, [Math]::Min(4, $_.Folder.Length)))]" })"
}
Away

# 6. Settings, and the screen changing size under the bar.
Start-Process $exe '--test'; Start-Sleep 4; On 'Look'; Click; Start-Sleep 1
Point 600 400; foreach ($i in 1..15) { [Native]::mouse_event(0x800, 0, 0, -120, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; Start-Sleep 1; Shot 'settings-look'
$mode = Get-Command Set-DisplayResolution -ErrorAction SilentlyContinue
if ($mode) { Set-DisplayResolution -Width 1280 -Height 720 -Force; Start-Sleep 9; $screen = [Drawing.Rectangle]::new(0, 0, 1280, 720); Shot 'resized' }
Stop-Bar 'the rest'
}

"--- log"; Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue | Where-Object { $_ -notmatch 'not an app window' }

foreach ($file in Get-ChildItem $out -Include *.png, *.jpg -Recurse) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.Name) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
