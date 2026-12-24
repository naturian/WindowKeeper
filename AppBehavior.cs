namespace WindowKeeper;

// The choices offered per application. The settings file can express more
// combinations; those are shown as they are and stay untouched until the
// user picks something else.
internal enum AppBehavior
{
    SharedPosition,
    Center,
    Ignore,
    HiddenTitles,
    Default,
}

internal static class AppBehaviors
{
    public static AppBehavior Of(WindowRule rule) => rule.Mode switch
    {
        "center" => AppBehavior.Center,
        "ignore" => AppBehavior.Ignore,
        _ when rule.IgnoreTitle => AppBehavior.SharedPosition,
        _ when rule.HashTitle => AppBehavior.HiddenTitles,
        _ => AppBehavior.Default,
    };

    public static void Apply(WindowRule rule, AppBehavior behavior)
    {
        rule.Mode = behavior switch
        {
            AppBehavior.Center => "center",
            AppBehavior.Ignore => "ignore",
            _ => "normal",
        };
        rule.IgnoreTitle = behavior == AppBehavior.SharedPosition;
        rule.HashTitle = behavior == AppBehavior.HiddenTitles;
    }

    // Rarely used behaviors are offered only where they are already in use.
    public static IReadOnlyList<AppBehavior> ChoicesFor(WindowRule rule)
    {
        List<AppBehavior> choices = [AppBehavior.SharedPosition, AppBehavior.Center, AppBehavior.Ignore];
        AppBehavior current = Of(rule);
        if (!choices.Contains(current))
            choices.Add(current);
        return choices;
    }

    public static string Label(AppBehavior behavior) => Loc.T("Behavior." + behavior);
}
