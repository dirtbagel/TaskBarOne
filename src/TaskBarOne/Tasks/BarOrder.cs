namespace TaskBarOne.Tasks;

/// <summary>Working out the order of the icons. On its own so it can be tested.</summary>
internal static class BarOrder
{
    /// <summary>Apps in the same group side by side, at the place of the group's first; everything else stays put.</summary>
    /// <param name="group">The group something is in, or empty.</param>
    public static List<T> Together<T>(IReadOnlyList<T> order, Func<T, string> group)
    {
        var result = new List<T>();
        var done = new HashSet<string>();
        foreach (var item in order)
        {
            string id = group(item);
            if (id.Length == 0) result.Add(item);
            else if (done.Add(id)) result.AddRange(order.Where(o => group(o) == id));
        }
        return result;
    }

    /// <summary>Takes some items out and puts them back, together, before another one; at the end if there's none.</summary>
    public static List<T> Moved<T>(IReadOnlyList<T> order, IReadOnlyList<T> moved, T? before) where T : class
    {
        var rest = order.Where(o => !moved.Contains(o)).ToList();
        int at = before is null ? -1 : rest.IndexOf(before);
        rest.InsertRange(at < 0 ? rest.Count : at, order.Where(moved.Contains));
        return rest;
    }

    /// <summary>What an icon dragged over another should do there.</summary>
    /// <param name="into">How far across the other icon the cursor is, 0 to 1.</param>
    /// <param name="fromLeft">The dragged icon's place is to the left of the other.</param>
    /// <param name="canGroup">The two can become a group.</param>
    public static DragAct Over(double into, bool fromLeft, bool canGroup)
    {
        double across = fromLeft ? into : 1 - into;
        // The middle is for grouping, so changing places waits until the cursor is past it.
        if (across > (canGroup ? 0.72 : 0.5)) return DragAct.Swap;
        return canGroup && across > 0.22 ? DragAct.Group : DragAct.Nothing;
    }
}

internal enum DragAct { Nothing, Swap, Group }
