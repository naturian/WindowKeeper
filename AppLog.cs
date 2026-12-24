namespace WindowKeeper;

internal static class AppLog
{
    private const long MaxLogBytes = 1_000_000;
    private static readonly object Sync = new();

    public static void Error(object? error)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(AppPaths.LogDirectory);
                if (File.Exists(AppPaths.LogPath) && new FileInfo(AppPaths.LogPath).Length >= MaxLogBytes)
                    File.Move(AppPaths.LogPath, Path.Combine(AppPaths.LogDirectory, "windowkeeper.previous.log"), true);

                File.AppendAllText(AppPaths.LogPath,
                    $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}\r\n{error}\r\n\r\n");
            }
        }
        catch
        {
            // Logging must never bring down the background process.
        }
    }
}
