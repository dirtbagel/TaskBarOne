param($part)
# Runs the test copy with several settings and photographs each. For GitHub's Windows machine only.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -ReferencedAssemblies System.Drawing.Primitives, System.Collections, System.Runtime, System.Threading, System.Runtime.InteropServices, System.Linq @'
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
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr h, int w, int t);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o); [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);
  [DllImport("gdi32.dll")] static extern int GetBitmapBits(IntPtr b, int n, byte[] p); [DllImport("dwmapi.dll")] static extern int DwmFlush();
  // Watches a piece of the screen, picture by picture: when each new one came, and where its left edge or top of what changed is.
  public static System.Threading.Tasks.Task<string> Watch(int x, int y, int w, int h, int ms) { return System.Threading.Tasks.Task.Factory.StartNew(() => {
    IntPtr s = GetDC(IntPtr.Zero), d = CreateCompatibleDC(s), b = CreateCompatibleBitmap(s, w, h); SelectObject(d, b); byte[] now = new byte[w * h * 4], last = null; var t = System.Diagnostics.Stopwatch.StartNew();
    var seen = new System.Collections.Generic.List<string>(); int looks = 0, firsts = 0; double began = -1, end = 0;
    while (t.ElapsedMilliseconds < ms) { DwmFlush(); BitBlt(d, 0, 0, w, h, s, x, y, 0xCC0020); GetBitmapBits(b, now.Length, now); looks++; double at = t.Elapsed.TotalMilliseconds;
      if (last != null) { long diff = 0; for (int i = 0; i < now.Length; i += 4) diff += Math.Abs(now[i] - last[i]) + Math.Abs(now[i+1] - last[i+1]) + Math.Abs(now[i+2] - last[i+2]);
        if (diff > 0) { if (began < 0) began = at; firsts++; seen.Add((int)(at - began) + ":" + diff / (w * h / 100 + 1)); end = at; } }
      last = (byte[])now.Clone(); }
    return "looks " + looks + " in " + ms + " ms, new pictures " + firsts + " over " + (int)(end - began) + " ms; when:how much " + string.Join(" ", seen); }, System.Threading.Tasks.TaskCreationOptions.LongRunning); }
  public static int Notify() { int s; SHQueryUserNotificationState(out s); return s; }
}
'@
[Native]::SetProcessDPIAware() | Out-Null
$ErrorActionPreference = 'Continue'
$out = New-Item pictures -ItemType Directory -Force
$exe = Get-ChildItem src/TaskBarOne/bin/Release -Recurse -Filter TaskBarOne.exe | Select-Object -First 1 -ExpandProperty FullName
$data = Join-Path $env:LOCALAPPDATA 'TaskBarOne Test'
if (Get-Command Set-DisplayResolution -ErrorAction SilentlyContinue) { Set-DisplayResolution -Width 1280 -Height 1024 -Force; Start-Sleep 5 }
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



# A piece of the screen, by its corners.
function Cut($name, $x, $y, $w, $h) {
    $x = [Math]::Max(0, [int]$x); $y = [Math]::Max(0, [int]$y); $w = [Math]::Min($screen.Width - $x, [int]$w); $h = [Math]::Min($screen.Height - $y, [int]$h)
    $b = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen($x, $y, 0, 0, $b.Size); $b.Save((Join-Path $out.FullName "$name.png")); $g.Dispose(); $b.Dispose()
}
function Bottom($name, $h = 420) { Cut $name 0 ($screen.Height - $h) $screen.Width $h }
function Window($name, $title) { $h = [Native]::FindWindow([NullString]::Value, $title); if ($h -eq [IntPtr]::Zero) { "note: no window '$title'" | Out-Host; Shot $name; return }
    $r = [Native+R]::new(); [Native]::GetWindowRect($h, [ref]$r) | Out-Null; Cut $name ($r.L - 4) ($r.T - 4) ($r.Rt - $r.L + 8) ($r.B - $r.T + 8) }
