using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TaskBarOne.Settings;

namespace TaskBarOne.Widgets;

/// <summary>RAM, CPU, GPU and ping as four compact readings with tiny bars; the full figures on hover.</summary>
internal sealed class SystemMonitorWidget : IWidget
{
    private const double PingScaleMs = 200; // a full ping bar
    private readonly DispatcherTimer _sampler = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _pinger = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Meter _ram = new("RAM"), _cpu = new("CPU"), _gpu = new("GPU"), _ping = new("PING");
    private readonly TextBlock _ramDetail = Detail(), _cpuDetail = Detail(), _gpuDetail = Detail(), _pingDetail = Detail();
    private GpuUsage? _gpuUsage;
    private bool _gpuTried;
    private long _lastIdle, _lastTotal;
    private Ping? _pingClient;
    private bool _pinging;
    private (string Text, double Fraction)? _pendingPing; // shown with the next sample, so both share one repaint

    public FrameworkElement Tile { get; }
    public FrameworkElement Details { get; }

    public SystemMonitorWidget()
    {
        Tile = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(4, 0, 4, 0),
            Children = { _ram.View, _cpu.View, _gpu.View, _ping.View },
        };

        var grid = new Grid { MinWidth = 190 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        AddRow(grid, "Memory", _ramDetail);
        AddRow(grid, "Processor", _cpuDetail);
        AddRow(grid, "Graphics", _gpuDetail);
        AddRow(grid, "Ping", _pingDetail);
        Details = new Border { Padding = new Thickness(6, 2, 6, 2), Child = grid };

        _sampler.Tick += (_, _) => Sample();
        _pinger.Tick += (_, _) => _ = PingOnce();
    }

    public void Start()
    {
        // The GPU counters are the costly part, so they're set up only once the widget is actually shown.
        if (!_gpuTried)
        {
            _gpuTried = true;
            _gpuUsage = GpuUsage.TryCreate();
            if (_gpuUsage is null) Log.Error("GPU usage counters aren't available");
        }
        Sample();
        _ = PingOnce();
        _sampler.Start();
        _pinger.Start();
    }

    public void Stop()
    {
        _sampler.Stop();
        _pinger.Stop();
    }

    public void Dispose()
    {
        Stop();
        _gpuUsage?.Dispose();
        _pingClient?.Dispose();
    }

    private void Sample()
    {
        if (_pendingPing is { } ping)
        {
            _ping.Set(ping.Text, ping.Fraction);
            _pendingPing = null;
        }
        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            double used = mem.TotalPhys - mem.AvailPhys;
            _ram.Set($"{mem.Load}%", mem.Load / 100.0);
            _ramDetail.Text = $"{used / Gb:0.0} / {mem.TotalPhys / Gb:0.0} GB in use";
        }

        // Kernel time includes idle time, so busy = 1 − idle / (kernel + user) between two readings.
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long total = kernel + user, dTotal = total - _lastTotal, dIdle = idle - _lastIdle;
            if (_lastTotal != 0 && dTotal > 0)
            {
                double busy = Math.Clamp(1 - (double)dIdle / dTotal, 0, 1);
                _cpu.Set($"{busy * 100:0}%", busy);
                _cpuDetail.Text = $"{busy * 100:0}% busy";
            }
            _lastIdle = idle;
            _lastTotal = total;
        }

        if (_gpuUsage?.Read() is double gpu)
        {
            _gpu.Set($"{gpu:0}%", gpu / 100);
            _gpuDetail.Text = $"{gpu:0}% busy";
        }
        else if (_gpuUsage is null)
        {
            _gpu.Set("—", 0);
            _gpuDetail.Text = "Not available";
        }
    }

    private async Task PingOnce()
    {
        if (_pinging) return;
        _pinging = true;
        string host = AppSettings.Current.PingHost.Trim();
        try
        {
            _pingClient ??= new Ping();
            var reply = await _pingClient.SendPingAsync(host, 1000);
            if (reply.Status == IPStatus.Success)
            {
                _pendingPing = ($"{reply.RoundtripTime}ms", reply.RoundtripTime / PingScaleMs);
                _pingDetail.Text = $"{reply.RoundtripTime} ms to {host}";
                return;
            }
        }
        catch (Exception)
        {
            // Offline, or a host that doesn't resolve: shown as no reply below.
        }
        finally
        {
            _pinging = false;
        }
        _pendingPing = ("—", 0);
        _pingDetail.Text = $"No reply from {host}";
    }

    private const double Gb = 1024.0 * 1024 * 1024;

    private static TextBlock Detail() => new() { Foreground = Res("BarText"), Margin = new Thickness(0, 3, 0, 3) };

    private static void AddRow(Grid grid, string label, TextBlock value)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition());
        var name = new TextBlock { Text = label, Foreground = Res("BarTextDim"), Margin = new Thickness(0, 3, 16, 3) };
        Grid.SetRow(name, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 1);
        grid.Children.Add(name);
        grid.Children.Add(value);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>One reading: the number, a small label, and a thin bar that turns orange when nearly full.</summary>
    private sealed class Meter
    {
        private const double BarWidth = 26;
        private readonly TextBlock _value = new()
        {
            FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Res("BarText"), Text = "—",
        };
        private readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1.25), Width = 0 };

        public FrameworkElement View { get; }

        public Meter(string label)
        {
            View = new StackPanel
            {
                Width = 40,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    _value,
                    new TextBlock
                    {
                        Text = label, FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = Res("BarTextDim"), Margin = new Thickness(0, -1, 0, 2),
                    },
                    new Border
                    {
                        Width = BarWidth, Height = 2.5, CornerRadius = new CornerRadius(1.25),
                        Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), Child = _fill,
                    },
                },
            };
        }

        // Every repaint of the bar costs several milliseconds (software rendering of a layered window), so
        // touch the visuals only when what's drawn actually changes: whole-DIP bar widths, unchanged text skipped.
        public void Set(string text, double fraction)
        {
            fraction = Math.Clamp(fraction, 0, 1);
            double width = Math.Round(BarWidth * fraction);
            var fill = Res(fraction > 0.85 ? "FlashAccent" : "Accent");
            if (_value.Text != text) _value.Text = text;
            if (_fill.Width != width) _fill.Width = width;
            if (_fill.Background != fill) _fill.Background = fill;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}
