using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TaskBarOne.Settings;
using TaskBarOne.Shell;
using TaskBarOne.Theme;
using Windows.Media.Control;
using Windows.Storage.Streams;
using MediaManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using MediaSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace TaskBarOne.Widgets;

/// <summary>
/// What's playing in the app Windows treats as the current media source: cover, title and artist with
/// play/pause and next on the bar; a bigger cover, progress and previous on hover. Apps can be ignored, so a video in the
/// browser doesn't take over from the music. Driven by Windows' media events; the only
/// timer is the progress tick while the hover card is open. Hides itself when nothing is playing or paused.
/// </summary>
internal sealed class NowPlayingWidget : IWidget
{
    private const double ArtSize = 84, TileArtSize = 28;
    private const double ProgressWidth = 288;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _progressTick = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly TextBlock _title = Text(12, "BarText"), _artist = Text(10.5, "BarTextDim");
    private readonly TextBlock _playGlyph = Glyph(), _cardPlayGlyph = Glyph(size: 14);
    private readonly Button _next, _cardPrev, _cardNext;
    private readonly TextBlock _cardTitle = Text(14, "BarText"), _cardArtist = Text(12, "BarTextDim"),
                               _cardAlbum = Text(12, "BarTextDim"), _elapsed = Text(12, "BarTextDim"),
                               _total = Text(12, "BarTextDim");
    private readonly Image _art = new() { Width = ArtSize, Height = ArtSize, Stretch = Stretch.UniformToFill };
    private readonly Image _tileArt = new() { Width = TileArtSize, Height = TileArtSize, Stretch = Stretch.UniformToFill };
    private readonly Border _tileArtHost;
    private readonly TextBlock _app = Text(12, "BarTextDim");
    private readonly Border _progressFill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Width = 0 };

    private MediaManager? _manager;
    private MediaSession? _session;
    private MediaSession? _timelineSession; // the session whose position events are followed (card open only)
    private IRandomAccessStreamReference? _thumbnail;
    private bool _running, _requesting, _playing;
    private TimeSpan _position, _duration;
    private DateTimeOffset _positionAt;

    public FrameworkElement Tile { get; }
    public FrameworkElement Details { get; }

    public NowPlayingWidget()
    {
        _title.FontWeight = FontWeights.SemiBold;
        _cardTitle.FontWeight = FontWeights.SemiBold;
        foreach (var t in new[] { _title, _artist, _cardTitle, _cardArtist, _cardAlbum })
            t.TextTrimming = TextTrimming.CharacterEllipsis;

        var play = Control(_playGlyph, () => _session?.TryTogglePlayPauseAsync());
        _next = Control(Glyph(""), () => _session?.TrySkipNextAsync());
        _tileArt.Clip = new RectangleGeometry(new Rect(0, 0, TileArtSize, TileArtSize), 5, 5);
        _tileArtHost = new Border { Child = _tileArt, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(_tileArt, BitmapScalingMode.HighQuality);
        Tile = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Visibility = Visibility.Collapsed,
            Children =
            {
                _tileArtHost,
                new StackPanel
                {
                    MaxWidth = 140, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0),
                    Children = { _title, _artist },
                },
                play,
                _next,
            },
        };

        _art.Clip = new RectangleGeometry(new Rect(0, 0, ArtSize, ArtSize), 8, 8);
        _cardPrev = Control(Glyph("", 14), () => _session?.TrySkipPreviousAsync());
        _cardNext = Control(Glyph("", 14), () => _session?.TrySkipNextAsync());
        var cardPlay = Control(_cardPlayGlyph, () => _session?.TryTogglePlayPauseAsync());

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { _cardTitle, _cardArtist, _cardAlbum } };
        var top = new DockPanel { Children = { new Border { Background = Brush("SegmentTrack"), CornerRadius = new CornerRadius(8), Child = _art }, info } };
        DockPanel.SetDock(top.Children[0], Dock.Left);

        _progressFill.Background = Brush("BarText");
        var ignore = Control(Text(12, "BarTextDim"), IgnoreApp);
        ((TextBlock)ignore.Content).Text = "Ignore this app";
        ignore.ToolTip = "Now playing skips it from now on. Undo this in settings, under Widgets.";
        ignore.Margin = new Thickness(0, -12, -9, -12); // its words end where the line above does
        var source = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Children = { ignore, _app } };
        DockPanel.SetDock(ignore, Dock.Right);
        _app.VerticalAlignment = VerticalAlignment.Center;
        _app.TextTrimming = TextTrimming.CharacterEllipsis;
        var times = new DockPanel { Margin = new Thickness(0, 4, 0, 0), LastChildFill = false, Children = { _elapsed, _total } };
        DockPanel.SetDock(_total, Dock.Right);

        Details = new StackPanel
        {
            Width = ProgressWidth,
            Children =
            {
                top,
                new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Brush("Track"), Margin = new Thickness(0, 14, 0, 0), Child = _progressFill },
                times,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _cardPrev, cardPlay, _cardNext } },
                source,
            },
        };

        // Position events and the progress tick exist only while the card is open: some players
        // (Spotify) report their position every second, which costs CPU for nothing while it's closed.
        Details.IsVisibleChanged += (_, _) =>
        {
            FollowTimeline(Details.IsVisible);
            if (Details.IsVisible)
            {
                UpdateTimeline();
                UpdateProgress();
                _progressTick.Start();
            }
            else
            {
                _progressTick.Stop();
            }
        };
        _progressTick.Tick += (_, _) => UpdateProgress();
    }

    public void Start()
    {
        _running = true;
        AppSettings.Current.PropertyChanged -= OnSettingChanged;
        AppSettings.Current.PropertyChanged += OnSettingChanged;
        if (_manager is not null) Guarded(Attach);
        else _ = RequestManager();
    }

    public void Stop()
    {
        _running = false;
        AppSettings.Current.PropertyChanged -= OnSettingChanged;
        if (_manager is not null)
        {
            Guarded(() => _manager.CurrentSessionChanged -= OnSessionChanged);
            Guarded(() => _manager.SessionsChanged -= OnSessionsChanged);
        }
        SetSession(null, refresh: false);
    }

    public void Dispose()
    {
        Stop();
        _progressTick.Stop();
        _manager = null;
    }

    private async Task RequestManager()
    {
        if (_requesting) return;
        _requesting = true;
        try
        {
            _manager = await MediaManager.RequestAsync();
            if (_running) Attach();
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't reach Windows' media controls", ex);
        }
        finally
        {
            _requesting = false;
        }
    }

    private void Attach()
    {
        _manager!.CurrentSessionChanged += OnSessionChanged;
        _manager.SessionsChanged += OnSessionsChanged;
        SetSession(Pick(_manager), refresh: true);
    }

    /// <summary>The app Windows calls current, unless it's ignored: then the first other one, a playing one if there is any.</summary>
    private static MediaSession? Pick(MediaManager manager)
    {
        var ignored = AppSettings.Current.IgnoredPlayers;
        if (manager.GetCurrentSession() is not { } current) return null;
        if (!ignored.Contains(current.SourceAppUserModelId)) return current;
        return manager.GetSessions().Where(s => !ignored.Contains(s.SourceAppUserModelId))
            .OrderByDescending(s => s.GetPlaybackInfo()?.PlaybackStatus == PlaybackStatus.Playing).FirstOrDefault();
    }

    private object? IgnoreApp()
    {
        if (_session?.SourceAppUserModelId is { Length: > 0 } app && !AppSettings.Current.IgnoredPlayers.Contains(app))
            AppSettings.Current.IgnoredPlayers = [.. AppSettings.Current.IgnoredPlayers, app];
        return null;
    }

    private void OnSettingChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.IgnoredPlayers) && _manager is { } manager) Guarded(() => SetSession(Pick(manager), refresh: true));
    }

    /// <summary>A player's name as people know it. Its ID can be the bare name of its program.</summary>
    public static string NameOf(string app) =>
        ShellInterop.GetDisplayName(ShellInterop.AppsFolderPath(app))
        ?? (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app);

    /// <summary>
    /// A player can close between any two lines here, and every call to it then throws. That's no fault of the bar's,
    /// so it's treated as nothing playing; the next event from Windows says what is.
    /// </summary>
    private static bool Guarded(Action talkToPlayer)
    {
        try
        {
            talkToPlayer();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Windows raises these on its own threads.
    private void OnSessionChanged(MediaManager sender, CurrentSessionChangedEventArgs e) =>
        _ui.BeginInvoke(() =>
        {
            if (_running) Guarded(() => SetSession(Pick(sender), refresh: true));
        });

    // Only matters while an ignored app is the current one: which others there are to show instead.
    private void OnSessionsChanged(MediaManager sender, SessionsChangedEventArgs e) =>
        _ui.BeginInvoke(() =>
        {
            if (_running && AppSettings.Current.IgnoredPlayers.Count > 0) Guarded(() => SetSession(Pick(sender), refresh: true));
        });

    private void OnMediaChanged(MediaSession sender, MediaPropertiesChangedEventArgs e) =>
        _ui.BeginInvoke(() => { if (sender == _session) _ = UpdateMedia(); });

    private void OnPlaybackChanged(MediaSession sender, PlaybackInfoChangedEventArgs e) =>
        _ui.BeginInvoke(() => { if (sender == _session) UpdatePlayback(); });

    private void OnTimelineChanged(MediaSession sender, TimelinePropertiesChangedEventArgs e) =>
        _ui.BeginInvoke(() => { if (sender == _session) UpdateTimeline(); });

    private void SetSession(MediaSession? session, bool refresh)
    {
        if (_session is { } old && old != session)
        {
            Guarded(() => old.MediaPropertiesChanged -= OnMediaChanged);
            Guarded(() => old.PlaybackInfoChanged -= OnPlaybackChanged);
            FollowTimeline(false);
        }
        if (_session != session && session is not null)
        {
            Guarded(() => session.MediaPropertiesChanged += OnMediaChanged);
            Guarded(() => session.PlaybackInfoChanged += OnPlaybackChanged);
        }
        _session = session;
        FollowTimeline(session is not null && Details.IsVisible);
        if (!refresh) return;

        UpdatePlayback();
        _ = UpdateMedia();
    }

    private void FollowTimeline(bool on)
    {
        var target = on ? _session : null;
        if (target == _timelineSession) return;
        if (_timelineSession is { } old) Guarded(() => old.TimelinePropertiesChanged -= OnTimelineChanged);
        if (target is not null) Guarded(() => target.TimelinePropertiesChanged += OnTimelineChanged);
        _timelineSession = target;
    }

    private void UpdatePlayback()
    {
        GlobalSystemMediaTransportControlsSessionPlaybackInfo? info = null;
        Guarded(() => info = _session?.GetPlaybackInfo());
        var status = info?.PlaybackStatus;
        _playing = status == PlaybackStatus.Playing;
        bool shown = status is PlaybackStatus.Playing or PlaybackStatus.Paused or PlaybackStatus.Changing;
        var visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (Tile.Visibility != visibility) Tile.Visibility = visibility;

        string glyph = _playing ? "" : ""; // pause : play
        if (_playGlyph.Text != glyph) _playGlyph.Text = _cardPlayGlyph.Text = glyph;
        Enable(_next, info?.Controls.IsNextEnabled ?? false);
        Enable(_cardNext, info?.Controls.IsNextEnabled ?? false);
        Enable(_cardPrev, info?.Controls.IsPreviousEnabled ?? false);
        if (Details.IsVisible) UpdateTimeline();
    }

    private async Task UpdateMedia()
    {
        var session = _session;
        if (session is null) return;
        try
        {
            var media = await session.TryGetMediaPropertiesAsync();
            if (session != _session || media is null) return;
            SetText(_title, media.Title);
            SetText(_artist, media.Artist);
            SetText(_cardTitle, media.Title);
            SetText(_cardArtist, media.Artist);
            SetText(_cardAlbum, media.AlbumTitle);
            string app = session.SourceAppUserModelId ?? "";
            if (_app.Tag as string != app)
            {
                _app.Tag = app;
                SetText(_app, NameOf(app));
            }
            _thumbnail = media.Thumbnail;
            _ = LoadArt();
        }
        catch (Exception)
        {
            // The player went away mid-request; the next event sorts it out.
        }
    }

    private void UpdateTimeline()
    {
        GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
        Guarded(() => timeline = _session?.GetTimelineProperties());
        if (timeline is null) return;
        _position = timeline.Position - timeline.StartTime;
        _duration = timeline.EndTime - timeline.StartTime;
        _positionAt = timeline.LastUpdatedTime;
        if (Details.IsVisible) UpdateProgress();
    }

    // Players report the position only now and then, so it's carried forward from when they last did.
    private void UpdateProgress()
    {
        var position = _position + (_playing ? DateTimeOffset.Now - _positionAt : TimeSpan.Zero);
        if (_duration > TimeSpan.Zero && position > _duration) position = _duration;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        SetText(_elapsed, _duration > TimeSpan.Zero ? Clock(position) : "");
        SetText(_total, _duration > TimeSpan.Zero ? Clock(_duration) : "");
        _progressFill.Width = _duration > TimeSpan.Zero ? Math.Round(ProgressWidth * position / _duration) : 0;
    }

    /// <summary>Decoded at the size drawn, so a large cover doesn't sit in memory.</summary>
    private async Task LoadArt()
    {
        var thumbnail = _thumbnail;
        if (thumbnail is null)
        {
            ShowArt(null);
            return;
        }
        try
        {
            using var source = await thumbnail.OpenReadAsync();
            using var stream = source.AsStreamForRead();
            var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            copy.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = (int)Math.Ceiling(ArtSize * VisualTreeHelper.GetDpi(_art).DpiScaleX);
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            if (thumbnail == _thumbnail) ShowArt(image);
        }
        catch (Exception)
        {
            if (thumbnail == _thumbnail) ShowArt(null);
        }
    }

    // The progress line takes the cover's colour, as an app's tile takes its icon's.
    private void ShowArt(ImageSource? image)
    {
        _art.Source = _tileArt.Source = image;
        _tileArtHost.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
        _progressFill.Background = ThemeResources.ColourOf(image) is { } colour
            ? ThemeResources.Brush(ThemeResources.ToColor(AppColour.For(colour, ThemeResources.IsLight))) : Brush("BarText");
    }

    private static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private static void SetText(TextBlock block, string? text)
    {
        text ??= "";
        if (block.Text != text) block.Text = text;
    }

    private static void Enable(Button button, bool enabled)
    {
        if (button.IsEnabled == enabled) return;
        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : (double)Application.Current.Resources["OffOpacity"];
    }

    private static TextBlock Text(double size, string brush) =>
        new() { FontSize = size, Foreground = (Brush)Application.Current.Resources[brush] };

    private static TextBlock Glyph(string glyph = "", double size = 12) => new()
    {
        Text = glyph, FontSize = size, FontFamily = (FontFamily)Application.Current.Resources["IconFont"],
        Foreground = (Brush)Application.Current.Resources["BarText"],
    };

    private static Button Control(TextBlock glyph, Func<object?> click)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["BarButton"],
            Padding = new Thickness(7, 6, 7, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Content = glyph,
        };
        button.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception) { /* the player closed meanwhile */ }
        };
        return button;
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