function Wheel($n, $by = -120) { foreach ($i in 1..$n) { [Native]::mouse_event(0x800, 0, 0, $by, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }; Start-Sleep -Milliseconds 700 }
function Esc { [Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}'); Away }
Get-Process | Where-Object { $_.MainWindowTitle -match 'System Properties|Performance Options|Server Manager' } | Stop-Process -Force -ErrorAction SilentlyContinue

if ($part -like 'settings*') {
    $look = if ($part -eq 'settings-light') { @{ Theme = 'Light'; Layout = 'Bar'; Magnify = $false } } else { @{ Layout = 'Dock'; Magnify = $true } }
    Start-Bar $look
    Start-Process $exe '--test'; Start-Sleep 4
    foreach ($page in 'Look', 'Taskbar', 'Auto-hide', 'Widgets', 'Displays', 'General') {
        On $page; Click; Point 60 200; Start-Sleep 1; Window "$part-$($page.ToLower())" 'TaskBarOne settings'
        if ($page -in 'Look', 'Taskbar') { Point 700 520; Wheel 20; Point 60 200; Start-Sleep 1; Window "$part-$($page.ToLower())-end" 'TaskBarOne settings' } }
    if ($part -eq 'settings-dark') {
        # How things answer the cursor and the keyboard.
        On 'General'; Click; On 'Check now'; Start-Sleep 1; Window 'hover-button' 'TaskBarOne settings'
        On 'Show seconds'; Start-Sleep 1; Window 'hover-toggle' 'TaskBarOne settings'
        On 'Look'; Click; Point 700 520; Wheel 20; On 'Dot'; Start-Sleep 1; Window 'hover-segment' 'TaskBarOne settings'
        On 'Navy'; Start-Sleep 2; Window 'hover-swatch' 'TaskBarOne settings'
        On 'Colour as #RRGGBB'; Start-Sleep 1; Window 'hover-entry' 'TaskBarOne settings'
        foreach ($i in 1..14) { [Windows.Forms.SendKeys]::SendWait('{TAB}'); Start-Sleep -Milliseconds 250; if ($i -in 2, 4, 6, 8, 10, 12) { Window "focus-$i" 'TaskBarOne settings' } }
    }
    if ($part -eq 'settings-dark') {
        $file = 'C:\copy.json'
        On 'General'; Click; Start-Sleep 1; On 'Save a copy…'; Click; Start-Sleep 3; [Windows.Forms.SendKeys]::SendWait("$file{ENTER}"); Start-Sleep 2
        On 'Restore…'; Click; Start-Sleep 3; [Windows.Forms.SendKeys]::SendWait("$file{ENTER}"); Start-Sleep 2; Shot 'confirm'; [Windows.Forms.SendKeys]::SendWait('{ESC}')
    }
    Stop-Bar $part
}
if ($part -eq 'menus') {
    Start-Process notepad; Start-Process notepad; Start-Sleep 2
    foreach ($theme in 'Dark', 'Light') {
        Start-Bar @{ Layout = 'Dock'; Theme = $theme; Stacks = $stacks }
        On 'Notepad'; Click right; Start-Sleep 1; Bottom "menu-app-$theme"; Esc
        On 'Edge'; Click right; Start-Sleep 1; On 'Group with'; Start-Sleep 1; Bottom "menu-group-with-$theme" 560; Esc
        On 'Downloads'; Click right; Start-Sleep 1; On 'Sort by name'; Start-Sleep -Milliseconds 400; Bottom "menu-stack-$theme"; Esc
        On 'Tools'; Click right; Start-Sleep 1; Bottom "menu-group-$theme"
        if ($theme -eq 'Dark') { On 'Rename group…'; Click; Start-Sleep 2; Window 'rename' 'Rename group'; [Windows.Forms.SendKeys]::SendWait('{ESC}') } else { Esc }
        On 'Divider'; Click right; Start-Sleep 1; Bottom "menu-gap-$theme"; Esc
        Stop-Bar "menus $theme"
        Start-Bar @{ Layout = 'Bar'; Theme = $theme; Alignment = 'Center' }
        Point 40 ($screen.Height - 20); Click right; Start-Sleep 1; On 'Add folder stack…'; Start-Sleep -Milliseconds 400; Bottom "menu-bar-$theme"; Esc
        Stop-Bar "bar menu $theme"
    }
}
if ($part -eq 'popups') {
    Start-Process notepad; Start-Process notepad; Start-Sleep 2
    $grid = @(@{ Path = "$folder"; Sort = 'Newest'; View = 'Grid' })
    foreach ($theme in 'Dark', 'Light') {
        Start-Bar @{ Layout = 'Dock'; Theme = $theme; Stacks = $grid; Widgets = @(@{ Id = 'system'; Enabled = $true; Side = 'Apps' }) }
        On 'Downloads'; Start-Sleep 2; Bottom "tip-stack-$theme" 160
        Click; Start-Sleep 2; On 'notes.md'; Start-Sleep -Milliseconds 500; Bottom "popup-grid-$theme" 560; Esc; Point 60 200; Click; Start-Sleep 1
        On 'Notepad'; Start-Sleep 2; $r = Find 'Notepad'; Point ([int]($r.X + 120)) ([int]($r.Y - 90)); Start-Sleep -Milliseconds 300; Bottom "popup-previews-$theme"; Away
        On 'Firefox'; Start-Sleep 2; Bottom "popup-name-$theme" 160; Away
        On 'RAM'; Start-Sleep 2; Bottom "popup-system-$theme"; Away
        On 'Show hidden icons'; Click; Start-Sleep 2; $r = Find 'Show hidden icons'; Point ([int]($r.X - 60)) ([int]($r.Y - 40)); Start-Sleep -Milliseconds 400; Bottom "popup-tray-$theme"; Point 60 200; Click; Start-Sleep 1
        On 'Network, volume and battery'; Wheel 1 120; Bottom "popup-volume-$theme"; Away; Start-Sleep 1
        $one = [Windows.Forms.NotifyIcon]::new(); $one.Icon = [Drawing.SystemIcons]::Shield; $one.Text = 'Old app'; $one.Visible = $true
        $one.ShowBalloonTip(5000, 'Backup finished', 'All 214 files were copied to the external drive.', 'Info')
        1..25 | ForEach-Object { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }; "note: notification state $([Native]::Notify())" | Out-Host; Bottom "popup-notice-$theme"; $one.Dispose()
        Stop-Bar "popups $theme"
    }
}
if ($part -eq 'rest') {
    # Something to play, for the now-playing card.
    $wav = Join-Path $env:TEMP 'song.wav'; $rate = 8000; $len = $rate * 200
    $w = [IO.BinaryWriter]::new([IO.File]::Create($wav)); $w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $len)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $w.Write([int]16); $w.Write([int16]1); $w.Write([int16]1); $w.Write([int]$rate); $w.Write([int]$rate); $w.Write([int16]1); $w.Write([int16]8); $w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$len)
    $noise = [byte[]]::new($len); for ($i = 0; $i -lt $len; $i++) { $noise[$i] = 118 + 20 * ([Math]::Floor($i / 16) % 2) }; $w.Write($noise); $w.Dispose()
    $page = Join-Path $env:TEMP 'song.html'
    @"
<title>Player</title><audio id=a src=song.wav autoplay loop></audio><script>
const c=document.createElement('canvas');c.width=c.height=256;const g=c.getContext('2d');g.fillStyle='#c2452d';g.fillRect(0,0,256,256);g.fillStyle='#f3c34b';g.beginPath();g.arc(128,150,80,0,7);g.fill();
navigator.mediaSession.metadata=new MediaMetadata({title:'Afternoon Light',artist:'The Quiet Hours',album:'Long Way Home',artwork:[{src:c.toDataURL(),sizes:'256x256',type:'image/png'}]});
for(const k of ['play','pause','nexttrack','previoustrack'])navigator.mediaSession.setActionHandler(k,()=>{});a.play();</script>
"@ | Set-Content $page
    Start-Process $apps['Chrome'] "--no-first-run --no-default-browser-check --autoplay-policy=no-user-gesture-required --window-size=500,300 --window-position=100,100 file:///$($page -replace '\\','/')"
    Start-Sleep 8
    foreach ($theme in 'Dark', 'Light') {
        Start-Bar @{ Layout = 'Dock'; Theme = $theme; Stacks = $stacks; Widgets = @(@{ Id = 'media'; Enabled = $true; Side = 'Tray' }) }
        foreach ($try in 1..10) { if (Find 'Afternoon Light') { break }; Start-Sleep 1 }; On 'Afternoon Light'; Start-Sleep 2; Bottom "popup-playing-$theme"; Away
        On 'Downloads'; Click; Start-Sleep 1; Bottom "fan-stack-$theme" 860; Point 60 200; Click; Start-Sleep 1
        On 'Tools'; Click; Start-Sleep 1; Bottom "fan-group-$theme" 560; Point 60 200; Click; Start-Sleep 1
        Stop-Bar "rest $theme"
    }
    $more = 'mspaint', 'charmap', 'control', 'dfrgui', 'magnify', 'mmc', 'msinfo32', 'narrator', 'osk', 'perfmon', 'taskmgr', 'cleanmgr', 'msconfig', 'mstsc', 'calc', 'odbcad32', 'iexpress', 'winver', 'eventvwr', 'colorcpl', 'dxdiag'
    Pins ($usual + @($more | Where-Object { Test-Path "C:\Windows\System32\$_.exe" } | ForEach-Object { , @($_, "C:\Windows\System32\$_.exe") }))
    Start-Process msinfo32
    Start-Bar @{ BarSize = 1.4; IconSize = 'Large'; Indicator = 'Dot' }
    On 'More apps'; Click; Start-Sleep 2; $r = Find 'More apps'; Point ([int]($r.X)) ([int]($r.Y - 90)); Start-Sleep -Milliseconds 400; Bottom 'popup-overflow' 560
    Stop-Bar 'overflow'
    foreach ($theme in 'Dark', 'Light') { '{ "Theme": "' + $theme + '" }' | Set-Content (Join-Path $data 'settings.json'); $app = Start-Process $exe '--test' -PassThru; Start-Sleep 6; Window "welcome-$theme" 'TaskBarOne has a new look'; Shot "welcome-full-$theme"; Stop-Bar "welcome $theme" }
}

