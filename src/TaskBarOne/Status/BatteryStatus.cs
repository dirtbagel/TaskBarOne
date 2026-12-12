using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TaskBarOne.Status;

/// <summary>Battery level and charging state; hidden on PCs without a battery.</summary>
public sealed class BatteryStatus : INotifyPropertyChanged, IDisposable
{
    // Power changes also arrive as WM_POWERBROADCAST (see Refresh's caller); this catches slow drains.
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(30) };

    public BatteryStatus()
    {
        _poll.Tick += (_, _) => Refresh();
        Refresh();
        if (HasBattery) _poll.Start();
    }

    public bool HasBattery { get; private set; }
    public int Percent { get; private set; }
    public bool IsCharging { get; private set; }
    public bool IsPluggedIn { get; private set; }

    // Segoe Fluent Icons: Battery0–9 (E850–E859), Battery10 (E83F); charging variants start at E85A, full at EA93.
    public string Glyph
    {
        get
        {
            int step = Math.Clamp(Percent / 10, 0, 10);
            if (IsCharging) return step == 10 ? "" : ((char)(0xE85A + step)).ToString();
            return step == 10 ? "" : ((char)(0xE850 + step)).ToString();
        }
    }

    public string ToolTipText => !HasBattery ? ""
        : IsCharging ? $"Battery: {Percent}% (charging)"
        : IsPluggedIn ? $"Battery: {Percent}% (plugged in)"
        : $"Battery: {Percent}% remaining";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Refresh()
    {
        if (!GetSystemPowerStatus(out var s)) return;

        HasBattery = (s.BatteryFlag & BATTERY_FLAG_NO_BATTERY) == 0 && s.BatteryFlag != BATTERY_FLAG_UNKNOWN;
        Percent = s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : 0;
        IsPluggedIn = s.ACLineStatus == 1;
        IsCharging = (s.BatteryFlag & BATTERY_FLAG_CHARGING) != 0;

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    public void Dispose() => _poll.Stop();

    private const byte BATTERY_FLAG_CHARGING = 8, BATTERY_FLAG_NO_BATTERY = 128, BATTERY_FLAG_UNKNOWN = 255;

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}
