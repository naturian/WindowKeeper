using Microsoft.Win32;

namespace WindowKeeper;

internal sealed record Theme(
    Color Window, Color Card, Color Border, Color Text, Color SecondaryText,
    Color Accent, Color OnAccent, Color ToggleOff)
{
    private static readonly Theme Light = new(
        Color.FromArgb(243, 243, 243), Color.White, Color.FromArgb(224, 224, 224),
        Color.FromArgb(27, 27, 27), Color.FromArgb(93, 93, 93),
        Color.FromArgb(0, 103, 192), Color.White, Color.FromArgb(128, 128, 128));

    private static readonly Theme Dark = new(
        Color.FromArgb(32, 32, 32), Color.FromArgb(43, 43, 43), Color.FromArgb(62, 62, 62),
        Color.White, Color.FromArgb(200, 200, 200),
        Color.FromArgb(76, 194, 255), Color.Black, Color.FromArgb(158, 158, 158));

    public static Theme Current
    {
        get
        {
            if (SystemInformation.HighContrast)
            {
                return new Theme(
                    SystemColors.Window, SystemColors.Window, SystemColors.WindowText,
                    SystemColors.WindowText, SystemColors.WindowText,
                    SystemColors.Highlight, SystemColors.HighlightText, SystemColors.WindowText);
            }
#pragma warning disable WFO5001
            return Application.IsDarkModeEnabled ? Dark : Light;
#pragma warning restore WFO5001
        }
    }

    // The taskbar has its own light/dark setting, separate from applications.
    public static bool IsTaskbarLight()
    {
        try
        {
            return Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 0) is 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
