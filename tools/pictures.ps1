# Runs the test copy with several settings and photographs each. For GitHub's Windows machine only.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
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
$out = New-Item pictures -ItemType Directory -Force
$exe = Get-ChildItem src/TaskBarOne/bin/Release -Recurse -Filter TaskBarOne.exe | Select-Object -First 1 -ExpandProperty FullName
$data = Join-Path $env:LOCALAPPDATA 'TaskBarOne Test'
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
"Windows $([Environment]::OSVersion.Version), screen $screen" | Tee-Object "$out/log.txt"
Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize EnableTransparency 1

# A busy wallpaper: fine stripes show exactly where the blur stops.
$bmp = [Drawing.Bitmap]::new($screen.Width, $screen.Height)
$g = [Drawing.Graphics]::FromImage($bmp)
$g.Clear([Drawing.Color]::SteelBlue)
for ($x = 0; $x -lt $screen.Width; $x += 12) { $g.FillRectangle([Drawing.Brushes]::Orange, $x, 0, 4, $screen.Height) }
for ($y = 0; $y -lt $screen.Height; $y += 12) { $g.FillRectangle([Drawing.Brushes]::White, 0, $y, $screen.Width, 2) }
$paper = Join-Path $out.FullName 'wallpaper.bmp'
$bmp.Save($paper, [Drawing.Imaging.ImageFormat]::Bmp)
[Native]::SystemParametersInfo(20, 0, $paper, 3) | Out-Null
(New-Object -ComObject Shell.Application).MinimizeAll()

function Shot($name) {
    $b = [Drawing.Bitmap]::new($screen.Width, $screen.Height)
    [Drawing.Graphics]::FromImage($b).CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $b.Save((Join-Path $out.FullName "$name.png"))
}

New-Item $data -ItemType Directory -Force | Out-Null
@{ Version = 1; KnownWindowsPins = @(); Pins = @(
    @{ Id = 'exe:notepad'; Kind = 'Program'; Name = 'Notepad'; Path = 'C:\Windows\System32\notepad.exe'; Target = 'C:\Windows\System32\notepad.exe' }
    @{ Id = 'exe:mspaint'; Kind = 'Program'; Name = 'Command Prompt'; Path = 'C:\Windows\System32\cmd.exe'; Target = 'C:\Windows\System32\cmd.exe' }
    @{ Id = 'exe:regedit'; Kind = 'Program'; Name = 'Registry Editor'; Path = 'C:\Windows\regedit.exe'; Target = 'C:\Windows\regedit.exe' }
) } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $data 'pins.json')

$cases = [ordered]@{
    'frosted-dock-14' = @{ Layout = 'Dock'; BarStyle = 'Frosted'; DockRoundness = 14 }
    'frosted-dock-24' = @{ Layout = 'Dock'; BarStyle = 'Frosted'; DockRoundness = 24; BarSize = 1.13 }
    'frosted-dock-4'  = @{ Layout = 'Dock'; BarStyle = 'Frosted'; DockRoundness = 4; BarSize = 0.91 }
    'frosted-bar'     = @{ Layout = 'Bar'; BarStyle = 'Frosted' }
    'frosted-hiding'  = @{ Layout = 'Bar'; BarStyle = 'Frosted'; AutoHide = $true }
    'no-transparency' = @{ Layout = 'Dock'; BarStyle = 'Frosted' }
    'glass-dock'      = @{ Layout = 'Dock'; BarStyle = 'Glass' }
    'solid-bar'       = @{ Layout = 'Bar'; BarStyle = 'Solid'; BarSize = 1.27 }
}
foreach ($name in $cases.Keys) {
    [Native]::SetCursorPos(400, 200) | Out-Null
    $cases[$name] | ConvertTo-Json | Set-Content (Join-Path $data 'settings.json')
    Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize EnableTransparency ([int]($name -ne 'no-transparency'))
    $app = Start-Process $exe '--test' -PassThru
    Start-Sleep 7
    Shot $name
    if ($name -eq 'frosted-dock-14') {
        # The apps are centred: Start, then the three pins. Point at the middle one.
        $x = [int]($screen.Width / 2); $y = $screen.Height - 35
        foreach ($step in 0..6) { [Native]::mouse_event(0x8001, [int](($x + $step) * 65535 / $screen.Width), [int]($y * 65535 / $screen.Height), 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 80 }
        "note: cursor $([Windows.Forms.Cursor]::Position), over $([Native]::Under($x, $y)), notification state $([Native]::Notify())"
        Start-Sleep 2; Shot 'name-on-hover'
        [Native]::SetCursorPos(400, 200) | Out-Null
        $tray = [Windows.Forms.NotifyIcon]::new()
        $tray.Icon = [Drawing.SystemIcons]::Shield; $tray.Text = 'Old app'; $tray.Visible = $true
        $tray.ShowBalloonTip(5000, 'Backup finished', 'All 214 files were copied to the external drive.', 'Info')
        1..30 | ForEach-Object { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
        Shot 'notification'
        $tray.Dispose()
        Start-Process $exe '--test'; Start-Sleep 4; Shot 'settings'
    }
    "$name running: $(-not $app.HasExited), working set $([int]((Get-Process -Id $app.Id).WorkingSet64 / 1MB)) MB" | Tee-Object "$out/log.txt" -Append
    Stop-Process -Id $app.Id -Force; Start-Sleep 3
}
# The same two docks as released in 0.2.0, to compare.
git fetch -q --depth 1 origin main; git worktree add -q ../old FETCH_HEAD
dotnet build ../old/src/TaskBarOne -c Release --nologo -v quiet | Out-Null
$old = Get-ChildItem ../old/src/TaskBarOne/bin/Release -Recurse -Filter TaskBarOne.exe | Select-Object -First 1 -ExpandProperty FullName
foreach ($name in 'frosted-dock-14', 'frosted-dock-24', 'frosted-dock-4') {
    $cases[$name] | ConvertTo-Json | Set-Content (Join-Path $data 'settings.json')
    $app = Start-Process $old '--test' -PassThru; Start-Sleep 7; Shot "old-$name"
    Stop-Process -Id $app.Id -Force; Start-Sleep 3
}
Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue | Tee-Object "$out/log.txt" -Append
Remove-Item $paper

# The pictures again, as text in the log, for a reader who can open the log but not the attached files.
foreach ($file in Get-ChildItem $out -Filter *.png) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.BaseName) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
