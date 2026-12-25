using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TaskBarOne.Tasks;

namespace TaskBarOne;

/// <summary>
/// Dragging icons: the icon follows the cursor and the others slide out of its way. Held for a moment over the middle of
/// another app, the two become a group. The order is saved when it's let go.
/// </summary>
public partial class TaskbarWindow
{
    private static readonly TimeSpan GroupAfter = TimeSpan.FromMilliseconds(320);

    private Drag? _drag;
    private readonly DispatcherTimer _groupDelay = new() { Interval = GroupAfter };

    private sealed class Drag(BarItem item, double grip)
    {
        public readonly BarItem Item = item;
        public readonly double Grip = grip; // where on the icon it was taken hold of
        public BarItem? Over;               // the icon under the cursor's middle, about to make a group
        public double X;                    // the cursor, along the row
        public double Drawn;                // where the icon is, a hair behind the cursor
    }

    // Still a click until it moves a little.
    private void Task_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragStart is not { } start || _drag is not null
            || ItemOf(sender) is not { IsLeaving: false } item || Container(item) is not { } container)
            return;

        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragStart = null;
        double drawn = PlaceOf(container) + SlideNow(container);
        _drag = new Drag(item, e.GetPosition(TaskList).X - delta.X / _appliedScale - drawn) { Drawn = drawn, X = e.GetPosition(TaskList).X };
        _dragging = true;
        // The row takes the mouse, not the icon: an icon that changes places leaves the window for a moment, and would
        // lose it. The button losing it also means that letting go isn't a click.
        if (!Mouse.Capture(TaskList))
        {
            EndDrag(false);
            return;
        }
        Panel.SetZIndex(container, 1);
        SlideOf(container, SlideNow(container));
        SmoothIcon(container, true);
        Theme.Frames.Start(OnDragFrame);
    }

    private void TaskList_MouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is { } drag) drag.X = e.GetPosition(TaskList).X; // a mouse reports more often, and less evenly, than the screen shows
    }

    private void TaskList_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag is null) return;
        e.Handled = true;
        EndDrag(true);
    }

    private void TaskList_LostCapture(object sender, MouseEventArgs e)
    {
        if (_drag is not null && Mouse.Captured != TaskList) EndDrag(false);
    }

    private void InitDrag()
    {
        _groupDelay.Tick += (_, _) =>
        {
            _groupDelay.Stop();
            if (_drag?.Over is { } over) over.IsDropTarget = true;
        };
        Closed += (_, _) =>
        {
            _groupDelay.Stop();
            Theme.Frames.Stop(OnDragFrame);
            _drag = null;
        };
    }

    private void OnDragFrame(double ms)
    {
        if (_drag is not { } drag)
        {
            Theme.Frames.Stop(OnDragFrame);
            return;
        }
        double x = drag.X;

        BarItem? over = null;
        if (IconAcross(x) is var (item, into) && item != drag.Item)
        {
            bool fromLeft = TaskList.Items.IndexOf(drag.Item) < TaskList.Items.IndexOf(item);
            switch (BarOrder.Over(into, fromLeft, CanGroup(drag.Item, item)))
            {
                case DragAct.Swap: ChangePlaces(drag.Item, item, fromLeft); break;
                case DragAct.Group: over = item; break;
            }
        }
        if (over != drag.Over)
        {
            if (drag.Over is not null) drag.Over.IsDropTarget = false;
            drag.Over = over;
            _groupDelay.Stop();
            if (over is not null) _groupDelay.Start();
        }

        // Catches up with the cursor within a few frames, which also hides the small distance it took to become a drag.
        drag.Drawn += (x - drag.Grip - drag.Drawn) * (1 - Math.Exp(-ms / 22));
        if (Container(drag.Item) is { } dragged) SlideOf(dragged, drag.Drawn - PlaceOf(dragged));
    }

    // An app onto an app, or into a group; a group stays whole and gaps stay gaps.
    private static bool CanGroup(BarItem dragged, BarItem onto) => !dragged.IsFolder && !dragged.IsGap && !onto.IsGap;

    private void ChangePlaces(BarItem dragged, BarItem with, bool fromLeft)
    {
        // Where everything is drawn now, so it can slide from there to wherever it ends up.
        var before = new Dictionary<BarItem, double>();
        foreach (BarItem item in TaskList.Items)
            if (item != dragged && Container(item) is { } c) before[item] = PlaceOf(c) + SlideNow(c);

        var items = _barItems.Present.ToList();
        int at = items.IndexOf(with) + (fromLeft ? 1 : 0);
        _taskGroups.Move(dragged.Groups, at < items.Count ? items[at].Groups[0] : null);
        TaskList.UpdateLayout();

        foreach (var (item, was) in before)
        {
            if (Container(item) is not { } c) continue;
            double from = was - PlaceOf(c);
            if (Math.Abs(from) > 0.5) SlideHome(c, from);
        }
        if (Container(dragged) is { } container) Panel.SetZIndex(container, 1);
    }

    private void EndDrag(bool drop)
    {
        if (_drag is not { } drag) return;
        _drag = null;
        Theme.Frames.Stop(OnDragFrame);
        _groupDelay.Stop();
        if (Mouse.Captured == TaskList) Mouse.Capture(null);

        bool group = drop && drag.Over is { IsDropTarget: true };
        if (drag.Over is not null) drag.Over.IsDropTarget = false;
        if (Container(drag.Item) is { } container)
        {
            Panel.SetZIndex(container, 0);
            SlideHome(container, group ? 0 : SlideNow(container));
        }
        if (group) _taskGroups.PutTogether(drag.Item.Group, drag.Over!.Group);
        else _taskGroups.SaveOrder();

        _dragging = false;
        RestartHideTimer();
    }

    // ---- Where the icons are ----

    private FrameworkElement? Container(BarItem item) => TaskList.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;

    // Its place in the row, whatever slide or magnification is on top of it.
    private static double PlaceOf(FrameworkElement container) => VisualTreeHelper.GetOffset(container).X;

    /// <summary>The icon whose place is under a point along the row, and how far across it that is; past an end, the last one there.</summary>
    private (BarItem Item, double Into)? IconAcross(double x)
    {
        (BarItem, double)? last = null;
        foreach (var item in _barItems.Present)
        {
            if (Container(item) is not { ActualWidth: > 0 } c) continue;
            double into = (x - PlaceOf(c)) / c.ActualWidth;
            if (last is null && into < 0) return (item, 0);
            if (into is >= 0 and < 1) return (item, into);
            last = (item, 1);
        }
        return last;
    }

    // ---- Sliding: on the button, since the row's own shifts belong to magnification ----

    private static TranslateTransform? Slide(FrameworkElement container)
    {
        if ((container as ContentPresenter)?.ContentTemplate?.FindName("Btn", container) is not FrameworkElement button) return null;
        if (button.RenderTransform is not TranslateTransform { IsFrozen: false } slide) button.RenderTransform = slide = new TranslateTransform();
        return slide;
    }

    private static double SlideNow(FrameworkElement container) => Slide(container)?.X ?? 0;

    private static void SlideOf(FrameworkElement container, double x)
    {
        if (Slide(container) is not { } slide) return;
        Theme.Motion.Halt(slide, TranslateTransform.XProperty);
        slide.X = x;
    }

    private void SlideHome(FrameworkElement container, double from)
    {
        if (Slide(container) is not { } slide) return;
        // Icons between whole pixels tremble when they're drawn pixel for pixel.
        SmoothIcon(container, true);
        Theme.Motion.To(slide, TranslateTransform.XProperty, 0, 260, from: from, done: () => SmoothIcon(container, false));
    }

    private void SmoothIcon(FrameworkElement container, bool on)
    {
        if (!on && _magnifying) return; // it puts them back itself
        if ((container as ContentPresenter)?.ContentTemplate?.FindName("IconBox", container) is FrameworkElement icon)
            SetIconScaling(icon, on ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
    }
}
