using System.Windows.Media;
using System.Windows.Media.Imaging;
using TaskBarOne.Shell;

namespace TaskBarOne.Tasks;

/// <summary>
/// The exact sizes, in device pixels, the bars draw app icons at: one per differently scaled bar. Asking the shell
/// for exactly these lets apps supply their own small artwork instead of a shrunken large icon.
/// </summary>
internal static class IconSizes
{
    /// <summary>Largest first. A new array only when the sizes really change, so holders can compare by reference.</summary>
    public static int[] Current { get; private set; } = [32];

    public static void Set(IEnumerable<int> sizes)
    {
        int[] wanted = sizes.Distinct().OrderDescending().ToArray();
        if (wanted.Length > 0 && !wanted.SequenceEqual(Current)) Current = wanted;
    }

    /// <summary>
    /// The icon at the largest size, with the app's own artwork for the other bars' sizes kept beside it. (They used
    /// to get the largest one shrunk, which is softer.)
    /// </summary>
    public static ImageSource? Load(string parsingName)
    {
        var largest = ShellInterop.GetIcon(parsingName, Current[0]);
        if (largest is BitmapSource main)
        {
            foreach (int px in Current.Skip(1))
                if (ShellInterop.GetIcon(parsingName, px) is BitmapSource exact) CrispIcon.Supply(main, px, exact);
        }
        return largest;
    }
}
