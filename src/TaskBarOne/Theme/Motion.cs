using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TaskBarOne.Settings;
using TaskBarOne.Tasks;

namespace TaskBarOne.Theme;

/// <summary>
/// The app's few movements, in one place so they all feel alike: pressed things give and spring back, pop-ups rise from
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

    private const double PressedSize = 0.86;

    private static void Press(FrameworkElement part, bool down)
    {
        if (!Enabled) return;
        if (part.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            part.RenderTransformOrigin = new Point(0.5, 0.5);
            part.RenderTransform = scale = new ScaleTransform();
        }
        Smooth(part, true);
        var move = down
            ? new DoubleAnimation(PressedSize, Ms(90)) { EasingFunction = new QuadraticEase() }
            : new DoubleAnimation(1, Ms(320)) { EasingFunction = new BackEase { Amplitude = 0.9 } };
        // Back at rest, icons are drawn pixel for pixel again. A new press replaces this one before it gets there.
        if (!down) move.Completed += (_, _) => { if (scale.ScaleX == 1) Smooth(part, false); };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, move);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, move);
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
    public static void Rise(FrameworkElement body, double distance = 10)
    {
        body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(110)));
        if (!Enabled) return;
        var shift = new TranslateTransform();
        body.RenderTransform = shift;
        double from = AppSettings.Current.Position == PositionOption.Top ? -distance : distance;
        var move = new DoubleAnimation(from, 0, Ms(220)) { EasingFunction = new QuinticEase() };
        // Without a transform at the end, text is as sharp as it would be without the movement.
        move.Completed += (_, _) => { if (body.RenderTransform == shift) body.RenderTransform = Transform.Identity; };
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }

    public static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(ms));
}
