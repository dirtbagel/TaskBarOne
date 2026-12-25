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
  delegate bool EnumProc(IntPtr h, IntPtr p); [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p); [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int t, out IntPtr r);
  // Tells one program's windows that the PC is going to sleep or has woken up, as Windows does.
  public static int Power(int pid, int what) { int n = 0; EnumWindows((h, p) => { int o; GetWindowThreadProcessId(h, out o); if (o == pid) { IntPtr r; SendMessageTimeout(h, 0x218, (IntPtr)what, IntPtr.Zero, 2, 2000, out r); n++; } return true; }, IntPtr.Zero); return n; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct DM { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public short Spec, Drv, Size, Extra; public int Fields, X, Y, Orient, Fixed; public short Color, Duplex, YRes, TT, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public short Log; public int Bits, W, H, Flags, Hz; public int a, b, c, d, e, f, g, i; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsEx(string n, int m, ref DM d, int f); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string n, ref DM d, IntPtr h, int f, IntPtr l);
  public static string Mode(string n) { var d = new DM(); d.Size = (short)Marshal.SizeOf(typeof(DM)); EnumDisplaySettingsEx(n, -1, ref d, 0); return n + " " + d.W + "x" + d.H + " at " + d.X + "," + d.Y + " " + d.Hz + " Hz"; }
  public static int SetMode(string n, int w, int h, int hz, int x) { var d = new DM(); d.Size = (short)Marshal.SizeOf(typeof(DM)); d.W = w; d.H = h; d.Hz = hz; d.X = x; d.Fields = 0x20 | 0x80000 | 0x100000 | 0x400000; return ChangeDisplaySettingsEx(n, ref d, IntPtr.Zero, 1, IntPtr.Zero); }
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


function Watch($name, $x, $y, $w, $h, $ms, [scriptblock]$start) { $t = [Native]::Watch($x, $y, $w, $h, $ms); Start-Sleep -Milliseconds 120; & $start; "TRACK $name $($t.Result)" | Out-Host }

function To($x, $y) { [Native]::SetCursorPos($x, $y) | Out-Null; [Native]::mouse_event(1, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 15 }
function Trust($folder) { Get-ChildItem $folder -Recurse -Include *.cat, *.sys | ForEach-Object { $c = (Get-AuthenticodeSignature $_.FullName).SignerCertificate; if ($c) { foreach ($where in 'TrustedPublisher', 'Root') { $s = [Security.Cryptography.X509Certificates.X509Store]::new($where, 'LocalMachine'); $s.Open('ReadWrite'); $s.Add($c); $s.Close() } } } }

if ($part -match 'screens|fast') {
# A second, pretend monitor, faster than the first.
$t = New-Item C:\vdd -ItemType Directory -Force
Invoke-WebRequest https://github.com/nefarius/nefcon/releases/download/v1.14.0/nefcon_v1.14.0.zip -OutFile C:\vdd\n.zip; Expand-Archive C:\vdd\n.zip C:\vdd\n -Force
Invoke-WebRequest https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/25.7.23/VirtualDisplayDriver-x86.Driver.Only.zip -OutFile C:\vdd\d.zip; Expand-Archive C:\vdd\d.zip C:\vdd\d -Force
$inf = Get-ChildItem C:\vdd\d -Recurse -Filter *.inf | Select-Object -First 1; "note: driver $inf"
Trust $inf.DirectoryName
New-Item C:\VirtualDisplayDriver -ItemType Directory -Force | Out-Null
'<?xml version="1.0" encoding="utf-8"?><vdd_settings><monitors><count>1</count></monitors><gpu><friendlyname>default</friendlyname></gpu><global><g_refresh_rate>60</g_refresh_rate><g_refresh_rate>165</g_refresh_rate></global><resolutions><resolution><width>1920</width><height>1080</height><refresh_rate>165</refresh_rate></resolution></resolutions><options><CustomEdid>false</CustomEdid><HardwareCursor>true</HardwareCursor></options></vdd_settings>' | Set-Content C:\VirtualDisplayDriver\vdd_settings.xml
$nef = Get-ChildItem C:\vdd\n -Recurse -Filter nefconc.exe | Where-Object FullName -match 'x64' | Select-Object -First 1 -ExpandProperty FullName
& $nef install $inf.FullName 'Root\MttVDD' 2>&1 | Out-Host
Start-Sleep 8
DisplaySwitch.exe /extend; Start-Sleep 4
function Screens { Add-Type -AssemblyName System.Windows.Forms; Get-CimInstance Win32_VideoController | ForEach-Object { "note: adapter $($_.Name) $($_.Status) $($_.CurrentRefreshRate)" }; [Windows.Forms.Screen]::AllScreens | ForEach-Object { "note: screen " + [Native]::Mode($_.DeviceName) } }
Screens
$two = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary } | Select-Object -First 1
if ($two) { Start-Sleep 3; $two = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary } | Select-Object -First 1; $b2 = $two.Bounds }
if ($two -and $part -eq 'screens') {
    "note: set mode $([Native]::SetMode($two.DeviceName, 1920, 1080, 165, $screen.Width))"; Start-Sleep 3; Screens
    $two = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary } | Select-Object -First 1; $b2 = $two.Bounds
    function Shot2($name) { $b = [Drawing.Bitmap]::new($b2.Width, 300); [Drawing.Graphics]::FromImage($b).CopyFromScreen($b2.X, $b2.Bottom - 300, 0, 0, $b.Size); $b.Save((Join-Path $out.FullName "$name.png")) }
    Start-Bar @{ Layout = 'Dock'; Magnify = $true }; Start-Process notepad; Start-Sleep 3
    Shot 'one'; Shot2 'two'
    $h = [Native]::FindWindow('Notepad', [NullString]::Value); "note: notepad starts at $([Native]::Rect($h))"
    # Its preview, pulled over to the other screen.
    On 'Notepad'; Start-Sleep 1; $r = Find 'Notepad'; $x = [int]($r.X + $r.Width / 2); $y = $tall - 150
    Point $x $y; [Native]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero)
    foreach ($k in 1..40) { To ([int]($x + ($b2.X + 900 - $x) * $k / 40)) ([int]($y - 5 * $k)) }
    Start-Sleep -Milliseconds 400; [Native]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep 2
    "note: notepad dropped on the second screen, now $([Native]::Rect($h))"; Shot2 'moved'
    # The dock there: magnify and a jump, at that screen's rate.
    foreach ($k in 0..80) { To ($b2.X + 750 + 5 * $k) ($b2.Bottom - 34) }; Shot2 'two-magnified'; Away
    # A full-screen program on the second screen: that bar steps behind, this one stays.
    $game = Start-Process pwsh -PassThru -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = [Windows.Forms.Form]::new(); `$f.FormBorderStyle = 'None'; `$f.StartPosition = 'Manual'; `$f.Bounds = '$($b2.X),0,$($b2.Width),$($b2.Height)'; `$f.BackColor = 'DarkGreen'; `$f.Text = 'Game'; `$f.Add_Shown({ `$f.Activate() }); [Windows.Forms.Application]::Run(`$f)"
    Start-Sleep 5; "note: game on second screen: under its bar $([Native]::Under($b2.X + 960, $b2.Bottom - 34)), under the first bar $([Native]::Under(500, $tall - 34))"; Shot2 'two-game'; Shot 'one-game' 160
    $game | Stop-Process -Force; Start-Sleep 3; "note: game gone: second $([Native]::Under($b2.X + 960, $b2.Bottom - 34))"
    # Unplugged and plugged in again.
    Disable-PnpDevice -InstanceId (Get-PnpDevice -FriendlyName '*Virtual Display*' | Select-Object -First 1).InstanceId -Confirm:$false; Start-Sleep 8; Screens; "note: unplugged, notepad at $([Native]::Rect($h))"; Shot 'unplugged'
    Enable-PnpDevice -InstanceId (Get-PnpDevice -FriendlyName '*Virtual Display*' | Select-Object -First 1).InstanceId -Confirm:$false; Start-Sleep 10; Screens
    $n = @([Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)) | ForEach-Object { "$($_.Current.Name) $($_.Current.BoundingRectangle)" }); "note: plugged in again, bars: $($n -join ' | ')"
    Stop-Bar 'screens'
}
}

