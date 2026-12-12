using TaskBarOne.Settings;

namespace TaskBarOne.Widgets;

/// <summary>Every widget TaskBarOne knows, and the user's order and choices for them.</summary>
public static class WidgetCatalog
{
    public sealed record Info(string Id, string Name, string Description, Func<IWidget> Create);

    public static readonly Info[] All =
    [
        new("system", "System monitor", "RAM, CPU, GPU and ping", () => new SystemMonitorWidget()),
        new("media", "Now playing", "Title and artist, play/pause and next", () => new NowPlayingWidget()),
    ];

    public static Info? Find(string id) => All.FirstOrDefault(i => i.Id == id);

    /// <summary>The saved entries in their saved order, without unknown ones, plus any new widgets (off) at the end.</summary>
    public static List<WidgetEntry> Entries(AppSettings s)
    {
        var entries = s.Widgets.Where(e => Find(e.Id) is not null).DistinctBy(e => e.Id).ToList();
        foreach (var info in All)
            if (!entries.Any(e => e.Id == info.Id)) entries.Add(new WidgetEntry(info.Id));
        return entries;
    }
}
