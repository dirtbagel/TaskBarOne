using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell.Common.Helpers;
using TaskBarOne.Pins;
using TaskBarOne.Settings;
using static TaskBarOne.Shell.ShellInterop;

namespace TaskBarOne;

/// <summary>
/// Folder stacks: folders pinned after the apps, behind a thin divider, as on the macOS dock. Clicking one fans
/// its newest files out of the icon, or shows more of them in a grid; a file opens on click or drags out to another app. App
/// groups open in the same fan. Add a stack from the bar's menu
/// or by dropping a folder on the apps. The list lives in settings, so every bar shows the same stacks.
/// </summary>
public partial class TaskbarWindow
{
    private const int StackMaxItems = 30;
    private const double StackFileIcon = 40; // DIPs

    // What the stack buttons were last built from, so unrelated setting changes don't rebuild them.
    private List<FolderStack>? _builtStacks;
    private int[]? _builtStackSizes;
    private FolderStack? _openStack;

    private void ApplyStacks()
    {
        var stacks = AppSettings.Current.Stacks;
        if (ReferenceEquals(stacks, _builtStacks) && _builtStackSizes == Tasks.IconSizes.Current) return;
        _builtStacks = stacks;
        _builtStackSizes = Tasks.IconSizes.Current;

        StackList.Children.Clear();
        foreach (var stack in stacks) StackList.Children.Add(StackButton(stack));
        StackDivider.Visibility = stacks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_openStack is not null && !stacks.Contains(_openStack)) StackFlyout.IsOpen = false;
        if (_fan?.Source is FolderStack fanned && !stacks.Contains(fanned)) CloseFan();
    }

    private Button StackButton(FolderStack stack)
    {
        bool exists = Directory.Exists(stack.Path);
        var icon = new Grid
        {
            Name = "IconBox",
            RenderTransformOrigin = (Point)FindResource("IconOrigin"),
            RenderTransform = new ScaleTransform(),
            Opacity = exists ? 1 : 0.4,
        };
        icon.SetResourceReference(WidthProperty, "TaskIconSize");
        icon.SetResourceReference(HeightProperty, "TaskIconSize");
        // Pixel for pixel, like the app icons; magnification turns the scaling smooth while it grows.
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.NearestNeighbor);
        icon.Children.Add(new Tasks.CrispIcon { Source = Tasks.IconSizes.Load(stack.Path) });

        var tile = new Grid { Children = { icon } };
        Theme.Motion.SetSprings(tile, true);
        tile.SetResourceReference(WidthProperty, "TaskTileWidth");
        tile.SetResourceReference(HeightProperty, "TaskTileHeight");

        var button = new Button
        {
            Style = (Style)FindResource("IconButton"),
            Content = tile,
            Tag = stack,
            ToolTip = exists ? StackName(stack) : $"{StackName(stack)} (folder not found)",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, StackName(stack));
        ToolTipService.SetPlacement(button, IsTop ? PlacementMode.Bottom : PlacementMode.Top);
        button.PreviewMouseLeftButtonDown += (_, _) => _stackPressed = button;
        button.Click += (_, _) => ToggleStack(button, stack);
        button.PreviewMouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            ShowStackMenu(button, stack);
        };
        return button;
    }

    private static string StackName(FolderStack stack) =>
        GetDisplayName(stack.Path)
        ?? (Path.GetFileName(stack.Path.TrimEnd('\\')) is { Length: > 0 } name ? name : stack.Path);

    /// <summary>The stack icons for magnification: the element that grows, and the tile it sits in.</summary>
    private IEnumerable<(FrameworkElement Icon, FrameworkElement Tile)> StackIcons()
    {
        foreach (var child in StackList.Children)
        {
            if (child is Button { Content: Grid { Children.Count: > 0 } tile } button && tile.Children[0] is FrameworkElement icon)
                yield return (icon, button);
        }
    }

    // ---- The fan-out ----

    private Fan.FanWindow? _fan;

    /// <summary>Opens a fan out of an icon, or closes the one that's open there.</summary>
    /// <returns>Null when the click only closed it.</returns>
    private bool FanWanted(object source)
    {
        HidePreviews();
        if (_fan is not { } fan) return true;
        fan.Fold(); // another icon's, or one the click hasn't closed yet
        // The press on the icon has closed its own fan already; the click that follows shouldn't open it again.
        return !(fan.Source.Equals(source) && DateTime.UtcNow - fan.FoldedAt < TimeSpan.FromMilliseconds(600));
    }

    private void OpenFan(object source, FrameworkElement icon, List<Fan.FanEntry> entries, Func<int, Fan.FanEntry?> tip)
    {
        var fan = _fan = Fan.FanWindow.Open(source, icon, Handle, IsTop, entries, tip);
        fan.Closed += (_, _) =>
        {
            if (_fan == fan) _fan = null;
            RestartHideTimer();
        };
    }

    private void CloseFan() => _fan?.Fold();

    private void ToggleGroupFan(FrameworkElement icon, Tasks.BarItem group)
    {
        if (!FanWanted(group.FolderId)) return;
        var entries = group.Members.Select(app => new Fan.FanEntry(app.AppName, app.Activate)
        {
            // From the pin, at the fan's own size; the bar's copy is far smaller.
            Icon = app.Group.Pin is { } pin ? px => pin.IconAt(px) : null,
            Marker = app.IsRunning ? app.MarkerBrush : null,
            Menu = () => ShowAppMenu(app, icon),
        }).ToList();
        OpenFan(group.FolderId, icon, entries, _ => null);
    }

    private void ToggleStackFan(Button button, FolderStack stack)
    {
        if (!FanWanted(stack)) return;
        var files = ReadStack(stack, out string? problem);
        var entries = files.Select(f => new Fan.FanEntry(f.Name, () => Open(f.FullName)) { Icon = px => GetIcon(f.FullName, px), DragPath = f.FullName }).ToList();
        OpenFan(stack, button, entries, left => new Fan.FanEntry(
            problem ?? (left > 0 ? "More in File Explorer" : "Open in File Explorer"), () => Open(stack.Path)) { Glyph = "\uE838" });
    }

    private void ToggleStack(Button button, FolderStack stack)
    {
        if (stack.View == StackView.Fan)
        {
            ToggleStackFan(button, stack);
            return;
        }
        HidePreviews();
        // While the flyout is open it takes the press (and shuts on it), but the icon still gets a Click on the
        // release. A Click whose press the icon didn't see is that closing click, as with the hidden-icons chevron.
        bool pressed = _stackPressed == button;
        _stackPressed = null;
        if (!pressed) return;
        if (StackFlyout.IsOpen && _openStack == stack)
        {
            StackFlyout.IsOpen = false;
            return;
        }

        _openStack = stack;
        StackTitle.Text = StackName(stack);
        StackItems.Children.Clear();
        StackEmpty.Visibility = Visibility.Collapsed;

        var files = ReadStack(stack, out string? problem);
        if (problem is not null)
        {
            StackEmpty.Text = problem;
            StackEmpty.Visibility = Visibility.Visible;
        }

        var tiles = files.Select(StackTile).ToList();
        foreach (var tile in tiles) StackItems.Children.Add(tile);

        // Centred over the icon, on the side away from the screen edge; WPF keeps it on screen near the corners.
        StackFlyout.PlacementTarget = button;
        StackFlyout.Placement = PlacementMode.Custom;
        StackFlyout.CustomPopupPlacementCallback = (popup, target, _) =>
        [
            // Whole pixels: half a pixel off, every glyph and icon in the flyout comes out smeared.
            new CustomPopupPlacement(new Point(Math.Round((target.Width - popup.Width) / 2),
                                               Math.Round(IsTop ? target.Height : -popup.Height)),
                                     PopupPrimaryAxis.Horizontal),
        ];
        StackFlyout.IsOpen = true;

        // Icons come from the shell one by one; the grid shows straight away and fills in. Each is asked for at
        // exactly the pixels it's drawn at, so it isn't resampled (a 48 px icon squeezed to 40 went soft).
        int px = (int)Math.Round(StackFileIcon * VisualTreeHelper.GetDpi(this).DpiScaleX);
        foreach (var tile in tiles)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (tile.Tag is string path && tile.Child is StackPanel { Children: [Image image, ..] })
                    image.Source = GetIcon(path, px);
            });
        }
    }

    /// <summary>The folder's entries in the stack's order, at most <see cref="StackMaxItems"/>, folders included.</summary>
    private static List<FileSystemInfo> ReadStack(FolderStack stack, out string? problem)
    {
        problem = null;
        try
        {
            var dir = new DirectoryInfo(stack.Path);
            if (!dir.Exists)
            {
                problem = "This folder doesn't exist any more. Right-click the stack to remove it.";
                return [];
            }

            var entries = dir.EnumerateFileSystemInfos()
                .Where(e => (e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .Where(e => !e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
            var ordered = stack.Sort == StackSort.Name
                ? entries.OrderBy(e => e is FileInfo).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                : entries.OrderByDescending(Added);
            var list = ordered.Take(StackMaxItems).ToList();
            if (list.Count == 0) problem = "This folder is empty.";
            return list;
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't read the folder stack {stack.Path}", ex);
            problem = "Couldn't read this folder.";
            return [];
        }
    }

    // When a file arrived: copying or downloading sets its creation time, moving keeps it, so take the later.
    private static DateTime Added(FileSystemInfo entry) =>
        entry.CreationTimeUtc > entry.LastWriteTimeUtc ? entry.CreationTimeUtc : entry.LastWriteTimeUtc;

    private Point? _stackDragStart;

    private Border StackTile(FileSystemInfo entry)
    {
        var tile = new Border
        {
            Style = (Style)FindResource("HoverTile"),
            Width = 84,
            Height = 88,
            Margin = new Thickness(2),
            Padding = new Thickness(4, 6, 4, 4),
            Tag = entry.FullName,
            ToolTip = entry.Name,
            Child = new StackPanel
            {
                Children =
                {
                    new Image { Width = StackFileIcon, Height = StackFileIcon, Margin = new Thickness(0, 0, 0, 6), Stretch = Stretch.Uniform },
                    new TextBlock
                    {
                        Text = entry.Name,
                        FontSize = 11.5,
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxHeight = 30,
                        Foreground = (Brush)FindResource("BarText"),
                    },
                },
            },
        };
        RenderOptions.SetBitmapScalingMode(((StackPanel)tile.Child).Children[0], BitmapScalingMode.HighQuality);

        tile.MouseLeftButtonDown += (_, e) => _stackDragStart = e.GetPosition(tile);
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (_stackDragStart is null) return;
            _stackDragStart = null;
            StackFlyout.IsOpen = false;
            Open(entry.FullName);
        };
        // Drag a file out to drop it into another app or folder.
        tile.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _stackDragStart is not { } start) return;
            var delta = e.GetPosition(tile) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            _stackDragStart = null;
            var data = new DataObject(DataFormats.FileDrop, new[] { entry.FullName });
            DragDrop.DoDragDrop(tile, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
            StackFlyout.IsOpen = false;
        };
        return tile;
    }

    private static void Open(string path)
    {
        try
        {
            ShellHelper.StartProcess(path, "", "open", "");
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't open {path}", ex);
        }
    }

    private void StackOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        StackFlyout.IsOpen = false;
        if (_openStack is { } stack) Open(stack.Path);
    }

    private Button? _stackPressed;

    // The grid is read afresh on every open (the folder may have changed), so nothing is kept here.
    private void StackFlyout_Closed(object? sender, EventArgs e) => RestartHideTimer();

    // ---- Adding, sorting and removing ----

    private void ShowStackMenu(Button button, FolderStack stack)
    {
        StackFlyout.IsOpen = false;
        CloseFan();
        var menu = NewMenu(button);

        var open = new MenuItem { Header = "Open in File Explorer" };
        open.Click += (_, _) => Open(stack.Path);
        menu.Items.Add(open);
        menu.Items.Add(new Separator());

        foreach (var (sort, label) in new[] { (StackSort.Newest, "Sort by newest"), (StackSort.Name, "Sort by name") })
        {
            var item = new MenuItem { Header = label, IsChecked = stack.Sort == sort };
            item.Click += (_, _) => ReplaceStack(stack, stack with { Sort = sort });
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());

        foreach (var (view, label) in new[] { (StackView.Fan, "Open as a fan"), (StackView.Grid, "Open as a grid") })
            menu.Items.Add(Entry(label, () => ReplaceStack(stack, stack with { View = view }), stack.View == view));
        menu.Items.Add(new Separator());

        var index = AppSettings.Current.Stacks.IndexOf(stack);
        var left = new MenuItem { Header = "Move left", IsEnabled = index > 0 };
        left.Click += (_, _) => MoveStack(stack, -1);
        menu.Items.Add(left);
        var right = new MenuItem { Header = "Move right", IsEnabled = index < AppSettings.Current.Stacks.Count - 1 };
        right.Click += (_, _) => MoveStack(stack, +1);
        menu.Items.Add(right);
        menu.Items.Add(new Separator());

        var remove = new MenuItem { Header = "Remove from taskbar" };
        remove.Click += (_, _) => AppSettings.Current.Stacks = AppSettings.Current.Stacks.Where(s => s != stack).ToList();
        menu.Items.Add(remove);

        menu.IsOpen = true;
    }

    private static void ReplaceStack(FolderStack old, FolderStack updated) =>
        AppSettings.Current.Stacks = AppSettings.Current.Stacks.Select(s => s == old ? updated : s).ToList();

    private static void MoveStack(FolderStack stack, int by)
    {
        var list = AppSettings.Current.Stacks.ToList();
        int from = list.IndexOf(stack), to = from + by;
        if (from < 0 || to < 0 || to >= list.Count) return;
        list.RemoveAt(from);
        list.Insert(to, stack);
        AppSettings.Current.Stacks = list;
    }

    /// <summary>Adds folders as stacks, skipping any already there.</summary>
    private static void AddStacks(IEnumerable<string> folders)
    {
        var current = AppSettings.Current.Stacks;
        var added = folders
            .Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f)))
            .Where(f => !current.Any(s => s.Path.Equals(f, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(f => new FolderStack(f))
            .ToList();
        if (added.Count > 0) AppSettings.Current.Stacks = [.. current, .. added];
    }

    private void AddStack_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose a folder to add as a stack",
            Multiselect = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dialog.ShowDialog() == true) AddStacks(dialog.FolderNames);
    }

    // A folder dragged from File Explorer onto the apps becomes a stack.
    private static string[]? DroppedFolders(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0 && paths.All(Directory.Exists)
            ? paths : null;

    private void TaskPill_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedFolders(e) is null ? DragDropEffects.None : DragDropEffects.Link;
        e.Handled = true;
    }

    private void TaskPill_Drop(object sender, DragEventArgs e)
    {
        if (DroppedFolders(e) is { } folders) AddStacks(folders);
        e.Handled = true;
    }
}
