using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TaskBarOne.Pins;

namespace TaskBarOne;

/// <summary>Where pop-ups and menus open: all centred over what they belong to, and all as far from the bar.</summary>
public partial class TaskbarWindow
{
    /// <summary>
    /// Sizes here are in device pixels. The room for the shadow around a pop-up is what keeps it off the bar, so it's the
    /// bar's own edge it's set against: some of what opens one, such as a widget, is less tall than the bar.
    /// </summary>
    private CustomPopupPlacementCallback Centred(Func<UIElement?> target) => (popup, on, _) =>
    {
        double inset = 0;
        if (target() is FrameworkElement icon && icon.IsVisible && PresentationSource.FromVisual(icon) is not null)
        {
            UIElement pill = StatusPill.IsAncestorOf(icon) ? StatusPill : TaskPill;
            if (pill.IsAncestorOf(icon))
            {
                double edge = pill.PointToScreen(new Point(0, IsTop ? pill.RenderSize.Height : 0)).Y;
                double own = icon.PointToScreen(new Point(0, IsTop ? icon.ActualHeight : 0)).Y;
                inset = Math.Max(0, IsTop ? edge - own : own - edge);
            }
        }
        // Whole pixels: half a pixel off, every glyph and icon in the pop-up comes out smeared.
        double x = Math.Round((on.Width - popup.Width) / 2), y = Math.Round(IsTop ? on.Height + inset : -popup.Height - inset);
        // WPF keeps it on screen near the corners.
        return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)];
    };

    private void InitPopups()
    {
        foreach (var popup in new[] { WidgetFlyout, StackFlyout, OverflowFlyout, VolumeFlyout, TrayFlyout })
        {
            popup.Placement = PlacementMode.Custom;
            popup.CustomPopupPlacementCallback = Centred(() => popup.PlacementTarget);
        }
        OverflowFlyout.PlacementTarget = OverflowButton;
    }

    /// <summary>An icon beside a line of a menu: drawn for that size where there's one to ask, or else shrunk with care.</summary>
    private Image MenuIcon(ImageSource? icon, PinnedApp? pin = null)
    {
        var image = new Image { Width = 16, Height = 16, Source = pin?.IconAt((int)Math.Round(16 * VisualTreeHelper.GetDpi(this).DpiScaleX)) ?? icon };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}
