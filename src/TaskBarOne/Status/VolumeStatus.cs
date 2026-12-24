using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TaskBarOne.Status;

/// <summary>The default output device's volume and mute state, kept live through Core Audio callbacks.</summary>
public sealed class VolumeStatus : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly IMMDeviceEnumerator? _enumerator;
    private readonly DeviceWatcher _deviceWatcher;
    private readonly VolumeWatcher _volumeWatcher;
    private IAudioEndpointVolume? _endpoint;

    public VolumeStatus()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _deviceWatcher = new DeviceWatcher(this);
        _volumeWatcher = new VolumeWatcher(this);

        try
        {
            _enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
            _enumerator.RegisterEndpointNotificationCallback(_deviceWatcher);
        }
        catch (Exception ex)
        {
            Log.Error("Core Audio unavailable", ex);
        }

        BindDefaultDevice();
    }

    public bool HasDevice => _endpoint is not null;
    public int Percent { get; private set; }
    public bool IsMuted { get; private set; }

    public string Glyph => GlyphFor(Percent, !HasDevice || IsMuted);

    // Segoe Fluent Icons: muted, then 0 / 1 / 2 / 3 waves.
    internal static string GlyphFor(int percent, bool muted) => muted ? "\uE74F"
        : percent == 0 ? "\uE992"
        : percent < 34 ? "\uE993"
        : percent < 67 ? "\uE994"
        : "\uE995";

    public string ToolTipText => !HasDevice ? "No audio output" : IsMuted ? $"Muted ({Percent}%)" : $"Volume: {Percent}%";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Adjust(int deltaPercent)
    {
        if (_endpoint is null) return;
        try
        {
            float level = Math.Clamp((Percent + deltaPercent) / 100f, 0f, 1f);
            var ctx = Guid.Empty;
            _endpoint.SetMasterVolumeLevelScalar(level, ref ctx);
            if (IsMuted && deltaPercent > 0) _endpoint.SetMute(false, ref ctx);
        }
        catch (COMException ex)
        {
            Log.Error("Couldn't change volume", ex);
        }
    }

    public void ToggleMute()
    {
        if (_endpoint is null) return;
        try
        {
            var ctx = Guid.Empty;
            _endpoint.SetMute(!IsMuted, ref ctx);
        }
        catch (COMException ex)
        {
            Log.Error("Couldn't toggle mute", ex);
        }
    }

    /// <summary>After sleep the device can be a new one with no word of it, and the old one no longer answers.</summary>
    public void Rebind() => BindDefaultDevice();

    public void Dispose()
    {
        try
        {
            _endpoint?.UnregisterControlChangeNotify(_volumeWatcher);
            _enumerator?.UnregisterEndpointNotificationCallback(_deviceWatcher);
        }
        catch (COMException) { }
    }

    private void BindDefaultDevice()
    {
        try
        {
            _endpoint?.UnregisterControlChangeNotify(_volumeWatcher);
        }
        catch (COMException) { }
        _endpoint = null;

        try
        {
            if (_enumerator is not null
                && _enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device) == 0)
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object o);
                _endpoint = (IAudioEndpointVolume)o;
                _endpoint.RegisterControlChangeNotify(_volumeWatcher);
            }
        }
        catch (COMException ex)
        {
            Log.Error("Couldn't open the default audio device", ex);
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_endpoint is not null)
        {
            try
            {
                _endpoint.GetMasterVolumeLevelScalar(out float level);
                _endpoint.GetMute(out bool muted);
                Percent = (int)Math.Round(level * 100);
                IsMuted = muted;
            }
            catch (COMException) { }
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    // Core Audio calls back on its own threads.
    private void OnVolumeNotify() => _dispatcher.BeginInvoke(Refresh);
    private void OnDefaultDeviceChanged() => _dispatcher.BeginInvoke(BindDefaultDevice);

    private const int CLSCTX_ALL = 23;

    internal enum EDataFlow { Render, Capture, All }
    internal enum ERole { Console, Multimedia, Communications }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY { public Guid fmtid; public uint pid; }

    internal sealed class VolumeWatcher(VolumeStatus owner) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr notifyData)
        {
            owner.OnVolumeNotify();
            return 0;
        }
    }

    internal sealed class DeviceWatcher(VolumeStatus owner) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string deviceId, int newState) => 0;
        public int OnDeviceAdded(string deviceId) => 0;
        public int OnDeviceRemoved(string deviceId) => 0;

        public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
        {
            if (flow == EDataFlow.Render && role == ERole.Multimedia) owner.OnDefaultDeviceChanged();
            return 0;
        }

        public int OnPropertyValueChanged(string deviceId, PROPERTYKEY key) => 0;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? defaultDeviceId);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PROPERTYKEY key);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
        void SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        void GetMasterVolumeLevel(out float levelDb);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float levelDb, ref Guid eventContext);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        void GetChannelVolumeLevel(uint channel, out float levelDb);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr notifyData);
    }
}
