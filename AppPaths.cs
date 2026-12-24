namespace WindowKeeper;

// Single place for on-disk locations, so tests never touch the real user data.
internal static class AppPaths
{
    internal static string DataDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowKeeper");

    internal static string LogDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WindowKeeper", "Logs");

    internal static string PositionsPath => Path.Combine(DataDirectory, "positions.json");

    internal static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    internal static string LogPath => Path.Combine(LogDirectory, "windowkeeper.log");
}
