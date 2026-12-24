using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace TaskBarOne.Shell;

/// <summary>One thing an app offers in its taskbar menu, such as "New private window".</summary>
internal sealed record JumpAction(string Name, string Description, string Program, string Arguments, string Folder)
{
    public void Run()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Program, Arguments) { UseShellExecute = true, WorkingDirectory = Folder })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't run the menu action '{Name}'", ex);
        }
    }
}

/// <summary>
/// The actions apps give Windows for their taskbar menu ("tasks"). Windows has no way to ask for another app's, so this
/// reads the small file it keeps them in. The layout isn't documented: anything unexpected ends the reading, and
/// the menu simply has fewer entries.
/// </summary>
internal static class JumpList
{
    private const int Most = 10;
    private const int Named = 0, Known = 1, Tasks = 2; // the kinds of group in the file; only the last is wanted
    private static readonly Guid ShellLink = new("00021401-0000-0000-C000-000000000046");

    public static List<JumpAction> Actions(string appId)
    {
        var actions = new List<JumpAction>();
        if (appId.Length == 0) return actions;
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Recent), "CustomDestinations", JumpListName.For(appId));
            if (!File.Exists(path)) return actions;
            byte[] bytes;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (file.Length > 4 * 1024 * 1024) return actions;
                bytes = new byte[file.Length];
                file.ReadExactly(bytes);
            }
            var stream = SHCreateMemStream(bytes, (uint)bytes.Length);
            if (stream is null) return actions;
            try
            {
                Read(stream, actions);
            }
            finally
            {
                Marshal.ReleaseComObject(stream);
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidCastException or UnauthorizedAccessException or ArgumentException)
        {
            // Shorter than it says, or laid out some other way: keep what was read.
        }
        return actions;
    }

    private static void Read(IStream stream, List<JumpAction> actions)
    {
        if (Int(stream) != 2) return; // the layout's version
        int groups = Int(stream);
        Int(stream);
        for (int g = 0; g < Math.Min(groups, 20); g++)
        {
            int kind = Int(stream);
            if (kind == Known)
            {
                Int(stream); // "recent" or "frequent": listed from elsewhere, nothing follows
            }
            else if (kind is Named or Tasks)
            {
                if (kind == Named) Bytes(stream, Short(stream) * 2);
                int count = Int(stream);
                for (int i = 0; i < Math.Min(count, 200); i++)
                {
                    var action = Entry(stream);
                    if (kind == Tasks && action is not null && actions.Count < Most) actions.Add(action);
                }
            }
            else
            {
                return;
            }
            if ((uint)Int(stream) != 0xBABFFBAB) return; // every group ends with this mark
        }
    }

    private static JumpAction? Entry(IStream stream)
    {
        // Only ever a shortcut. The class is checked before Windows is asked to make one, and nothing else is made.
        if (new Guid(Bytes(stream, 16)) != ShellLink) throw new InvalidCastException();
        var link = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLink)!)!;
        try
        {
            ((IPersistStream)link).Load(stream);
            var store = (ShellInterop.IPropertyStore)link;
            string name = Plain(ShellInterop.ReadString(store, PKEY_Title));
            var text = new StringBuilder(2048);
            link.GetPath(text, text.Capacity, IntPtr.Zero, 0);
            string program = Environment.ExpandEnvironmentVariables(text.ToString());
            if (name.Length == 0 || program.Length == 0) return null; // a dividing line, or nothing to run

            link.GetArguments(text.Clear(), text.Capacity);
            string arguments = text.ToString();
            link.GetWorkingDirectory(text.Clear(), text.Capacity);
            string folder = text.ToString();
            link.GetDescription(text.Clear(), 1024);
            string description = Plain(text.ToString());
            return new JumpAction(name, description == name ? "" : description, program, arguments, folder);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    // Some names are references into a program's translations: "@C:\…\app.dll,-120".
    private static string Plain(string name)
    {
        if (!name.StartsWith('@')) return name;
        var text = new StringBuilder(512);
        return SHLoadIndirectString(name, text, text.Capacity, IntPtr.Zero) == 0 ? text.ToString() : "";
    }

    private static int Int(IStream s) => BitConverter.ToInt32(Bytes(s, 4));
    private static int Short(IStream s) => BitConverter.ToUInt16(Bytes(s, 2));

    private static byte[] Bytes(IStream stream, int count)
    {
        var bytes = new byte[count];
        IntPtr read = Marshal.AllocCoTaskMem(4);
        try
        {
            stream.Read(bytes, count, read);
            if (Marshal.ReadInt32(read) != count) throw new EndOfStreamException();
        }
        finally
        {
            Marshal.FreeCoTaskMem(read);
        }
        return bytes;
    }

    private static readonly ShellInterop.PROPERTYKEY PKEY_Title = new(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);

    [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistStream
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load(IStream stream);
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int max);
    }

    [DllImport("shlwapi.dll")]
    private static extern IStream? SHCreateMemStream(byte[] bytes, uint size);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder text, int size, IntPtr reserved);
}
