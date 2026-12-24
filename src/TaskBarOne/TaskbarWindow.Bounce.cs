using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TaskBarOne.Tasks;

namespace TaskBarOne;

/// <summary>What icons do on their own: bounce while an app is starting, and nod when one wants attention.</summary>
public partial class TaskbarWindow
{
    private const int MostBounces = 6; // after that the pulsing marker is enough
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
        };
        Closed += (_, _) =>
        {
            foreach (var item in _barItems.Items) item.PropertyChanged -= OnIconChanged;
        };
    }

    private void OnIconChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not BarItem item) return;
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

    private void Bounce(BarItem item, int count)
    {
        if (!Theme.Motion.Enabled || count == 0 && _bouncing.Contains(item)) return;
        if (Moves(item) is not var (hop, _, container)) return;
        _bouncing.Add(item);

        // Each a little lower than the last, landing with a small rebound.
        double up = BounceHeight * Math.Pow(0.86, count) * (IsTop ? 1 : -1);
        var bounce = Frames(620, (0, 0, null), (up, 210, new QuadraticEase { EasingMode = EasingMode.EaseOut }), (0, 420, new QuadraticEase { EasingMode = EasingMode.EaseIn }),
            (up * 0.16, 495, new QuadraticEase { EasingMode = EasingMode.EaseOut }), (0, 570, new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        SmoothIcon(container, true);
        bounce.Completed += (_, _) =>
        {
            if (item.IsLaunching && !item.IsLeaving && count + 1 < MostBounces)
            {
                Bounce(item, count + 1);
                return;
            }
            // It keeps its place in the list while it's still starting, so the next change doesn't set it off again.
            if (!item.IsLaunching) _bouncing.Remove(item);
            else item.PropertyChanged += Done;
            SmoothIcon(container, false);
        };
        hop.BeginAnimation(TranslateTransform.YProperty, bounce);

        void Done(object? sender, PropertyChangedEventArgs e)
        {
            if (item.IsLaunching) return;
            item.PropertyChanged -= Done;
            _bouncing.Remove(item);
        }
    }

    /// <summary>A small hop and a wag, once.</summary>
    private void Nod(BarItem item)
    {
        if (!Theme.Motion.Enabled || _bouncing.Contains(item) || Moves(item) is not var (hop, wag, container)) return;
        var sine = new SineEase { EasingMode = EasingMode.EaseInOut };
        SmoothIcon(container, true);
        var turn = Frames(900, (0, 0, null), (-9, 130, sine), (8, 290, sine), (-6, 440, sine), (4, 590, sine), (-2, 740, sine), (0, 900, sine));
        turn.Completed += (_, _) => SmoothIcon(container, false);
        wag.BeginAnimation(RotateTransform.AngleProperty, turn);
        double up = BounceHeight * 0.45 * (IsTop ? 1 : -1);
        hop.BeginAnimation(TranslateTransform.YProperty, Frames(900, (0, 0, null), (up, 180, new QuadraticEase { EasingMode = EasingMode.EaseOut }), (up, 560, null), (0, 780, new QuadraticEase { EasingMode = EasingMode.EaseIn })));
    }

    private (TranslateTransform Hop, RotateTransform Wag, FrameworkElement Container)? Moves(BarItem item)
    {
        if (Container(item) is not ContentPresenter container || container.ContentTemplate?.FindName("JumpBox", container) is not FrameworkElement box) return null;
        if (box.RenderTransform is not TransformGroup { IsFrozen: false } moves)
        {
            box.RenderTransformOrigin = new Point(0.5, IsTop ? 0.2 : 0.8);
            box.RenderTransform = moves = new TransformGroup { Children = { new RotateTransform(), new TranslateTransform() } };
        }
        return ((TranslateTransform)moves.Children[1], (RotateTransform)moves.Children[0], container);
    }

    private static DoubleAnimationUsingKeyFrames Frames(double length, params (double Value, double At, IEasingFunction? Ease)[] frames)
    {
        var all = new DoubleAnimationUsingKeyFrames { Duration = Theme.Motion.Ms(length), FillBehavior = FillBehavior.Stop };
        foreach (var (value, at, ease) in frames)
            all.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at)), ease));
        return all;
    }
}
