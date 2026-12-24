using System.ComponentModel;
using System.Diagnostics;

namespace WindowKeeper;

internal static class WindowCatalog
{
    // Applications that currently have a window WindowKeeper would handle.
    public static IReadOnlyList<OpenApp> Capture()
    {
        var apps = new Dictionary<string, OpenApp>(StringComparer.OrdinalIgnoreCase);
        Win32.EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!KeeperContext.IsNormalWindow(hwnd))
                    return true;
                uint threadId = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
                if (threadId == 0)
                    return true;
                using Process process = Process.GetProcessById((int)pid);
                if (!apps.ContainsKey(process.ProcessName))
                    apps[process.ProcessName] = new OpenApp(process.ProcessName, DisplayName(process));
            }
            catch
            {
                // Protected or already closed windows are expected here.
            }
            return true;
        }, IntPtr.Zero);

        return apps.Values
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string DisplayName(Process process)
    {
        try
        {
            string? description = process.MainModule?.FileVersionInfo.FileDescription?.Trim();
            return string.IsNullOrEmpty(description) ? process.ProcessName : description;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return process.ProcessName;
        }
    }
}