if ($part -eq 'sound') {
choco install vb-cable --no-progress -y 2>&1 | Select-Object -Last 6 | Out-Host
$dir = Get-ChildItem "$env:ProgramData\chocolatey\lib\vb-cable" -Recurse -Filter *.inf -ErrorAction SilentlyContinue | Select-Object -First 1
"note: package $($dir.FullName)"
if (-not (Get-PnpDevice -Class MEDIA -ErrorAction SilentlyContinue)) {
    Invoke-WebRequest https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip -OutFile C:\vb.zip; Expand-Archive C:\vb.zip C:\vb -Force; Trust C:\vb
    $p = Start-Process C:\vb\VBCABLE_Setup_x64.exe '-i', '-h' -PassThru; $p.WaitForExit(60000) | Out-Null }
Start-Service audiosrv; Start-Sleep 5
Get-PnpDevice -Class MEDIA, AudioEndpoint -ErrorAction SilentlyContinue | ForEach-Object { "note: sound $($_.FriendlyName) $($_.Status)" }
# A minute of tone in a page, which Edge plays from a process of its own.
$n = 8000 * 60; $m = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($m)
$w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $n)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $w.Write(16); $w.Write([int16]1); $w.Write([int16]1); $w.Write(8000); $w.Write(8000); $w.Write([int16]1); $w.Write([int16]8); $w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$n)
$b = [byte[]]::new($n); for ($k = 0; $k -lt $n; $k++) { $b[$k] = if ($k % 20 -lt 10) { 100 } else { 156 } }; $w.Write($b)
[IO.File]::WriteAllBytes("$env:TEMP\tone.wav", $m.ToArray()); "<title>Tone</title><audio src='tone.wav' autoplay loop></audio>" | Set-Content "$env:TEMP\tone.html"
Start-Bar @{ Layout = 'Dock' }
Start-Process $apps['Edge'] "--no-first-run --autoplay-policy=no-user-gesture-required --window-size=700,420 file:///$($env:TEMP -replace '\\','/')/tone.html"; Start-Sleep 12
function Slider { foreach ($e in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id))) { $s = $e.FindFirst('Descendants', [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Slider)); if ($s) { return $s } } }
On 'Edge'; Click right; Start-Sleep 2; Shot 'volume-menu'
$s = Slider; if ($s) { $v = $s.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern); "note: volume in the menu $($v.Current.Value)"
    $r = $s.Current.BoundingRectangle; Point ([int]($r.X + $r.Width * 0.3)) ([int]($r.Y + $r.Height / 2)); Click; Start-Sleep 1; "note: after a click at 30 percent $((Slider).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value)"; Shot 'volume-lower'
    [Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}'); Away; On 'Edge'; Click right; Start-Sleep 2; $s = Slider; if ($s) { "note: read from Windows again $($s.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value)" }; [Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}') } else { 'note: no volume in the menu' }
