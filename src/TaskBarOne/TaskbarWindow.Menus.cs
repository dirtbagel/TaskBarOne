using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTasks;
using TaskBarOne.Pins;
using TaskBarOne.Status;
using TaskBarOne.Tasks;
using TaskBarOne.WindowMotion;

namespace TaskBarOne;

/// <summary>The menus of what's on the bar: apps, app groups, dividers and spacers.</summary>
public partial class TaskbarWindow
{
    private void Task_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || ItemOf(sender) is not { } item) return;
        e.Handled = true;
        if (item.IsGap) ShowGapMenu(item, button);
        else if (item.IsFolder) ShowGroupMenu(item, button);
        else ShowAppMenu(item, button);
    }

    private ContextMenu NewMenu(FrameworkElement icon)
    {
        HidePreviews();
        var menu = _openMenu = new ContextMenu { PlacementTarget = icon, Placement = IsTop ? PlacementMode.Bottom : PlacementMode.Top };
        menu.Closed += (_, _) => RestartHideTimer();
        return menu;
    }

    private static MenuItem Entry(string header, Action click, bool isChecked = false)
    {
        var entry = new MenuItem { Header = MenuText(header), IsChecked = isChecked };
        entry.Click += (_, _) => click();
        return entry;
    }

    // Built on demand so it always lists the app's current windows.
    private void ShowAppMenu(BarItem item, FrameworkElement icon)
    {
        var group = item.Group;
        var windows = item.Windows;
        var menu = NewMenu(icon);

        // What the app itself offers: a private window, a new message…
        var actions = Shell.JumpList.Actions(group.AppId);
        foreach (var action in actions)
        {
            var entry = new MenuItem { Header = MenuText(action.Name), ToolTip = action.Description.Length > 0 ? action.Description : null };
            entry.Click += (_, _) => action.Run();
            menu.Items.Add(entry);
        }
        if (actions.Count > 0) menu.Items.Add(new Separator());

        // Jump list: the app's recent files, as on the stock taskbar.
        int iconPixels = (int)Math.Round(16 * VisualTreeHelper.GetDpi(this).DpiScaleX); // drawn at exactly this many
        var recent = Shell.ShellInterop.GetRecentItems(group.AppId, 8);
        if (recent.Count > 0)
        {
            menu.Items.Add(new MenuItem { Header = "Recent", IsEnabled = false });
            foreach (var (name, path) in recent)
            {
                var entry = new MenuItem
                {
                    Header = MenuText(name),
                    ToolTip = path,
                    Icon = new Image { Source = Shell.ShellInterop.GetIcon(path, iconPixels), Width = 16, Height = 16 },
                };
                entry.Click += (_, _) => ShellHelper.StartProcess(path, "", "open", "");
                menu.Items.Add(entry);
            }
            menu.Items.Add(new Separator());
        }

        if (windows.Count > 1)
        {
            foreach (var window in windows)
            {
                var entry = new MenuItem { Header = MenuText(window.Title), IsChecked = window.State == ApplicationWindow.WindowState.Active };
                entry.Click += (_, _) => WindowSwitch.To(window);
                menu.Items.Add(entry);
            }
            menu.Items.Add(new Separator());
        }

        if (VolumeRow(windows) is { } volume)
        {
            menu.Items.Add(volume);
            menu.Items.Add(new Separator());
        }

        var launch = new MenuItem { Header = MenuText(group.AppName), Icon = new Image { Source = group.Icon, Width = 16, Height = 16 } };
        launch.Click += (_, _) => item.Launch();
        menu.Items.Add(launch);

        var pin = new MenuItem { Header = group.IsPinned ? "Unpin from taskbar" : "Pin to taskbar" };
        pin.Click += (_, _) =>
        {
            if (group.IsPinned) _taskGroups.Unpin(group);
            else _taskGroups.Pin(group);
        };
        menu.Items.Add(pin);
        if (GroupEntry(group) is { } grouping) menu.Items.Add(grouping);

        if (windows.Count > 0)
        {
            menu.Items.Add(new Separator());
            var close = new MenuItem { Header = windows.Count > 1 ? "Close all windows" : "Close window" };
            close.Click += (_, _) => item.CloseAll();
            menu.Items.Add(close);
        }

        menu.IsOpen = true;
    }

    // ---- App groups ----

    /// <summary>"Group with" and what there is to group with; for an app in a group, the way out.</summary>
    private MenuItem? GroupEntry(TaskGroup app)
    {
        if (_taskGroups.FolderOf(app) is not null) return Entry("Take out of group", () => _taskGroups.TakeOut(app));

        var others = _barItems.Present.Where(i => !i.IsGap && i.Group != app).ToList();
        if (others.Count == 0) return null;
        var with = new MenuItem { Header = "Group with" };
        foreach (var other in others)
        {
            var entry = Entry(other.AppName, () => _taskGroups.PutTogether(app, other.Group));
            entry.Icon = new Image { Source = other.Icon, Width = 16, Height = 16 };
            with.Items.Add(entry);
        }
        return with;
    }

    private void ShowGroupMenu(BarItem group, FrameworkElement icon)
    {
        CloseFan();
        var menu = NewMenu(icon);
        if (group.Members.Any(m => !m.IsRunning))
        {
            menu.Items.Add(Entry("Open all", () => { foreach (var member in group.Members.Where(m => !m.IsRunning)) member.Launch(); }));
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(Entry("Rename group…", () =>
        {
            if (Settings.RenameWindow.Ask("Rename group", group.AppName) is { } name) _taskGroups.Rename(group.FolderId, name);
        }));
        menu.Items.Add(Entry("Ungroup", () => _taskGroups.TakeApart(group.FolderId)));
        if (group.IsRunning)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Entry("Close all windows", group.CloseAll));
        }
        menu.IsOpen = true;
    }

    // ---- Dividers and spacers ----

    private void ShowGapMenu(BarItem gap, FrameworkElement icon)
    {
        var menu = NewMenu(icon);
        menu.Items.Add(Entry("Line", () => _taskGroups.SetGap(gap.Group, PinKind.Divider), gap.IsDivider));
        menu.Items.Add(Entry("Empty space", () => _taskGroups.SetGap(gap.Group, PinKind.Spacer), gap.IsSpacer));
        menu.Items.Add(new Separator());
        menu.Items.Add(Entry("Remove", () => _taskGroups.Unpin(gap.Group)));
        menu.IsOpen = true;
    }

    private void AddDivider_Click(object sender, RoutedEventArgs e) => _taskGroups.AddGap(PinKind.Divider);

    private void AddSpacer_Click(object sender, RoutedEventArgs e) => _taskGroups.AddGap(PinKind.Spacer);

    // ---- An app's own volume ----

    /// <summary>A mute button and a slider, or null for an app that has made no sound since it started.</summary>
    private MenuItem? VolumeRow(List<ApplicationWindow> windows)
    {
        if (AppVolume.Of(windows) is not { } volume) return null;

        var glyph = new TextBlock { FontSize = 15, Width = 20, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        var mute = new Button { Content = glyph, Padding = new Thickness(5, 4, 1, 4), Margin = new Thickness(-7, -10, 2, -10), Style = (Style)FindResource("BarButton"), ToolTip = "Mute or unmute" };
        var slider = new Slider { Minimum = 0, Maximum = 100, Width = 132, Value = Math.Round(volume.Level * 100), IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("MenuSlider") };
        System.Windows.Automation.AutomationProperties.SetName(slider, "App volume");
        System.Windows.Automation.AutomationProperties.SetName(mute, "Mute app");
        var level = new TextBlock { Width = 38, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Show();

        mute.Click += (_, _) => { volume.Mute(!volume.IsMuted); Show(); };
        slider.ValueChanged += (_, e) =>
        {
            volume.Set((float)(e.NewValue / 100));
            if (volume.IsMuted && e.NewValue > 0) volume.Mute(false);
            Show();
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { mute, slider, level } };
        var item = new MenuItem { Header = row, StaysOpenOnClick = true, Style = (Style)FindResource("MenuRow") };
        item.PreviewMouseWheel += (_, e) =>
        {
            slider.Value += e.Delta > 0 ? 4 : -4;
            e.Handled = true;
        };
        return item;

        void Show()
        {
            glyph.Text = VolumeStatus.GlyphFor((int)slider.Value, volume.IsMuted);
            level.Text = volume.IsMuted ? "Mute" : $"{slider.Value:0}%";
            slider.Opacity = volume.IsMuted ? 0.45 : 1;
        }
    }
}
