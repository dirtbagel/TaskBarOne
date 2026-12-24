using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace TaskBarOne.Backdrop;

/// <summary>
/// Windows' blur of what's behind a window, cut to rounded corners of any size (Windows 11). The older blur always
/// fills the whole window, whose corners Windows rounds by a fixed amount, so it couldn't follow a rounder dock.
/// Windows itself does the drawing, so the graphics driver stays out of this process.
/// </summary>
internal sealed class RoundedBlur : IDisposable
{
    private static Compositor? _compositor;
    private static object? _queue; // the compositor needs one on its thread for as long as it lives
    private static bool _unavailable;

    private readonly DesktopWindowTarget _target;
    private readonly SpriteVisual _visual;
    private readonly CompositionRoundedRectangleGeometry _shape;

    private RoundedBlur(IntPtr hwnd)
    {
        int on = 1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, DWMWA_USE_HOSTBACKDROPBRUSH, ref on, sizeof(int)));

        var compositor = _compositor ??= NewCompositor();
        Marshal.ThrowExceptionForHR(compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd, false, out IntPtr target));
        try
        {
            _target = DesktopWindowTarget.FromAbi(target);
        }
        finally
        {
            Marshal.Release(target);
        }
        _shape = compositor.CreateRoundedRectangleGeometry();
        _visual = compositor.CreateSpriteVisual();
        _visual.Brush = compositor.CreateHostBackdropBrush();
        _visual.Clip = compositor.CreateGeometricClip(_shape);
        _target.Root = _visual;
    }

    /// <summary>Null where Windows can't do it, so the caller falls back to the older blur.</summary>
    public static RoundedBlur? TryCreate(IntPtr hwnd)
    {
        if (_unavailable || !IsSupported) return null;
        try
        {
            return new RoundedBlur(hwnd);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't set up the rounded blur; using the older one", ex);
            _unavailable = true;
            return null;
        }
    }

    public static bool IsSupported { get; } = Environment.OSVersion.Version.Build >= 22000;

    /// <summary>Size and corner radius in device pixels; opacity 0–1.</summary>
    public void Shape(int width, int height, double radius, double opacity)
    {
        _visual.Size = _shape.Size = new Vector2(width, height);
        _shape.CornerRadius = new Vector2((float)radius);
        _visual.Opacity = (float)opacity;
    }

    public void Dispose()
    {
        _target.Dispose();
        _visual.Dispose();
        _shape.Dispose();
    }

    private static Compositor NewCompositor()
    {
        if (Windows.System.DispatcherQueue.GetForCurrentThread() is null)
        {
            var options = new DispatcherQueueOptions { Size = Marshal.SizeOf<DispatcherQueueOptions>(), ThreadType = DQTYPE_THREAD_CURRENT };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out IntPtr controller));
            _queue = Windows.System.DispatcherQueueController.FromAbi(controller);
            Marshal.Release(controller);
        }
        return new Compositor();
    }

    private const int DWMWA_USE_HOSTBACKDROPBRUSH = 17, DQTYPE_THREAD_CURRENT = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions { public int Size, ThreadType, ApartmentType; }

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        [PreserveSig]
        int CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
