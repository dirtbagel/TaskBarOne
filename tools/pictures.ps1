# Runs the test copy with several settings and photographs each. For GitHub's Windows machine only.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Native {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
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
    'glass-dock'      = @{ Layout = 'Dock'; BarStyle = 'Glass' }
    'solid-bar'       = @{ Layout = 'Bar'; BarStyle = 'Solid'; BarSize = 1.27 }
}
foreach ($name in $cases.Keys) {
    [Native]::SetCursorPos(400, 200) | Out-Null
    $cases[$name] | ConvertTo-Json | Set-Content (Join-Path $data 'settings.json')
    $app = Start-Process $exe '--test' -PassThru
    Start-Sleep 7
    Shot $name
    if ($name -eq 'frosted-dock-14') {
        # The apps are centred: Start, then the three pins. Point at the middle one.
        [Native]::SetCursorPos($screen.Width / 2 + 20, $screen.Height - 35) | Out-Null
        Start-Sleep 1; [Native]::SetCursorPos($screen.Width / 2 + 22, $screen.Height - 34) | Out-Null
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
Get-Content (Join-Path $data 'error.log') -ErrorAction SilentlyContinue | Tee-Object "$out/log.txt" -Append
Remove-Item $paper

# The pictures again, as text in the log, for a reader who can open the log but not the attached files.
foreach ($file in Get-ChildItem $out -Filter *.png) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($file.FullName))
    for ($i = 0; $i -lt $text.Length; $i += 8000) { "PIC $($file.BaseName) $($text.Substring($i, [Math]::Min(8000, $text.Length - $i)))" }
}
