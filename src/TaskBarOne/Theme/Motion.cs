using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TaskBarOne.Settings;
using TaskBarOne.Tasks;

namespace TaskBarOne.Theme;

/// <summary>
/// The app's few movements, in one place so they all feel alike: pressed things give a little, pop-ups rise from
/// the bar. All of it is off when Windows' "Animation effects" is off.
/// </summary>
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    // ---- Springs: set on what should give when the button around it is pressed ----

    public static readonly DependencyProperty SpringsProperty = DependencyProperty.RegisterAttached(
        "Springs", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnSpringsChanged));

    public static void SetSprings(DependencyObject element, bool value) => element.SetValue(SpringsProperty, value);
    public static bool GetSprings(DependencyObject element) => (bool)element.GetValue(SpringsProperty);

    private static void OnSpringsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement part || e.NewValue is not true) return;
        bool hooked = false;
        part.Loaded += (_, _) =>
        {
            if (hooked) return;
            DependencyObject? up = part;
            while (up is not null and not ButtonBase) up = VisualTreeHelper.GetParent(up);
            if (up is not ButtonBase button) return;
            hooked = true;
            bool down = false;
            button.PreviewMouseLeftButtonDown += (_, _) => { down = true; Press(part, true); };
            // Every way a press can end: let go, dragged off, or the mouse taken by a drag or a menu.
            void Release() { if (down) { down = false; Press(part, false); } }
            button.PreviewMouseLeftButtonUp += (_, _) => Release();
            button.MouseLeave += (_, _) => Release();
            button.LostMouseCapture += (_, _) => Release();
        };
    }

    private const double PressedSize = 0.92;

    private static void Press(FrameworkElement part, bool down)
    {
        if (!Enabled) return;
        if (part.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            part.RenderTransformOrigin = new Point(0.5, 0.5);
            part.RenderTransform = scale = new ScaleTransform();
        }
        Smooth(part, true);
        double size = down ? PressedSize : 1;
        To(scale, ScaleTransform.ScaleXProperty, size, down ? 100 : 220);
        // Back at rest, icons are drawn pixel for pixel again.
        To(scale, ScaleTransform.ScaleYProperty, size, down ? 100 : 220, done: () => { if (!down) Smooth(part, false); });
    }

    // Icons rest on whole pixels, which would tremble while they change size, so they're drawn smoothly meanwhile.
    private static void Smooth(DependencyObject part, bool on)
    {
        if (part is StartMark mark) mark.Moving = on;
        if (part is FrameworkElement { Name: "IconBox" }) RenderOptions.SetBitmapScalingMode(part, on ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) Smooth(VisualTreeHelper.GetChild(part, i), on);
    }

    // ---- Rises: set on the body of a menu or pop-up ----

    public static readonly DependencyProperty RisesProperty = DependencyProperty.RegisterAttached(
        "Rises", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnRisesChanged));

    public static void SetRises(DependencyObject element, bool value) => element.SetValue(RisesProperty, value);
    public static bool GetRises(DependencyObject element) => (bool)element.GetValue(RisesProperty);

    private static void OnRisesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement body && e.NewValue is true)
            body.IsVisibleChanged += (_, _) => { if (body.IsVisible) Rise(body); };
    }

    /// <summary>Fades in while moving the last few pixels away from the bar.</summary>
    public static void Rise(FrameworkElement body, double distance = 8)
    {
        To(body, UIElement.OpacityProperty, 1, 140, from: 0);
        if (!Enabled) return;
        var shift = new TranslateTransform();
        body.RenderTransform = shift;
        double from = AppSettings.Current.Position == PositionOption.Top ? -distance : distance;
        // Without a transform at the end, text is as sharp as it would be without the movement.
        To(shift, TranslateTransform.YProperty, 0, 200, from: from, done: () => { if (body.RenderTransform == shift) body.RenderTransform = Transform.Identity; });
    }

    // ---- Moving one value ----

    private sealed class Move(DependencyObject target, DependencyProperty property)
    {
        public readonly DependencyObject Target = target;
        public readonly DependencyProperty Property = property;
        public double From, To, Ms, At;
        public Func<double, double> Curve = Curves.Out;
        public Action? Done;
    }

    private static readonly List<Move> Moves = [];

    /// <summary>
    /// Moves a value to another, from where it is now, on the screen's own beat. A new move takes over from one that's still
    /// going, whose <paramref name="done"/> then never comes. With animations off it's there at once.
    /// </summary>
    public static void To(DependencyObject target, DependencyProperty property, double to, double ms, Func<double, double>? curve = null, double? from = null, Action? done = null)
    {
        Moves.RemoveAll(m => m.Target == target && m.Property == property);
        double start = from ?? (double)target.GetValue(property);
        if (double.IsNaN(start)) start = 0; // a width never set
        if (!Enabled || ms <= 0 || start == to)
        {
            target.SetValue(property, to);
            done?.Invoke();
            return;
        }
        target.SetValue(property, start);
        Moves.Add(new Move(target, property) { From = start, To = to, Ms = ms, Curve = curve ?? Curves.Out, Done = done });
        Frames.Start(Step);
    }

    /// <summary>Leaves a value where it is.</summary>
    public static void Halt(DependencyObject target, DependencyProperty property) => Moves.RemoveAll(m => m.Target == target && m.Property == property);

    public static bool Moving(DependencyObject target) => Moves.Any(m => m.Target == target);

    private static void Step(double ms)
    {
        foreach (var m in Moves.ToArray())
        {
            if (!Moves.Contains(m)) continue; // another one's end has ended it
            m.At += ms;
            bool arrived = m.At >= m.Ms;
            m.Target.SetValue(m.Property, arrived ? m.To : m.From + (m.To - m.From) * m.Curve(m.At / m.Ms));
            if (!arrived) continue;
            Moves.Remove(m);
            m.Done?.Invoke();
        }
        if (Moves.Count == 0) Frames.Stop(Step);
    }

    public static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(ms));
}
