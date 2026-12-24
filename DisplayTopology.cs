using System.Text.RegularExpressions;

namespace WindowKeeper;

// Identifies a monitor configuration by geometry and scaling only.
//
// Device names (\\.\DISPLAY43) are deliberately not part of the key: Windows
// renumbers them on reconnects, driver updates and remote sessions. The work
// area is left out as well, because the taskbar appears later than the display
// itself and would otherwise create short-lived phantom profiles.
internal static partial class DisplayTopology
{
    // Enumerates directly instead of using Screen.AllScreens, whose cache is
    // refreshed only after the display change notification has arrived.
    public static string CurrentKey()
    {
        var displays = new List<(Rectangle Bounds, uint Dpi)>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            (IntPtr monitor, IntPtr _, ref Win32.RECT bounds, IntPtr _) =>
            {
                displays.Add((
                    Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
                    Win32.DpiForMonitor(monitor)));
                return true;
            }, IntPtr.Zero);
        return BuildKey(displays);
    }

    internal static string BuildKey(IEnumerable<(Rectangle Bounds, uint Dpi)> displays) =>
        Join(displays.Select(display =>
            FormattableString.Invariant($"{display.Bounds.Width}x{display.Bounds.Height}") +
            FormattableString.Invariant($"@{display.Bounds.X},{display.Bounds.Y}:dpi={display.Dpi}")));

    // Converts keys written by version 2.4.3 and earlier:
    // \\.\DISPLAY1:5120x1440@0,0:work=0,0,5120x1392:dpi=96
    internal static string NormalizeKey(string key)
    {
        string[] parts = key.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            Match match = LegacyDisplay().Match(parts[i]);
            if (match.Success)
                parts[i] = match.Groups["geometry"].Value + match.Groups["dpi"].Value;
        }
        return Join(parts);
    }

    private static string Join(IEnumerable<string> displays) =>
        string.Join(";", displays.Order(StringComparer.Ordinal));

    [GeneratedRegex(@"^\\\\\.\\[^:]+:(?<geometry>\d+x\d+@-?\d+,-?\d+)(?::work=[^:]*)?(?<dpi>:dpi=\d+)?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex LegacyDisplay();
}
