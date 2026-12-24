namespace WindowKeeper;

internal static class WindowTrackingPolicy
{
    public static int NextAvailableSlot(IEnumerable<int> occupiedSlots)
    {
        HashSet<int> occupied = [.. occupiedSlots.Where(slot => slot >= 0)];
        int slot = 0;
        while (occupied.Contains(slot))
            slot++;
        return slot;
    }

    public static bool SameWindowFamily(string firstKey, string secondKey) =>
        string.Equals(
            WindowKey.FamilyPrefix(firstKey),
            WindowKey.FamilyPrefix(secondKey),
            StringComparison.Ordinal);

    // Among open windows sharing a key, the one at the saved position is the
    // primary window. Z-order says nothing about it: a cascaded window is
    // usually the topmost one.
    public static IEnumerable<T> PrimaryFirst<T>(
        IEnumerable<T> windows, Func<T, Placement> placementOf, Placement? saved) =>
        saved == null
            ? windows
            : windows.OrderBy(window =>
            {
                Placement placement = placementOf(window);
                return Math.Abs((long)placement.X - saved.X) + Math.Abs((long)placement.Y - saved.Y);
            });

    // Marks the current position as "not chosen by the user": Windows moved
    // the window during a display change, or it was found already open. Such a
    // position must not replace a saved one until the window is moved again.
    // Changes within the settling time still count as part of the disruption.
    public static void Protect(TrackedWindow entry, long now, int settlingMs)
    {
        entry.Baseline = entry.Last;
        entry.SettledAt = now + settlingMs;
        entry.AssignedTarget = null;
    }

    public static void Observe(TrackedWindow entry, Placement current, long now)
    {
        if (entry.Baseline != null)
        {
            if (now < entry.SettledAt)
                entry.Baseline = current;
            else if (Differs(entry.Baseline, current))
                entry.Baseline = null;
        }
        entry.Last = current;
    }

    // Whether a still open window has a position worth flushing to the store.
    public static bool NeedsFlush(
        IDictionary<string, Placement> saved, TrackedWindow entry, long now)
    {
        bool known = saved.TryGetValue(entry.Key, out Placement? current);
        if (entry.Baseline != null && (known || now < entry.SettledAt))
            return false;
        return !known || Differs(current!, entry.Last);
    }

    public static bool TryRemember(
        IDictionary<string, Placement> saved,
        TrackedWindow entry,
        DateTimeOffset timestamp)
    {
        if (entry.CascadeSlot != 0)
            return false;

        if (entry.Baseline != null && saved.TryGetValue(entry.Key, out Placement? existing))
        {
            existing.LastUsed = timestamp; // still in use, so it must not expire
            return false;
        }

        entry.Last.LastUsed = timestamp;
        saved[entry.Key] = entry.Last;
        return true;
    }

    public static bool Differs(Placement a, Placement b) =>
        a.X != b.X || a.Y != b.Y || a.Width != b.Width || a.Height != b.Height || a.Maximized != b.Maximized;
}
