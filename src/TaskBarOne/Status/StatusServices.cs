using TaskBarOne.Tray;

namespace TaskBarOne.Status;

/// <summary>Everything the right-hand status area shows. Shared by every bar.</summary>
public sealed record StatusServices(TrayIcons? Tray, VolumeStatus Volume, NetworkStatus Network, BatteryStatus Battery)
    : IDisposable
{
    public void Dispose()
    {
        Tray?.Dispose();
        Volume.Dispose();
        Network.Dispose();
        Battery.Dispose();
    }
}