Away; $r = Find 'Quick settings'; Shot 'sound-bar' 160
Stop-Bar 'sound'
}

if ($part -eq 'tray') {
@"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
`$log = '$env:TEMP\tray.txt'; `$i = [Windows.Forms.NotifyIcon]::new(); `$i.Icon = [Drawing.SystemIcons]::Shield; `$i.Text = 'Tray test'; `$i.Visible = `$true
`$m = [Windows.Forms.ContextMenuStrip]::new(); `$m.Items.Add('Hello') | Out-Null; `$m.Add_Opened({ Add-Content `$log 'menu' }); `$m.Items[0].Add_Click({ Add-Content `$log 'hello' }); `$i.ContextMenuStrip = `$m
`$i.Add_MouseClick({ Add-Content `$log "click `$(`$_.Button)" }); `$i.Add_MouseDoubleClick({ Add-Content `$log "double `$(`$_.Button)" })
[Windows.Forms.Application]::Run()
"@ | Set-Content "$env:TEMP\tray.ps1"
Start-Bar @{ Layout = 'Dock' }
$tray = Start-Process pwsh -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-STA', '-File', "$env:TEMP\tray.ps1"; Start-Sleep 8
$byApp = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
$names = foreach ($w in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $byApp)) { foreach ($e in $w.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.Name) { "$($e.Current.Name)" } } }
"note: names on the bar: $(($names | Select-Object -Unique) -join ' | ')"
function Read-Tray($what) { Start-Sleep 1; "note: $what -> $((Get-Content "$env:TEMP\tray.txt" -ErrorAction SilentlyContinue) -join ', ')"; Remove-Item "$env:TEMP\tray.txt" -ErrorAction SilentlyContinue }
if (-not (Find 'Tray test')) { foreach ($name in 'Hidden icons', 'Show hidden icons', 'More tray icons', 'Tray') { if (Find $name) { On $name; Click; Start-Sleep 1; break } } }
Shot 'tray'
On 'Tray test'; Click; Read-Tray 'left click'
if (-not (Find 'Tray test')) { On $name; Click; Start-Sleep 1 }
On 'Tray test'; foreach ($k in 1..2) { foreach ($f in 2, 4) { [Native]::mouse_event($f, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 30 } }; Read-Tray 'double click'
if (-not (Find 'Tray test')) { On $name; Click; Start-Sleep 1 }
On 'Tray test'; Click right; Start-Sleep 1; Shot 'tray-menu'; [Windows.Forms.SendKeys]::SendWait('{DOWN}{ENTER}'); Read-Tray 'right click, then Hello'
Away
# Sleep and waking, as far as the bar can tell.
$k = Get-Process -Id $app.Id; "note: told $([Native]::Power($app.Id, 4)) windows it goes to sleep"; Start-Sleep 2; [Native]::Power($app.Id, 0x12) | Out-Null; [Native]::Power($app.Id, 7) | Out-Null; Start-Sleep 6
"note: after waking, running $(-not $app.HasExited), under the bar $([Native]::Under(500, $tall - 34))"; Start-Process notepad; Start-Sleep 3; On 'Notepad'; Click; Start-Sleep 1; Shot 'awake'
$game = Start-Process pwsh -PassThru -ArgumentList '-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; `$f = [Windows.Forms.Form]::new(); `$f.FormBorderStyle = 'None'; `$f.StartPosition = 'Manual'; `$f.Bounds = '0,0,$($screen.Width),$tall'; `$f.BackColor = 'DarkGreen'; `$f.Text = 'Game'; `$f.Add_Shown({ `$f.Activate() }); [Windows.Forms.Application]::Run(`$f)"
Start-Sleep 5; "note: full-screen program: under the bar's place $([Native]::Under(500, $tall - 34)), Windows says $([Native]::Notify())"; Shot 'game'
Point 500 ($tall - 34); Start-Sleep 1; "note: cursor there: $([Native]::Under(500, $tall - 34))"
$game | Stop-Process -Force; Start-Sleep 3; "note: it closed: $([Native]::Under(500, $tall - 34))"
Stop-Process -Name explorer -Force; Start-Sleep 12; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer; Start-Sleep 8 }; "note: Explorer restarted: bar $([Native]::Under(500, $tall - 34)), stock taskbar shown $([Windows.Automation.AutomationElement]::FromHandle([Native]::FindWindow('Shell_TrayWnd', [NullString]::Value)).Current.IsOffscreen -eq $false)"; Shot 'explorer'
Stop-Bar 'tray'; $tray | Stop-Process -Force -ErrorAction SilentlyContinue
}


