using System.Windows;
using System.Windows.Controls;
using ManagedShell.AppBar;

namespace TaskBarOne.Settings;

public partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private readonly AppSettings _settings = AppSettings.Current;
    private bool _loading = true;

    /// <summary>Opens the settings window, or brings the open one to the front.</summary>
    public static void ShowSingle()
    {
        if (_open is not null)
        {
            // Activate alone leaves a minimised window minimised, so the menu item seemed to do nothing.
            if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
            _open.Activate();
            return;
        }
        _open = new SettingsWindow();
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private SettingsWindow()
    {
        InitializeComponent();
        WindowLook.Follow(this);
        // Never taller than the smallest screen has room for, so it fits whichever one it opens on or is dragged to.
        double room = AppBarScreen.FromAllScreens()
            .Select(s => s.WorkingArea.Height / Display.MonitorMetrics.DpiScale(s.HMonitor)).DefaultIfEmpty(double.PositiveInfinity).Min();
        Height = Math.Min(Height, room);

        (_settings.Layout == LayoutOption.Dock ? LayoutDock : LayoutBar).IsChecked = true;
        (_settings.Position == PositionOption.Top ? PositionTop : PositionBottom).IsChecked = true;
        UpdateDockCard();
        ShowLook();
        BarSize.Minimum = AppSettings.MinBarSize;
        BarSize.Maximum = AppSettings.MaxBarSize;
        BarSize.Value = _settings.BarSize;
        HideDelay.Value = _settings.HideDelay;
        DockRoundness.Value = _settings.DockRoundness;
        DockMargin.Value = _settings.DockMargin;
        Magnify.IsChecked = _settings.Magnify;
        MagnifyAmount.Value = _settings.MagnifyAmount;
        (_settings.Indicator == IndicatorOption.Dot ? MarkerDot : MarkerPill).IsChecked = true;
        (_settings.Highlight switch
        {
            HighlightOption.WindowsAccent => HighlightAccent,
            HighlightOption.Blue => HighlightBlue,
            _ => HighlightApp,
        }).IsChecked = true;

        // Dragging the bar's edge changes the size while this window is open.
        _settings.PropertyChanged += OnSettingChanged;
        Closed += (_, _) => _settings.PropertyChanged -= OnSettingChanged;
        InitMonitorRows();
        KeepClockVisible.IsChecked = _settings.KeepClockVisible;
        (_settings.DockAnimation switch
        {
            DockAnimationOption.Fade => AnimFade,
            DockAnimationOption.Zoom => AnimZoom,
            DockAnimationOption.None => AnimNone,
            _ => AnimSlide,
        }).IsChecked = true;
        AnimationSpeed.Value = _settings.AnimationSpeed;

        (_settings.WindowOpening switch
        {
            WindowOpening.Windows => OpenWindows,
            WindowOpening.Drop => OpenDrop,
            WindowOpening.Glide => OpenGlide,
            WindowOpening.Spring => OpenSpring,
            _ => OpenRise,
        }).IsChecked = true;
        (_settings.WindowFocus switch
        {
            WindowFocus.Windows => FocusWindows,
            WindowFocus.Pop => FocusPop,
            _ => FocusSettle,
        }).IsChecked = true;
        WindowMotionCard.IsEnabled = Theme.Motion.Enabled;
        WindowMotionNote.Visibility = Theme.Motion.Enabled ? Visibility.Collapsed : Visibility.Visible;

        (_settings.IconSize switch
        {
            IconSizeOption.Small => SizeSmall,
            IconSizeOption.Large => SizeLarge,
            _ => SizeMedium,
        }).IsChecked = true;

        (_settings.Alignment switch
        {
            AlignmentOption.Left => AlignLeft,
            AlignmentOption.Right => AlignRight,
            _ => AlignCenter,
        }).IsChecked = true;

        ShowSeconds.IsChecked = _settings.ShowSeconds;
        ShowDate.IsChecked = _settings.ShowDate;
        StartWithWindows.IsChecked = _settings.StartWithWindows;
        StartWithWindows.IsEnabled = !Edition.IsTest;
        ShowOnAllDisplays.IsChecked = _settings.ShowOnAllDisplays;
        MatchPhysicalSize.IsChecked = _settings.MatchPhysicalSize;
        (_settings.AppsOnTaskbars == AppsOnTaskbarsOption.WhereOpen ? AppsWhereOpen : AppsAll).IsChecked = true;

        PingHost.Text = _settings.PingHost;
        BuildWidgetList();
        InitUpdates();
        BuildIgnoredList();

        Tabs[_lastTab].IsChecked = true;
        _loading = false;
    }

    // Reopening settings returns to the page last used.
    private static int _lastTab;

    private RadioButton[] Tabs => [TabLook, TabBar, TabAutoHide, TabWidgets, TabDisplays, TabGeneral];
    private StackPanel[] Pages => [LookPage, BarPage, AutoHidePage, WidgetsPage, DisplaysPage, GeneralPage];

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        _lastTab = Array.IndexOf(Tabs, sender);
        var pages = Pages;
        for (int i = 0; i < pages.Length; i++)
            pages[i].Visibility = i == _lastTab ? Visibility.Visible : Visibility.Collapsed;
        PageScroll.ScrollToTop();
        if (!_loading) Theme.Motion.Rise(pages[_lastTab], 8);
    }

    private void Position_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Position = sender == PositionTop ? PositionOption.Top : PositionOption.Bottom;
    }

    private void Opening_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WindowOpening = sender == OpenWindows ? WindowOpening.Windows : sender == OpenDrop ? WindowOpening.Drop
            : sender == OpenGlide ? WindowOpening.Glide : sender == OpenSpring ? WindowOpening.Spring : WindowOpening.Rise;
    }

    private void Focusing_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WindowFocus = sender == FocusWindows ? WindowFocus.Windows : sender == FocusPop ? WindowFocus.Pop : WindowFocus.Settle;
    }

    private void Layout_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Layout = sender == LayoutDock ? LayoutOption.Dock : LayoutOption.Bar;
        UpdateDockCard();
    }

    // Dock options only mean something in Dock mode.
    private void UpdateDockCard()
    {
        DockCard.IsEnabled = _settings.Layout == LayoutOption.Dock;
        OverWindowsCard.IsEnabled = DockCard.IsEnabled;
    }

    private void BarStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.BarStyle = sender == StyleGlass ? BarStyleOption.Glass
            : sender == StyleFrosted ? BarStyleOption.Frosted
            : BarStyleOption.Solid;
    }

    private void BarOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.CurrentStyleOpacity = Math.Round(e.NewValue, 2);
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Theme = sender == ThemeLight ? ThemeOption.Light : sender == ThemeWindows ? ThemeOption.Windows : ThemeOption.Dark;
    }

    // These also change from outside this page: a whole look at once, or dragging the bar's edge.
    private void OnSettingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.BarSize):
            case nameof(AppSettings.Theme):
            case nameof(AppSettings.BarStyle):
            case nameof(AppSettings.TintColor):
            case nameof(AppSettings.LightTintColor):
            case nameof(AppSettings.SolidOpacity):
            case nameof(AppSettings.GlassOpacity):
            case nameof(AppSettings.FrostedOpacity):
                ShowLook();
                break;
            case nameof(AppSettings.IgnoredPlayers):
                BuildIgnoredList();
                break;
        }
    }

    /// <summary>Shows the look in use without writing anything back.</summary>
    private void ShowLook()
    {
        bool loading = _loading;
        _loading = true;
        (_settings.Theme switch
        {
            ThemeOption.Light => ThemeLight,
            ThemeOption.Windows => ThemeWindows,
            _ => ThemeDark,
        }).IsChecked = true;
        (_settings.BarStyle switch
        {
            BarStyleOption.Glass => StyleGlass,
            BarStyleOption.Frosted => StyleFrosted,
            _ => StyleSolid,
        }).IsChecked = true;
        BarOpacity.Value = _settings.CurrentStyleOpacity; // each style keeps its own
        if (!loading) BarSize.Value = _settings.BarSize;
        ShowTint();
        _loading = loading;
    }

    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        if (sender == BarSize) _settings.BarSize = Math.Round(e.NewValue, 2);
        else if (sender == HideDelay) _settings.HideDelay = Math.Round(e.NewValue, 1);
        else if (sender == DockRoundness) _settings.DockRoundness = Math.Round(e.NewValue);
        else if (sender == DockMargin) _settings.DockMargin = Math.Round(e.NewValue);
        else if (sender == MagnifyAmount) _settings.MagnifyAmount = Math.Round(e.NewValue, 1);
    }

    private void Marker_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Indicator = sender == MarkerDot ? IndicatorOption.Dot : IndicatorOption.Pill;
    }

    private void Highlight_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Highlight = sender == HighlightAccent ? HighlightOption.WindowsAccent
            : sender == HighlightBlue ? HighlightOption.Blue : HighlightOption.AppColour;
    }

    private void Anim_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.DockAnimation = sender == AnimFade ? DockAnimationOption.Fade
            : sender == AnimZoom ? DockAnimationOption.Zoom
            : sender == AnimNone ? DockAnimationOption.None
            : DockAnimationOption.Slide;
    }

    private void AnimationSpeed_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.AnimationSpeed = Math.Round(e.NewValue, 2);
    }

    private void Size_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.IconSize = sender == SizeSmall ? IconSizeOption.Small
            : sender == SizeLarge ? IconSizeOption.Large
            : IconSizeOption.Medium;
    }

    private void Align_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Alignment = sender == AlignLeft ? AlignmentOption.Left
            : sender == AlignRight ? AlignmentOption.Right
            : AlignmentOption.Center;
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender == ShowSeconds) _settings.ShowSeconds = ShowSeconds.IsChecked == true;
        else if (sender == ShowDate) _settings.ShowDate = ShowDate.IsChecked == true;
        else if (sender == StartWithWindows) _settings.StartWithWindows = StartWithWindows.IsChecked == true;
        else if (sender == ShowOnAllDisplays) _settings.ShowOnAllDisplays = ShowOnAllDisplays.IsChecked == true;
        else if (sender == AutoUpdate) _settings.AutoUpdate = AutoUpdate.IsChecked == true;
        else if (sender == KeepClockVisible) _settings.KeepClockVisible = KeepClockVisible.IsChecked == true;
        else if (sender == Magnify) _settings.Magnify = Magnify.IsChecked == true;
        else if (sender == MatchPhysicalSize) _settings.MatchPhysicalSize = MatchPhysicalSize.IsChecked == true;
    }

    private void Apps_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AppsOnTaskbars = sender == AppsWhereOpen ? AppsOnTaskbarsOption.WhereOpen : AppsOnTaskbarsOption.AllTaskbars;
    }
}
