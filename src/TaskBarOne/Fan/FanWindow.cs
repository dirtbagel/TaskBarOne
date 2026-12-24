using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using TaskBarOne.Theme;

namespace TaskBarOne.Fan;

/// <summary>One entry of a fan: a file, an app, or a button at its tip.</summary>
internal sealed record FanEntry(string Label, Action Open)
{
    /// <summary>Asked for on another thread, at this many device pixels.</summary>
    public Func<int, ImageSource?>? Icon { get; init; }

    /// <summary>A symbol instead of an icon.</summary>
    public string? Glyph { get; init; }

    /// <summary>A file that can be dragged out into another app.</summary>
    public string? DragPath { get; init; }

    /// <summary>What a right-click does.</summary>
    public Action? Menu { get; init; }

    /// <summary>The colour of the dot beside an app that's open, or null.</summary>
    public Brush? Marker { get; init; }
}

/// <summary>
/// The fan a folder stack or an app group opens into, as on the macOS dock: its entries swing out of the icon along a
/// curve, each with its name beside it, and fold back into the icon when it closes. It is one clear window; clicks between
/// the entries go to whatever is behind and close it.
/// </summary>
internal sealed class FanWindow : Window
{
    private const double IconSize = 44, Step = 54, LabelWidth = 220, LabelGap = 10, Clear = 10;
    private const double OpenMs = 460, CloseMs = 190, StaggerMs = 9;
    public const int MostEntries = 12;

    // Fully clear pixels of a window like this let the mouse through.
    private static readonly Brush AlmostClear = ThemeResources.Brush(Color.FromArgb(1, 0, 0, 0));

    private readonly Canvas _canvas = new();
    private readonly List<Blade> _blades = [];
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _outside = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly IntPtr _bar;
    private readonly bool _top;
    private readonly double _dpi;
    private double _aside = 1; // which way it bends: right, or left near the screen's right edge
    private Point _origin;     // the icon's centre, inside this window
    private bool _folding, _moving, _dragging, _closed;
    private Blade? _chosen;

    /// <summary>What it was opened for, so the same icon can close it.</summary>
    public object Source { get; }

    /// <summary>Folding back or gone: no longer something to close.</summary>
    public bool IsFolding => _folding || _closed;

    // An entry on screen: the parts that move, and how it answers the cursor.
    private sealed class Blade(FanEntry entry, Canvas body, double along)
    {
        public readonly FanEntry Entry = entry;
        public readonly Canvas Body = body;
        public readonly double Along = along;
        public readonly ScaleTransform Size = new(0, 0);
        public readonly RotateTransform Lean = new();
        public readonly TranslateTransform Place = new();
        public Image? Picture;
        public FrameworkElement? Label;
        public double Hover; // 0 to 1, eased
    }