if ($part -like 'load*') {
function Threads($p) { $h = @{}; foreach ($t in $p.Threads) { try { $h[$t.Id] = $t.TotalProcessorTime.TotalMilliseconds } catch { } }; $h }
function Load($what, $seconds, [scriptblock]$do) { $p = Get-Process -Id $app.Id; $c = $p.TotalProcessorTime; $before = Threads $p; $t = [Diagnostics.Stopwatch]::StartNew(); if ($do) { while ($t.Elapsed.TotalSeconds -lt $seconds) { & $do } } else { Start-Sleep $seconds }; $p.Refresh(); $took = $t.Elapsed.TotalMilliseconds
    $after = Threads $p; $busiest = $after.Keys | ForEach-Object { ($after[$_] - [double]$before[$_]) / $took * 100 } | Sort-Object -Descending | Select-Object -First 4 | ForEach-Object { '{0:F1}' -f $_ }
    $private = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($app.Id)").WorkingSetPrivate / 1MB
    "note: LOAD $part $what`: {0:F2} % of one core (threads {2}), {1:F0} MB private" -f (($p.TotalProcessorTime - $c).TotalMilliseconds / $took * 100), $private, ($busiest -join ' ') }
$fast = $part -match 'fast'
$s = @{ Layout = 'Dock'; Magnify = $true; Stacks = $stacks }; if ($part -match 'wide') { $s.BarStyle = 'Frosted'; $s.SystemMonitor = $true; $s.NowPlaying = $true }
Start-Bar $s; Start-Process notepad; Start-Sleep 25; Away
Load 'idle' 25
$r = Find 'Firefox'; $rx = [int]$r.X; $ry = [int]($r.Y + $r.Height / 2)
if ($fast) { $rx = $b2.X + [int]($b2.Width / 2) - 100; $ry = $b2.Bottom - 34 }
Load 'cursor trembling on an icon' 8 { To $rx $ry; To ($rx + 1) $ry; To ($rx + 2) $ry; To ($rx + 1) $ry }
Load 'sweeping over the icons' 10 { foreach ($k in 0..30) { To ($rx - 100 + 10 * $k) $ry }; foreach ($k in 0..30) { To ($rx + 200 - 10 * $k) $ry } }
[Native]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero)
Load 'dragging an icon back and forth' 10 { foreach ($k in 0..20) { To ($rx + 12 * $k) $ry }; foreach ($k in 0..20) { To ($rx + 240 - 12 * $k) $ry } }
[Native]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Away; Start-Sleep 8; Load 'idle at the end' 15
Stop-Bar $part
}

