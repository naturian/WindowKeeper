using System.Runtime.CompilerServices;
using WindowKeeper;

namespace WindowKeeper.Tests;

internal static class TestEnvironment
{
    // Keeps test runs out of the developer's real settings, positions and log.
    [ModuleInitializer]
    internal static void RedirectUserData()
    {
        string root = Path.Combine(Path.GetTempPath(), "WindowKeeperTests-" + Environment.ProcessId);
        AppPaths.DataDirectory = Path.Combine(root, "Data");
        AppPaths.LogDirectory = Path.Combine(root, "Logs");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        };
    }

    internal static string CreateDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "WindowKeeper Tests " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
