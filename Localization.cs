using System.Globalization;

namespace WindowKeeper;

// Lightweight two-column string table instead of resx satellite assemblies:
// no resource pipeline, works unchanged with single-file publishing, and
// adding a language is a matter of adding one column.
internal static class Loc
{
    private static int column; // 0 = English, 1 = German

    static Loc() => Initialize("auto");

    public static void Initialize(string? language)
    {
        string effective = string.IsNullOrWhiteSpace(language) || language == "auto"
            ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            : language;
        column = effective.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    public static string T(string key) =>
        Table.TryGetValue(key, out string[]? row) ? row[column] : key;

    public static string F(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);

    private static readonly Dictionary<string, string[]> Table = new(StringComparer.Ordinal)
    {
        // common
        ["Common.Press"] = ["Press", "Drücken"],
        ["Common.Close"] = ["Close", "Schließen"],

        // tray
        ["Tray.Settings"] = ["Settings…", "Einstellungen…"],
        ["Tray.Exit"] = ["Exit", "Beenden"],
        ["Tray.TooltipEnabled"] = ["WindowKeeper", "WindowKeeper"],
        ["Tray.TooltipDisabled"] = ["WindowKeeper – paused", "WindowKeeper – pausiert"],
        ["Tray.BalloonEnabled"] = ["Window positions are remembered again", "Fensterpositionen werden wieder gemerkt"],
        ["Tray.BalloonDisabled"] = ["Paused", "Pausiert"],

        // settings window
        ["Settings.Enable"] = ["Remember window positions", "Fensterpositionen merken"],
        ["Settings.Hotkey"] = ["Toggle with Win+Shift+Z", "Umschalten mit Win+Umschalt+Z"],
        ["Settings.Exceptions"] = ["Exceptions", "Ausnahmen"],
        ["Settings.NoExceptions"] = [
            "None. Every window returns to where it was closed.",
            "Keine. Jedes Fenster öffnet sich dort, wo es geschlossen wurde."],
        ["Settings.AddApp"] = ["Add app", "App hinzufügen"],
        ["Settings.RemoveApp"] = ["Remove {0}", "{0} entfernen"],
        ["Settings.BrowseApp"] = ["Other app…", "Andere App…"],
        ["Settings.BrowseTitle"] = ["Choose an app", "App auswählen"],
        ["Settings.BrowseFilter"] = ["Apps", "Programme"],
        ["Settings.Forget"] = ["Forget positions…", "Positionen vergessen…"],
        ["Settings.ForgetCurrent"] = ["For the current monitor setup", "Für die aktuelle Monitoranordnung"],
        ["Settings.ForgetAll"] = ["For all monitor setups", "Für alle Monitoranordnungen"],
        ["Settings.About"] = ["Version {0} · About", "Version {0} · Info"],
        ["Forget.CurrentConfirm"] = [
            "Forget all positions for the current monitor setup?",
            "Alle Positionen für die aktuelle Monitoranordnung vergessen?"],
        ["Forget.AllConfirm"] = [
            "Forget all positions for every monitor setup?",
            "Alle Positionen für jede Monitoranordnung vergessen?"],
        ["Behavior.SharedPosition"] = ["One position for all windows", "Eine Position für alle Fenster"],
        ["Behavior.Center"] = ["Always center", "Immer zentrieren"],
        ["Behavior.Ignore"] = ["Leave alone", "Nicht anfassen"],
        ["Behavior.HiddenTitles"] = ["Hide window titles", "Fenstertitel verbergen"],
        ["Behavior.Default"] = ["Remember each window", "Jedes Fenster merken"],

        // about dialog
        ["About.Title"] = ["About WindowKeeper", "Über WindowKeeper"],
        ["About.Tagline"] = [
            "Remembers and restores Windows window positions. No telemetry is collected.",
            "Merkt sich Fensterpositionen und stellt sie wieder her. Es werden keine Telemetriedaten erhoben."],
        ["About.CheckUpdates"] = ["Check for updates", "Nach Updates suchen"],
        ["About.Checking"] = ["Checking…", "Wird geprüft…"],
        ["About.UpToDate"] = ["You are up to date.", "Alles aktuell."],
        ["About.UpdateAvailable"] = ["Version {0} is available.", "Version {0} ist verfügbar."],
        ["About.UpdatePrompt"] = [
            "WindowKeeper {0} is available. Open the release page?",
            "WindowKeeper {0} ist verfügbar. Release-Seite öffnen?"],
        ["About.UpdateTitle"] = ["WindowKeeper update", "WindowKeeper-Update"],
        ["About.UpdateFailed"] = ["Update check failed.", "Update-Prüfung fehlgeschlagen."],
        ["About.ReportProblem"] = ["Report a problem", "Problem melden"],
        ["About.OpenData"] = ["Open data folder", "Datenordner öffnen"],
        ["About.OpenLogs"] = ["Open logs", "Logs öffnen"],
        ["About.CopyDiagnostics"] = ["Copy diagnostics", "Diagnose kopieren"],

        // installer / arguments
        ["Install.Failed"] = ["Installation failed:", "Installation fehlgeschlagen:"],
        ["Install.UninstallFailed"] = ["Uninstall failed:", "Deinstallation fehlgeschlagen:"],
        ["Args.Unknown"] = [
            "Unknown argument: {0}\r\n\r\nSupported arguments:\r\n" +
                "--install     register and start the logon task\r\n" +
                "--uninstall   stop WindowKeeper and remove the task\r\n" +
                "--register-task / --unregister-task   installer integration",
            "Unbekanntes Argument: {0}\r\n\r\nUnterstützte Argumente:\r\n" +
                "--install     Anmeldeaufgabe registrieren und starten\r\n" +
                "--uninstall   WindowKeeper beenden und Aufgabe entfernen\r\n" +
                "--register-task / --unregister-task   Installer-Integration"],
    };
}
