using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TaskBarOne.Settings;

namespace TaskBarOne.Widgets;

/// <summary>RAM, CPU, GPU and ping as four compact readings with tiny bars; the full figures and the last minute and a half on hover.</summary>
internal sealed class SystemMonitorWidget : IWidget
{
    private const double PingScaleMs = 200; // a full ping bar
    private readonly DispatcherTimer _sampler = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _pinger = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Meter _ram = new("RAM"), _cpu = new("CPU"), _gpu = new("GPU"), _ping = new("Ping");
    private readonly TextBlock _ramDetail = Detail(), _cpuDetail = Detail(), _gpuDetail = Detail(), _pingDetail = Detail();
    private readonly HistoryLine _ramHistory = new(), _cpuHistory = new(), _gpuHistory = new();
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

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        AddRow(grid, "Memory", _ramDetail, _ramHistory);
        AddRow(grid, "Processor", _cpuDetail, _cpuHistory);
        AddRow(grid, "Graphics", _gpuDetail, _gpuHistory);
        AddRow(grid, "Ping", _pingDetail, null);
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
            _ramHistory.Add(mem.Load / 100.0);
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
                _cpuHistory.Add(busy);
                _cpuDetail.Text = $"{busy * 100:0}% busy";
            }
            _lastIdle = idle;
            _lastTotal = total;
        }

        if (_gpuUsage?.Read() is double gpu)
        {
            _gpu.Set($"{gpu:0}%", gpu / 100);
            _gpuHistory.Add(gpu / 100);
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

    private static TextBlock Detail() => new() { Foreground = Res("BarText"), VerticalAlignment = VerticalAlignment.Center, MinWidth = 118 };

    private static void AddRow(Grid grid, string label, TextBlock value, HistoryLine? history)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition());
        var name = new TextBlock { Text = label, Foreground = Res("BarTextDim"), Margin = new Thickness(0, 5, 16, 5), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(name, row);
        Grid.SetRow(value, row);
        Grid.SetColumn(value, 2);
        if (history is not null)
        {
            Grid.SetRow(history, row);
            Grid.SetColumn(history, 1);
            grid.Children.Add(history);
        }
        grid.Children.Add(name);
        grid.Children.Add(value);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>One reading: the number, a small label, and a thin bar that turns orange when nearly full.</summary>
    private sealed class Meter
    {
        private const double BarHeight = 24;
        private readonly TextBlock _value = new() { FontSize = 12, Foreground = Res("BarText"), Text = "—" };
        private readonly Border _fill = new() { VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1.5), Height = 0 };

        public FrameworkElement View { get; }

        // An upright bar beside the number: it can be read at a glance, and leaves both lines of text a legible size.
        public Meter(string label)
        {
            View = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Width = 50,
                Children =
                {
                    new Border
                    {
                        Width = 3, Height = BarHeight, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(4, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center, Background = Res("Track"), Child = _fill,
                    },
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { _value, new TextBlock { Text = label, FontSize = 10, Foreground = Res("BarTextDim"), Margin = new Thickness(0, -1, 0, 0) } },
                    },
                },
            };
        }

        // Every repaint of the bar costs several milliseconds (software rendering of a layered window), so
        // touch the visuals only when what's drawn actually changes: whole-DIP bar heights, unchanged text skipped.
        public void Set(string text, double fraction)
        {
            fraction = Math.Clamp(fraction, 0, 1);
            double height = Math.Round(BarHeight * fraction);
            var fill = Res(fraction > 0.85 ? "FlashAccent" : "Accent");
            if (_value.Text != text) _value.Text = text;
            if (_fill.Height != height) _fill.Height = height;
            if (_fill.Background != fill) _fill.Background = fill;
        }
    }

    /// <summary>The last 45 samples as a filled line. Redrawn only while the card that holds it is open.</summary>
    private sealed class HistoryLine : FrameworkElement
    {
        private const int Samples = 45; // a minute and a half, at one every two seconds
        private readonly Queue<double> _values = new();

        public HistoryLine()
        {
            Width = 96;
            Height = 22;
            Margin = new Thickness(0, 3, 14, 3);
            IsVisibleChanged += (_, _) => { if (IsVisible) InvalidateVisual(); };
        }

        public void Add(double value)
        {
            _values.Enqueue(Math.Clamp(value, 0, 1));
            if (_values.Count > Samples) _values.Dequeue();
            if (IsVisible) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Res("SegmentTrack"), null, new Rect(RenderSize), 4, 4);
            if (_values.Count < 2) return;
            const double inset = 2;
            double step = (ActualWidth - 2 * inset) / (Samples - 1), tall = ActualHeight - 2 * inset;
            double x = ActualWidth - inset - step * (_values.Count - 1); // the newest sits at the right
            var points = _values.Select((v, i) => new Point(x + i * step, inset + tall * (1 - v))).ToList();
            var accent = (SolidColorBrush)Res("Accent");

            var area = new StreamGeometry();
            using (var g = area.Open())
            {
                g.BeginFigure(new Point(points[0].X, ActualHeight - inset), isFilled: true, isClosed: true);
                g.PolyLineTo(points, isStroked: false, isSmoothJoin: false);
                g.LineTo(new Point(points[^1].X, ActualHeight - inset), isStroked: false, isSmoothJoin: false);
            }
            dc.DrawGeometry(Theme.ThemeResources.Brush(Color.FromArgb(0x38, accent.Color.R, accent.Color.G, accent.Color.B)), null, area);

            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(points[0], isFilled: false, isClosed: false);
                g.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
            }
            dc.DrawGeometry(null, new Pen(accent, 1.25), line);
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