    private FanWindow(object source, FrameworkElement icon, IntPtr bar, bool top)
    {
        Source = source;
        _bar = bar;
        _top = top;
        _dpi = VisualTreeHelper.GetDpi(icon).DpiScaleX;
        Title = "TaskBarOne fan";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = null;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Content = _canvas;
        // Slanted text can't sit on whole pixels, so it's drawn the way large text is.
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        new WindowInteropHelper(this).Owner = bar;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _outside.Stop();
            Moving(false);
        };
    }

    /// <summary>Opens a fan out of an icon on the bar.</summary>
    /// <param name="tip">The last entry, which always gets a place: the way to everything that didn't fit.</param>
    public static FanWindow Open(object source, FrameworkElement icon, IntPtr bar, bool top, IReadOnlyList<FanEntry> entries, Func<int, FanEntry?> tip)
    {
        var fan = new FanWindow(source, icon, bar, top);
        fan.Build(icon, entries, tip);
        fan.Moving(true);
        fan.StartWatching();
        return fan;
    }

    // ---- Laying it out ----

    private void Build(FrameworkElement icon, IReadOnlyList<FanEntry> entries, Func<int, FanEntry?> tip)
    {
        // All in DIPs of the icon's monitor, from the icon's centre.
        var centre = icon.PointToScreen(new Point(icon.ActualWidth / 2, icon.ActualHeight / 2));
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromPoint(new POINT { X = (int)centre.X, Y = (int)centre.Y }, 2), ref info);
        GetWindowRect(_bar, out var bar);
        double left = (centre.X - info.rcMonitor.Left) / _dpi, right = (info.rcMonitor.Right - centre.X) / _dpi;
        double away = (_top ? info.rcMonitor.Bottom - centre.Y : centre.Y - info.rcMonitor.Top) / _dpi;
        double barEdge = Math.Max(IconSize / 2, (_top ? bar.Bottom - centre.Y : centre.Y - bar.Top) / _dpi);

        double first = barEdge + Clear + IconSize / 2;
        int room = FanMath.Fitting(away - IconSize / 2 - Clear, first, Step, MostEntries);
        // One place is kept for the tip when there is one; what it says depends on how many had to stay behind.
        int shown = Math.Min(entries.Count, room);
        var last = tip(Math.Max(0, entries.Count - shown));
        if (last is not null)
        {
            shown = Math.Min(entries.Count, room - 1);
            last = tip(entries.Count - shown);
        }
        var all = entries.Take(shown).ToList();
        if (last is not null) all.Add(last);

        double bend = FanMath.At(first + Step * Math.Max(0, all.Count - 1)).Aside + IconSize / 2 + Clear;
        double label = LabelWidth + LabelGap + IconSize / 2 + Clear;
        _aside = right < bend && left > right ? -1 : 1;
        // Names go on the left, out of the bend's way, unless the icon is too near that edge.
        bool namesLeft = left >= label + (_aside < 0 ? bend : 0) || left > right;

        double leftSide = Math.Min(left, (namesLeft ? label : IconSize) + (_aside < 0 ? bend : 0) + 12);
        double rightSide = Math.Min(right, (namesLeft ? IconSize : label) + (_aside > 0 ? bend : 0) + 12);
        double height = Math.Min(away, first + Step * all.Count + LabelWidth * 0.25);
        const double below = IconSize; // the icon it grows from is under this window too
        _origin = new Point(leftSide, _top ? below : height);

        for (int i = 0; i < all.Count; i++)
        {
            var body = new Canvas();
            var blade = new Blade(all[i], body, first + Step * i);
            Fill(blade, namesLeft);
            body.RenderTransform = new TransformGroup { Children = { blade.Size, blade.Lean, blade.Place } };
            _canvas.Children.Add(body);
            _blades.Add(blade);
        }
        // The first entry is on top, so the rest come out from behind it.
        for (int i = 0; i < _blades.Count; i++) Panel.SetZIndex(_blades[i].Body, _blades.Count - i);

        Prepaint(true);
        int px = (int)Math.Round(IconSize * _dpi);
        var pictures = _blades.Where(b => b.Entry.Icon is not null).ToList();
        IconLoader.Load(pictures.Select(b => (Func<ImageSource?>)(() => b.Entry.Icon!(px))).ToList(), TimeSpan.FromMilliseconds(120),
            (i, icon) => pictures[i].Picture!.Source = icon);

        Move();
        double width = leftSide + rightSide;
        int x = (int)Math.Round(centre.X - leftSide * _dpi), y = (int)Math.Round(centre.Y - _origin.Y * _dpi);
        int w = (int)Math.Ceiling(width * _dpi), h = (int)Math.Ceiling((height + below) * _dpi);
        (Left, Top, Width, Height) = (x / _dpi, y / _dpi, width, height + below);
        Show();
        // Twice: arriving on a monitor with other scaling makes Windows resize it once in between.
        var hwnd = new WindowInteropHelper(this).Handle;
        for (int i = 0; i < 2; i++) SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // The entry's own centre, the middle of its icon, is at 0,0: it grows and leans about that.
    private void Fill(Blade blade, bool namesLeft)
    {
        var entry = blade.Entry;
        var name = new TextBlock { Text = entry.Label, FontSize = 12.5, MaxWidth = LabelWidth - 24, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "BarText");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { name } };
        if (entry.Marker is { } marker)
            row.Children.Insert(0, new Ellipse { Width = 6, Height = 6, Fill = marker, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        var label = new Surface { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(10, 5, 10, 6), ShadowReach = 5, Child = row };
        label.SetResourceReference(Border.BackgroundProperty, "FlyoutBackground");
        label.SetResourceReference(Border.BorderBrushProperty, "FlyoutEdge");
        label.Measure(new Size(LabelWidth, double.PositiveInfinity));
        double wide = label.DesiredSize.Width, tall = label.DesiredSize.Height;
        double x = namesLeft ? -IconSize / 2 - LabelGap - wide : IconSize / 2 + LabelGap;
        blade.Label = label;

        // One target from the name to the icon, so the cursor can't fall between them.
        var target = new Rectangle { Width = wide + LabelGap + IconSize, Height = Step, Fill = AlmostClear };
        Put(target, namesLeft ? x : -IconSize / 2, -Step / 2);
        Put(label, x, -tall / 2);

        if (entry.Glyph is { } glyph)
        {
            var disc = new Surface
            {
                Width = IconSize - 6, Height = IconSize - 6, CornerRadius = new CornerRadius((IconSize - 6) / 2), BorderThickness = new Thickness(1), ShadowReach = 5,
                Child = new TextBlock { Text = glyph, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            disc.SetResourceReference(Border.BackgroundProperty, "FlyoutBackground");
            disc.SetResourceReference(Border.BorderBrushProperty, "FlyoutEdge");
            ((TextBlock)disc.Child).SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            ((TextBlock)disc.Child).SetResourceReference(TextBlock.ForegroundProperty, "BarText");
            Put(disc, -(IconSize - 6) / 2, -(IconSize - 6) / 2);
        }
        else
        {
            blade.Picture = new Image { Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(blade.Picture, BitmapScalingMode.HighQuality);
            Put(blade.Picture, -IconSize / 2, -IconSize / 2);
        }

        AutomationProperties.SetName(blade.Body, entry.Label);
        AutomationProperties.SetName(name, entry.Label);
        blade.Body.MouseEnter += (_, _) => Moving(true);
        blade.Body.MouseLeave += (_, _) => { _pressed = null; Moving(true); };
        blade.Body.MouseLeftButtonDown += (_, e) => (_pressed, _pressedAt) = (blade, e.GetPosition(this));
        blade.Body.MouseLeftButtonUp += (_, _) => { if (_pressed == blade) Choose(blade); };
        blade.Body.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (entry.Menu is not { } menu) return;
            Fold();
            menu();
        };
        blade.Body.MouseMove += (_, e) => DragOut(blade, e);

        void Put(UIElement part, double left, double top)
        {
            Canvas.SetLeft(part, left);
            Canvas.SetTop(part, top);
            blade.Body.Children.Add(part);
        }
    }

    // ---- Moving ----

    private void Moving(bool on)
    {
        if (on == _moving || on && _closed) return;
        _moving = on;
        if (on)
        {
            _lastFrame = null;
            CompositionTarget.Rendering += OnFrame;
        }
        else CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>
    /// While they swing, names and icons are kept as finished pictures that only have to be moved: drawing twelve of them
    /// anew each time cost most of the frames. At rest they're drawn properly, which is sharper.
    /// </summary>
    private void Prepaint(bool on)
    {
        foreach (var part in _blades.SelectMany(b => b.Body.Children.OfType<FrameworkElement>()).Where(p => p is not Rectangle))
            part.CacheMode = on ? new BitmapCache(_dpi) { SnapsToDevicePixels = false } : null;
    }

    private static readonly bool Debug = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_MOTION") == "1";
    private bool _opening = true;
    private int _frames;

    private TimeSpan? _lastFrame;
    private int _framesBefore;

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_lastFrame == now) return; // Rendering can fire more than once per frame
        double ms = _lastFrame is { } last ? Math.Min((now - last).TotalMilliseconds, 50) : 16;
        _lastFrame = now;
        // Time starts with the second frame. Drawing the first, with every name and icon in it, can take long enough to miss
        // half of the opening.
        if (!_clock.IsRunning && ++_framesBefore >= 2) _clock.Restart();
        double ease = 1 - Math.Exp(-ms / 40);

        bool busy = false;
        foreach (var blade in _blades)
        {
            double aim = blade.Body.IsMouseOver && !_folding ? 1 : 0;
            if (Math.Abs(aim - blade.Hover) < 0.01) blade.Hover = aim;
            else
            {
                blade.Hover += (aim - blade.Hover) * ease;
                busy = true;
            }
        }
        bool moving = Move();
        _frames++;
        if (!moving && _opening && !_folding)
        {
            _opening = false;
            Prepaint(false);
            if (Debug) Log.Error($"[motion] fan of {_blades.Count} opened in {_clock.ElapsedMilliseconds} ms, {_frames} frames");
        }
        busy |= moving;
        if (busy) return;
        if (Debug && _folding) Log.Error($"[motion] fan closed in {_clock.ElapsedMilliseconds} ms, {_frames} frames");
        Moving(false);
        if (_folding) Close();
    }

    /// <summary>Puts every entry where it belongs at this moment. Returns whether there's more to come.</summary>
    private bool Move()
    {
        double time = Motion.Enabled ? _clock.Elapsed.TotalMilliseconds : double.MaxValue;
        bool busy = false;
        for (int i = 0; i < _blades.Count; i++)
        {
            var blade = _blades[i];
            double t = _folding ? time / CloseMs : (time - i * StaggerMs) / OpenMs;
            busy |= t < 1;
            double open = _folding ? FanMath.Fold(t) * _openedTo : FanMath.Unfold(t);
            bool stays = _folding && blade == _chosen; // the one picked swells and fades where it is, the rest go home
            var (aside, away, lean) = FanMath.At(blade.Along * (stays ? _openedTo : open));

            blade.Place.X = _origin.X + aside * _aside;
            blade.Place.Y = _origin.Y + away * (_top ? 1 : -1);
            blade.Lean.Angle = lean * _aside * (_top ? -1 : 1);
            double grown = Math.Clamp(open, 0, 1);
            double size = stays ? 1 + 0.35 * Math.Clamp(t, 0, 1) : 0.45 + 0.55 * grown;
            blade.Size.ScaleX = blade.Size.ScaleY = size * (1 + 0.07 * blade.Hover);
            blade.Body.Opacity = Math.Clamp(stays ? 1 - t : grown * 2.5, 0, 1);
            // Names come once there's room between the entries.
            blade.Label!.Opacity = stays ? 1 : Math.Clamp((grown - 0.55) / 0.35, 0, 1);
        }
        return busy;
    }

    private double _openedTo = 1;

    /// <summary>Swings the entries back into the icon, then closes.</summary>
    public void Fold()
    {
        if (IsFolding) return;
        // Closed before it was fully open: from as far as it got.
        _openedTo = Motion.Enabled ? Math.Clamp(FanMath.Unfold(_clock.Elapsed.TotalMilliseconds / OpenMs), 0, 1) : 1;
        _folding = true;
        FoldedAt = DateTime.UtcNow;
        _outside.Stop();
        if (Mouse.Captured == _canvas) Mouse.Capture(null);
        IsHitTestVisible = false;
        _frames = 0;
        Prepaint(true);
        _clock.Restart();
        Moving(true);
        Folding?.Invoke(this, EventArgs.Empty);
    }

    public DateTime FoldedAt { get; private set; }

    /// <summary>It has begun to close.</summary>
    public event EventHandler? Folding;

    private void Choose(Blade blade)
    {
        _pressed = null;
        _chosen = blade;
        Fold();
        blade.Entry.Open();
    }

    // ---- Dragging a file out ----

    private Blade? _pressed;
    private Point _pressedAt;

    private void DragOut(Blade blade, MouseEventArgs e)
    {
        if (_pressed != blade || e.LeftButton != MouseButtonState.Pressed || blade.Entry.DragPath is not { } path) return;
        var moved = e.GetPosition(this) - _pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = null;
        _dragging = true;
        try
        {
            DragDrop.DoDragDrop(blade.Body, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        finally
        {
            _dragging = false;
            Fold();
        }
    }

    // ---- Noticing a click somewhere else ----

    private void StartWatching()
    {
        // The mouse is captured, as a menu does, so a click on the bar closes the fan and does nothing more. That says
        // nothing about clicks in other apps while this one isn't in front, so the buttons are looked at as well.
        Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(_canvas, (_, _) => Fold());
        _canvas.PreviewMouseDown += (_, _) => { if (!_blades.Any(b => b.Body.IsMouseOver)) Fold(); };
        _canvas.LostMouseCapture += (_, _) => { if (!_dragging && Mouse.Captured is null) Fold(); };
        _outside.Tick += (_, _) =>
        {
            if (_dragging || !_letGo) { _letGo = !AnyButton(); return; }
            if (AnyButton() && !_blades.Any(b => b.Body.IsMouseOver)) Fold();
        };
        _outside.Start();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (!IsFolding) Mouse.Capture(_canvas, CaptureMode.SubTree); });
    }

    private bool _letGo; // the press that opened it has ended

    private static bool AnyButton() => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    private const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
