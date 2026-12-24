namespace WindowKeeper;

// Maintenance operations on the stored positions. Each profile dictionary is
// modified in place, because the active one is referenced elsewhere.
internal static class ProfileStore
{
    // Combines profiles that describe the same monitor configuration. For
    // windows known to several of them, the most recently used position wins.
    public static bool MergeEquivalentProfiles(Dictionary<string, Dictionary<string, Placement>> profiles)
    {
        bool changed = false;
        foreach (var (name, profile) in profiles.ToList())
        {
            string normalized = DisplayTopology.NormalizeKey(name);
            if (normalized == name)
                continue;

            changed = true;
            profiles.Remove(name);
            if (!profiles.TryGetValue(normalized, out Dictionary<string, Placement>? target))
            {
                profiles[normalized] = profile;
                continue;
            }
            foreach (var (key, placement) in profile)
                KeepNewest(target, key, placement);
        }
        return changed;
    }

    // Applies title rules to entries stored before the rule existed, so that
    // hidden titles do not linger on disk until the entries expire.
    public static bool ApplyTitleRules(
        Dictionary<string, Dictionary<string, Placement>> profiles,
        Func<string, WindowRule?> ruleFor)
    {
        bool changed = false;
        foreach (Dictionary<string, Placement> profile in profiles.Values)
        {
            foreach (var (key, placement) in profile.ToList())
            {
                string stored = WindowKey.ApplyRule(key, ruleFor(WindowKey.ProcessOf(key)));
                if (stored == key)
                    continue;
                changed = true;
                profile.Remove(key);
                KeepNewest(profile, stored, placement);
            }
        }
        return changed;
    }

    // Drops entries that have not been used in a long time; entries from
    // files predating the LastUsed field get a fresh grace period. The active
    // profile stays even when empty: removing it would detach it from the
    // store, and nothing recorded afterwards would reach the disk.
    public static void Prune(
        Dictionary<string, Dictionary<string, Placement>> profiles,
        int maxAgeDays,
        string? activeProfile = null)
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddDays(-maxAgeDays);
        foreach (var (name, profile) in profiles.ToList())
        {
            foreach (var (key, placement) in profile.ToList())
            {
                if (placement.LastUsed == default)
                    placement.LastUsed = DateTimeOffset.UtcNow;
                else if (placement.LastUsed < cutoff)
                    profile.Remove(key);
            }
            if (profile.Count == 0 && name != activeProfile)
                profiles.Remove(name);
        }
    }

    private static void KeepNewest(Dictionary<string, Placement> profile, string key, Placement placement)
    {
        if (!profile.TryGetValue(key, out Placement? existing) || existing.LastUsed < placement.LastUsed)
            profile[key] = placement;
    }
}