function Watch($name, $x, $y, $w, $h, $ms, [scriptblock]$start) { $t = [Native]::Watch($x, $y, $w, $h, $ms); Start-Sleep -Milliseconds 120; & $start; "TRACK $name $($t.Result)" | Out-Host }
if ($part -eq 'after') {
foreach ($layout in 'Dock', 'Bar') {
Start-Bar @{ Layout = $layout; Magnify = $true; MagnifyAmount = 1.6; IconSize = 'Large'; Stacks = $stacks }
$a = Find 'Firefox'; $my = [int]($a.Y + $a.Height / 2); $mx = [int]($a.X + $a.Width * 0.75)
Point $mx $my; Start-Sleep 2; Shot "$layout" 160
Watch "$layout trembling" 150 ($tall - 125) 500 120 2200 { foreach ($k in 1..60) { To ($mx + @(0, 1, 2, 1, 0, -1, -2, -1)[$k % 8]) $my } }
Watch "$layout moving" 150 ($tall - 125) 500 120 1500 { foreach ($k in 0..40) { To ($mx + 3 * $k) $my } }
$r = Find 'Downloads'; Point ([int]($r.X + $r.Width / 2)) $my; Start-Sleep 2; Shot "$layout-end" 160
Away; Shot "$layout-after" 160; Stop-Bar $layout
}
}
"--- log"; Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue | Where-Object { $_ -notmatch 'not an app window' }

foreach ($file in Get-ChildItem $out -Include *.png, *.jpg -Recurse) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.Name) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