if ($part -eq 'top') {
    # The bar at the top, and larger than usual: pop-ups hang below it, at their own size.
    Start-Process notepad; Start-Sleep 2
    Start-Bar @{ Layout = 'Dock'; Position = 'Top'; BarSize = 1.3; Stacks = @(@{ Path = "$folder"; Sort = 'Newest'; View = 'Grid' }); Widgets = @(@{ Id = 'system'; Enabled = $true; Side = 'Apps' }) }
    function Top($name) { Cut $name 0 0 $screen.Width 480 }
    On 'Notepad'; Start-Sleep 2; Top 'top-previews'; Click right; Start-Sleep 1; Top 'top-menu'; Esc
    On 'Downloads'; Start-Sleep 2; Top 'top-tip'; Click; Start-Sleep 2; Top 'top-grid'; Point 60 600; Click; Start-Sleep 1
    On 'RAM'; Start-Sleep 2; Top 'top-system'; Away
    On 'Show hidden icons'; Click; Start-Sleep 2; Top 'top-tray'; Point 60 600; Click; Start-Sleep 1
    On 'Network, volume and battery'; Wheel 1 120; Top 'top-volume'
    Stop-Bar 'top'
}
if ($part -like 'memory*') {
    # A row of icons too long for the bar, with 1.1.1 and this version on the same machine: memory has to stand still.
    $more = 'mspaint', 'charmap', 'control', 'dfrgui', 'magnify', 'mmc', 'msinfo32', 'narrator', 'osk', 'perfmon', 'taskmgr', 'cleanmgr', 'msconfig', 'mstsc', 'calc', 'odbcad32', 'iexpress', 'winver', 'eventvwr', 'colorcpl', 'dxdiag'
    Pins ($usual + @($more | Where-Object { Test-Path "C:\Windows\System32\$_.exe" } | ForEach-Object { , @($_, "C:\Windows\System32\$_.exe") }))
    $new = $exe
    foreach ($size in 0.9, 1) { foreach ($seconds in $false, $true) { foreach ($date in $true, $false) { foreach ($version in 'before', 'after') {
        $exe = if ($version -eq 'before') { (Resolve-Path 'before/TaskBarOne.exe').Path } else { $new }
        Start-Bar @{ IconSize = 'Large'; BarSize = $size; ShowSeconds = $seconds; ShowDate = $date }
        $q = Get-Process -Id $app.Id; $m = $q.PrivateMemorySize64; $c = $q.CPU; Start-Sleep 3; $q.Refresh()
        "note: $version size $size seconds $seconds date $date private $([int]($m / 1MB)) then $([int]($q.PrivateMemorySize64 / 1MB)) MB, processor $([int](($q.CPU - $c) * 33))% of one core" | Out-Host
        Stop-Process -Id $app.Id -Force; Start-Sleep 1 } } } }
}

"--- log"; Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue | Where-Object { $_ -notmatch 'not an app window|\[motion\]' }

# The pictures again, as text in the log, for a reader who can open the log but not the attached files.
foreach ($file in Get-ChildItem $out -Include *.png, *.jpg -Recurse) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.Name) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
