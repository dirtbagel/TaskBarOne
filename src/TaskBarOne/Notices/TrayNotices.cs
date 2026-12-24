using System.Runtime.InteropServices;
using System.Windows.Threading;
using ManagedShell.WindowsTray;

namespace TaskBarOne.Notices;

/// <summary>
/// Notifications that apps send through their tray icon. They go to whoever runs the tray, which is TaskBarOne, and
/// Windows never hears of them; so if they aren't shown here they're lost. Shown one at a time. (Newer apps talk to
/// Windows directly, and those notifications never pass through here.)
/// </summary>
internal sealed class TrayNotices : IDisposable
{
    private const int MostWaiting = 5; // an app gone wild shouldn't keep them coming for minutes

    private readonly NotificationArea _area;
    private readonly Func<IntPtr> _bar;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly Queue<NotificationBalloon> _waiting = new();
    private NoticeWindow? _showing;
    private bool _stopped;

    public TrayNotices(NotificationArea area, Func<IntPtr> bar)
    {
        _area = area;
        _bar = bar;
        _area.NotificationBalloonShown += OnBalloon;
    }

    public void Dispose()
    {
        _stopped = true;
        _area.NotificationBalloonShown -= OnBalloon;
        _waiting.Clear();
        _showing?.Close();
    }

    private void OnBalloon(object? sender, NotificationBalloonEventArgs e)
    {
        e.Handled = true; // or ManagedShell keeps every one as "missed", for good
        var balloon = e.Balloon;
        // The app waits for its message to be taken, so showing it comes after.
        _ui.BeginInvoke(() =>
        {
            if (_stopped || !Welcome || _waiting.Count >= MostWaiting) return;
            _waiting.Enqueue(balloon);
            ShowNext();
        });
    }

    private void ShowNext()
    {
        if (_stopped || _showing is not null || !_waiting.TryDequeue(out var balloon)) return;
        bool top = Settings.AppSettings.Current.Position == Settings.PositionOption.Top;
        _showing = new NoticeWindow(balloon, _bar, top);
        _showing.Closed += (_, _) =>
        {
            _showing = null;
            ShowNext();
        };
        _showing.Show();
    }

    // Not during a full-screen game or a presentation, nor in the quiet hour after a new installation of Windows.
    private static bool Welcome => SHQueryUserNotificationState(out int state) != 0 || state == QUNS_ACCEPTS_NOTIFICATIONS;

    private const int QUNS_ACCEPTS_NOTIFICATIONS = 5;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
