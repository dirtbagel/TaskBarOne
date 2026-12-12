using System.Runtime.InteropServices;

namespace TaskBarOne.Widgets;

/// <summary>
/// GPU load the way Task Manager works it out, so it works with any vendor: the "GPU Engine" counters give
/// each process's share of each engine; adding processes up per engine and taking the busiest engine gives
/// the overall figure.
/// </summary>
internal sealed class GpuUsage : IDisposable
{
    private const string CounterPath = @"\GPU Engine(*)\Utilization Percentage";
    private readonly IntPtr _query, _counter;
    private readonly Dictionary<string, double> _engines = [];

    private GpuUsage(IntPtr query, IntPtr counter)
    {
        _query = query;
        _counter = counter;
    }

    /// <summary>Null when the counters aren't available (no GPU driver support, or counters disabled).</summary>
    public static GpuUsage? TryCreate()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out var query) != 0) return null;
        if (PdhAddEnglishCounter(query, CounterPath, IntPtr.Zero, out var counter) != 0)
        {
            PdhCloseQuery(query);
            return null;
        }
        PdhCollectQueryData(query); // a rate needs two samples; this is the first
        return new GpuUsage(query, counter);
    }

    /// <summary>Percent busy since the last call, or null if it couldn't be read.</summary>
    public double? Read()
    {
        if (PdhCollectQueryData(_query) != 0) return null;

        uint size = 0;
        int result = PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE, ref size, out _, IntPtr.Zero);
        if (result == 0) return 0; // no engines at all
        if (result != PDH_MORE_DATA) return null;

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE, ref size, out uint count, buffer) != 0) return null;

            // Instance names look like "pid_1234_luid_0x0_0xD1A5_phys_0_eng_3_engtype_3D": everything from
            // "luid" on names the engine.
            _engines.Clear();
            int stride = Marshal.SizeOf<Item>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(buffer + i * stride);
                if (item.Status > 1 || item.Value <= 0) continue; // not valid / new data
                string name = Marshal.PtrToStringUni(item.Name) ?? "";
                int at = name.IndexOf("_luid_", StringComparison.Ordinal);
                string engine = at >= 0 ? name[at..] : name;
                _engines[engine] = _engines.GetValueOrDefault(engine) + item.Value;
            }
            return _engines.Count == 0 ? 0 : Math.Min(100, _engines.Values.Max());
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose() => PdhCloseQuery(_query);

    private const uint PDH_FMT_DOUBLE = 0x200;
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);

    // PDH_FMT_COUNTERVALUE_ITEM_W: name, then a status and an 8-byte-aligned double.
    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
    private static extern int PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize,
                                                          out uint itemCount, IntPtr items);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr query);
}
