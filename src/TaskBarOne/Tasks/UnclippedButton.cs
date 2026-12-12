using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TaskBarOne.Tasks;

// WPF clips an element to its layout slot when it has a LayoutTransform or is larger than the slot. Either would
// cut off magnified icons at the dock's edge, so the app button and its tile skip that clip.

/// <summary>An app button whose grow-in LayoutTransform doesn't clip its content.</summary>
public class UnclippedButton : Button
{
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => ClipToBounds ? base.GetLayoutClip(layoutSlotSize) : null;
}

/// <summary>An app tile that isn't clipped when the pill's outline leaves it slightly less room than its height.</summary>
public class UnclippedGrid : Grid
{
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => ClipToBounds ? base.GetLayoutClip(layoutSlotSize) : null;
}
