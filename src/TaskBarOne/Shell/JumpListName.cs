using System.Text;

namespace TaskBarOne.Shell;

/// <summary>The name of the file Windows keeps an app's own menu entries in: a checksum of the app's ID.</summary>
internal static class JumpListName
{
    private static readonly ulong[] Table = MakeTable();

    public static string For(string appId)
    {
        ulong crc = ulong.MaxValue;
        foreach (byte b in Encoding.Unicode.GetBytes(appId.ToUpperInvariant()))
            crc = Table[(byte)crc ^ b] ^ (crc >> 8);
        return $"{crc:x}.customDestinations-ms";
    }

    private static ulong[] MakeTable()
    {
        var table = new ulong[256];
        for (uint i = 0; i < 256; i++)
        {
            ulong v = i;
            for (int bit = 0; bit < 8; bit++) v = (v & 1) != 0 ? (v >> 1) ^ 0x92C64265D32139A4 : v >> 1;
            table[i] = v;
        }
        return table;
    }
}
