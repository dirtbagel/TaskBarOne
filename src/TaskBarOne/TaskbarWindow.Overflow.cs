using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using TaskBarOne.Settings;
using TaskBarOne.Tasks;

namespace TaskBarOne;

/// <summary>
/// More apps than fit: the last ones move behind a "…" button at the end of the row, which lists them by name. They used
/// to run off the screen or under the clock.
/// </summary>
public partial class TaskbarWindow
{
    private void InitOverflow()
    {
        // Losing an app that was tucked away changes no size, so nothing else would notice there's room again.
        NotifyCollectionChangedEventHandler onItems = (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, TuckApps);
        _barItems.Items.CollectionChanged += onItems;
        Closed += (_, _) => _barItems.Items.CollectionChanged -= onItems;
    }

    private void TuckApps()
    {
        double room = LayoutGrid.ActualWidth - StatusPill.ActualWidth - StatusPill.Margin.Left;
        if (LayoutGrid.ActualWidth == 0 || TaskPill.ActualWidth == 0) return;

        double tile = AppSettings.Current.IconMetrics.Tile + 4; // with the space the button keeps either side
        double gap = (double)FindResource("GapWidth") + 4;
        // Everything in the row that isn't an app: Start, widgets, stacks and the padding. Added up, not taken from the row's
        // own width: a row too long for the bar is cut to fit, and that shorter width made it look as if there were room for
        // one more. So one more was shown, then taken away again, over and over, which kept the bar busy and filled memory.
        double others = TaskArea.Margin.Left + TaskArea.Margin.Right + TaskPill.BorderThickness.Left + TaskPill.BorderThickness.Right + (IsDock ? 4 : 0)
                        + TaskArea.Children.Cast<UIElement>().Where(c => c != TaskList && c != OverflowButton).Sum(c => c.DesiredSize.Width);
        var present = _barItems.Present;
        int fit = OverflowMath.Fitting(room - others - 4, present.Select(i => i.IsGap ? gap : tile).ToList(), tile);

        for (int i = 0; i < present.Count; i++) present[i].IsTucked = i >= fit;
        var tucked = present.Skip(fit).Where(i => !i.IsGap).ToList();
        OverflowButton.Visibility = tucked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (tucked.Count == 0) OverflowFlyout.IsOpen = false;
        if (OverflowList.ItemsSource is not List<BarItem> shown || !shown.SequenceEqual(tucked)) OverflowList.ItemsSource = tucked;
    }

    // The open pop-up shuts on the press that would also reopen it, so that press is told apart, as for the hidden icons.
    private bool _overflowPressed;

    private void Overflow_Press(object sender, MouseButtonEventArgs e) => _overflowPressed = true;

    private void Overflow_Click(object sender, RoutedEventArgs e)
    {
        if (_overflowPressed) OverflowFlyout.IsOpen = !OverflowFlyout.IsOpen;
        _overflowPressed = false;
    }

    private void OverflowItem_Press(object sender, MouseButtonEventArgs e) => ItemOf(sender)?.NotePress();

    private void OverflowItem_Click(object sender, RoutedEventArgs e)
    {
        OverflowFlyout.IsOpen = false;
        if (ItemOf(sender) is not { } item) return;
        if (item.IsFolder)
        {
            ToggleGroupFan(OverflowButton, item);
            return;
        }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) item.Launch();
        else item.Activate();
    }

    private void OverflowFlyout_Closed(object? sender, EventArgs e) => RestartHideTimer();
}
