using System.Windows;

namespace TaskBarOne.Widgets;

/// <summary>
/// A small live tile on the main bar. One exists only while it's switched on; Start and Stop follow whether
/// the bar is on screen, so a hidden bar samples nothing. Dispose frees whatever Start set up.
/// </summary>
public interface IWidget : IDisposable
{
    FrameworkElement Tile { get; }

    /// <summary>More detail, shown in a flyout while the tile is hovered; null for none.</summary>
    FrameworkElement? Details { get; }

    void Start();
    void Stop();
}
