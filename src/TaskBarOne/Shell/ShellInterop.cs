using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskBarOne.Shell;

/// <summary>Small wrappers over the Windows shell: item names, icons and shortcut properties.</summary>
internal static class ShellInterop
{
    /// <summary>The parsing name Windows uses for an installed app by its AppUserModelID.</summary>
    public static string AppsFolderPath(string aumid) => $@"shell:AppsFolder\{aumid}";

    public static string? GetDisplayName(string parsingName)
    {
        try
        {
            var item = CreateItem<IShellItem>(parsingName);
            item.GetDisplayName(SIGDN_NORMALDISPLAY, out string name);
            return name;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The shell's icon for a file, shortcut or app, with transparency intact.</summary>
    public static ImageSource? GetIcon(string parsingName, int px)
    {
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            var factory = CreateItem<IShellItemImageFactory>(parsingName);
            if (factory.GetImage(new SIZE { cx = px, cy = px }, SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK, out hbmp) != 0)
                return null;
            return FromHBitmap(hbmp);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
        }
    }

    /// <summary>A shortcut's target, arguments and AppUserModelID (any may be empty).</summary>
    public static (string Target, string Arguments, string Aumid) ReadShortcut(string lnkPath)
    {
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            SHGetPropertyStoreFromParsingName(lnkPath, IntPtr.Zero, GPS_DEFAULT, ref iid, out var store);
            try
            {
                return (ReadString(store, PKEY_Link_TargetParsingPath),
                        ReadString(store, PKEY_Link_Arguments),
                        ReadString(store, PKEY_AppUserModel_ID));
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }
        catch
        {
            return ("", "", "");
        }
    }

    /// <summary>
    /// An app's recent items, as its jump list shows them. Needs the app's AppUserModelID;
    /// apps without one have no list Windows will hand out.
    /// </summary>
    public static List<(string Name, string Path)> GetRecentItems(string aumid, int max)
    {
        var items = new List<(string, string)>();
        if (string.IsNullOrEmpty(aumid)) return items;

        try
        {
            var lists = (IApplicationDocumentLists)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("86bec222-30f2-47e0-9f25-60d11cd75c28"))!)!;
            lists.SetAppID(aumid);

            var arrayIid = typeof(IObjectArray).GUID;
            if (lists.GetList(ADLT_RECENT, (uint)max, ref arrayIid, out object o) != 0) return items;

            var array = (IObjectArray)o;
            array.GetCount(out uint count);
            var itemIid = typeof(IShellItem).GUID;
            for (uint i = 0; i < count && items.Count < max; i++)
            {
                // One unreadable entry (a file on a drive that's gone) used to lose the whole list.
                try
                {
                    array.GetAt(i, ref itemIid, out object entry);
                    if (entry is not IShellItem item) continue;
                    item.GetDisplayName(SIGDN_NORMALDISPLAY, out string name);
                    item.GetDisplayName(SIGDN_DESKTOPABSOLUTEPARSING, out string path);
                    items.Add((name, path));
                }
                catch (COMException) { }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // No list for this app.
        }
        return items;
    }

    internal static string ReadString(IPropertyStore store, PROPERTYKEY key)
    {
        var pv = new PROPVARIANT();
        try
        {
            store.GetValue(ref key, out pv);
            return pv.vt == VT_LPWSTR ? Marshal.PtrToStringUni(pv.p) ?? "" : "";
        }
        finally
        {
            PropVariantClear(ref pv);
        }
    }

    private static T CreateItem<T>(string parsingName)
    {
        var iid = typeof(T).GUID;
        SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out object obj);
        return (T)obj;
    }

    // Read the bitmap as top-down BGRA; the usual CreateBitmapSourceFromHBitmap drops alpha.
    private static BitmapSource? FromHBitmap(IntPtr hbmp)
    {
        if (GetObject(hbmp, Marshal.SizeOf<BITMAP>(), out BITMAP bm) == 0) return null;

        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        var info = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h,
            biPlanes = 1,
            biBitCount = 32,
        };
        var pixels = new byte[w * h * 4];
        IntPtr dc = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(dc, hbmp, 0, (uint)h, pixels, ref info, 0) == 0) return null;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }

        // Icons usually come back with straight alpha, thumbnails premultiplied. Treating straight alpha as
        // premultiplied leaves a bright fringe on soft edges, so pick the format from the pixels themselves:
        // any colour channel brighter than its alpha can only be straight.
        var format = IsStraightAlpha(pixels) ? PixelFormats.Bgra32 : PixelFormats.Pbgra32;
        var source = BitmapSource.Create(w, h, 96, 96, format, null, pixels, w * 4);
        source.Freeze();
        return source;
    }

    private static bool IsStraightAlpha(byte[] bgra)
    {
        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte a = bgra[i + 3];
            if (a < 255 && (bgra[i] > a || bgra[i + 1] > a || bgra[i + 2] > a)) return true;
        }
        return false;
    }

    private const uint SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;
    private const int ADLT_RECENT = 0;

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        [PreserveSig]
        int GetList(int listType, uint itemsDesired, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }
    private const int SIIGBF_BIGGERSIZEOK = 0x1, SIIGBF_ICONONLY = 0x4;
    private const int GPS_DEFAULT = 0;
    private const ushort VT_LPWSTR = 31;

    private static readonly PROPERTYKEY PKEY_AppUserModel_ID = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    private static readonly PROPERTYKEY PKEY_Link_TargetParsingPath = new(new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);
    private static readonly PROPERTYKEY PKEY_Link_Arguments = new(new Guid("436F2667-14E2-4FEB-B30A-146C53B5B674"), 100);

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
        public PROPERTYKEY(Guid f, uint p) { fmtid = f; pid = p; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPVARIANT
    {
        public ushort vt, r1, r2, r3;
        public IntPtr p, p2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType, bmWidth, bmHeight, bmWidthBytes;
        public ushort bmPlanes, bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PROPERTYKEY pkey);
        void GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        void SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);
        void Commit();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHGetPropertyStoreFromParsingName(string pszPath, IntPtr pbc, int flags, ref Guid riid,
        out IPropertyStore ppv);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr h, int c, out BITMAP pv);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[] bits,
        ref BITMAPINFOHEADER bmi, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr ho);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
}
