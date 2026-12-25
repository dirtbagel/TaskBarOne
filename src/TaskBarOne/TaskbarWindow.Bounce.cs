using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TaskBarOne.Tasks;

namespace TaskBarOne;

/// <summary>What icons do on their own: bounce while an app is starting, and nod when one wants attention.</summary>
public partial class TaskbarWindow
{
    private const int MostBounces = 3; // after that the pulsing marker is enough
    private readonly HashSet<BarItem> _bouncing = [];
    private readonly Dictionary<BarItem, DateTime> _nodded = [];

    private void InitBounce()
    {
        foreach (var item in _barItems.Items) item.PropertyChanged += OnIconChanged;
        _barItems.Items.CollectionChanged += (_, e) =>
        {
            // An icon that only changed places is in both lists, and ends up heard once.
            foreach (BarItem item in e.OldItems ?? Array.Empty<BarItem>()) item.PropertyChanged -= OnIconChanged;
            foreach (BarItem item in e.NewItems ?? Array.Empty<BarItem>()) item.PropertyChanged += OnIconChanged;
            RowMoves();
        };
        _rowSettled.Tick += (_, _) =>
        {
            _rowSettled.Stop();
            // Other icons are near the cursor now, though it hasn't moved.
            _swellRests = false;
            if (_magnifying) Theme.Frames.Start(OnMagnifyFrame);
            foreach (var item in _barItems.Items) if (Container(item) is { } c) SmoothIcon(c, false);
        };
        Closed += (_, _) =>
        {
            _rowSettled.Stop();
            foreach (var item in _barItems.Items) item.PropertyChanged -= OnIconChanged;
        };
    }

    private readonly System.Windows.Threading.DispatcherTimer _rowSettled = new() { Interval = TimeSpan.FromMilliseconds(280) };

    // An icon grows in or shrinks away, and its neighbours glide along. Drawn pixel for pixel they'd go in whole-pixel steps.
    private void RowMoves()
    {
        if (!Theme.Motion.Enabled) return;
        Theme.Frames.Keep(280);
        _rowSettled.Stop();
        _rowSettled.Start();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (!_rowSettled.IsEnabled) return;
            foreach (var item in _barItems.Items) if (Container(item) is { } c) SmoothIcon(c, true);
        });
    }

    private void OnIconChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not BarItem item) return;
        if (e.PropertyName == nameof(BarItem.IsLeaving)) RowMoves();
        else Theme.Frames.Keep(220); // its marker and tile may be changing
        if (item.IsLaunching) Bounce(item, 0);
        if (item.IsActive) _nodded.Remove(item);
        else if (item.IsFlashing)
        {
            // Flashing blinks on and off: one alert, one nod. An app quiet for a while starts a new alert.
            var now = DateTime.Now;
            bool fresh = !_nodded.TryGetValue(item, out var last) || now - last > FlashForgotten;
            _nodded[item] = now;
            if (fresh) Nod(item);
        }
    }

    /// <summary>Opens another window of the app, with a hop to say the click arrived.</summary>
    private void StartNew(BarItem item)
    {
        bool open = item.IsRunning;
        item.Launch();
        if (open) Bounce(item, 0); // one that wasn't open bounces by itself until it is
    }

    // As far as an icon can go without touching the edge of the bar.
    private static double BounceHeight => Math.Min(12, (ContentHeight - Settings.AppSettings.Current.IconMetrics.Icon) / 2 - 1);

    private const double HopMs = 640;

    private void Bounce(BarItem item, int count)
    {
        if (!Theme.Motion.Enabled || count == 0 && _bouncing.Contains(item)) return;
        _bouncing.Add(item);
        // Each a little lower than the last. The next starts from rest, as this one ends.
        bool hops = Hop(item, Math.Pow(0.7, count), HopMs, () =>
        {
            if (item.IsLaunching && !item.IsLeaving && count + 1 < MostBounces) Bounce(item, count + 1);
            // It keeps its place in the list while it's still starting, so the next change doesn't set it off again.
            else if (item.IsLaunching) item.PropertyChanged += Done;
            else _bouncing.Remove(item);
        });
        if (!hops) _bouncing.Remove(item);

        void Done(object? sender, PropertyChangedEventArgs e)
        {
            if (item.IsLaunching) return;
            item.PropertyChanged -= Done;
            _bouncing.Remove(item);
        }
    }

    /// <summary>Two soft hops, the second smaller.</summary>
    private void Nod(BarItem item)
    {
        if (Theme.Motion.Enabled && !_bouncing.Contains(item)) Hop(item, 0.7, 480, () => Hop(item, 0.35, 420, null));
    }

    /// <summary>Up and down once, at rest at both ends. False when the icon isn't on screen.</summary>
    private bool Hop(BarItem item, double height, double ms, Action? then)
    {
        if (Container(item) is not ContentPresenter container || container.ContentTemplate?.FindName("JumpBox", container) is not FrameworkElement box) return false;
        if (box.RenderTransform is not TranslateTransform { IsFrozen: false } hop) box.RenderTransform = hop = new TranslateTransform();
        double up = BounceHeight * height * (IsTop ? 1 : -1);
        SmoothIcon(container, true);
        Theme.Motion.To(hop, TranslateTransform.YProperty, up, ms, Theme.Curves.Hop, from: 0, done: () =>
        {
            hop.Y = 0;
            if (then is null) SmoothIcon(container, false);
            else then();
            if (then is not null && !Theme.Motion.Moving(hop)) SmoothIcon(container, false);
        });
        return true;
    }
}
