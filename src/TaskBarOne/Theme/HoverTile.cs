using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TaskBarOne.Theme;

/// <summary>
/// The rounded tile behind what isn't a button: tray icons, previews, widgets, files. It lights up, lets go and answers a
/// press exactly as the buttons do.
/// </summary>
public class HoverTile : Border
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(HoverTile), new PropertyMetadata(null, (d, _) => ((HoverTile)d).Paint()));

    private static readonly DependencyProperty LitProperty = DependencyProperty.Register(
        "Lit", typeof(double), typeof(HoverTile), new PropertyMetadata(0.0, (d, _) => ((HoverTile)d).Paint()));

    /// <summary>What it lights up in.</summary>
    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>Whether a click does something, so that a press shows.</summary>
    public bool Presses { get; set; } = true;

    public HoverTile()
    {
        SetResourceReference(FillProperty, "HoverFill");
        Paint();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Motion.To(this, LitProperty, 1, 90, t => t);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Press(false);
        Motion.To(this, LitProperty, 0, 220, t => t);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        // A button inside answers for itself.
        if (Presses && !OnButton(e.OriginalSource as DependencyObject)) Press(true);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        Press(false);
    }

    private void Press(bool down) => SetResourceReference(FillProperty, down ? "PressFill" : "HoverFill");

    private bool OnButton(DependencyObject? part)
    {
        for (; part is not null && part != this; part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part))
            if (part is ButtonBase) return true;
        return false;
    }

    // Transparent rather than nothing at rest, or the mouse would go through it.
    private void Paint()
    {
        double lit = (double)GetValue(LitProperty);
        if (lit <= 0 || Fill is not { } fill)
        {
            Background = Brushes.Transparent;
            return;
        }
        if (lit < 1)
        {
            fill = fill.Clone();
            fill.Opacity *= lit;
            fill.Freeze();
        }
        Background = fill;
    }
}
