using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowKeeper;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            return args[0].ToLowerInvariant() switch
            {
                "--install" => Installer.Install(),
                "--uninstall" => Installer.Uninstall(),
                "--register-task" => Installer.RegisterTask(),
                "--unregister-task" => Installer.UnregisterTask(),
                _ => UnknownArgument(args[0]),
            };
        }

        using var singleInstance = new Mutex(true, "WindowKeeper_SingleInstance", out bool first);
        if (!first)
            return 0;
        // Log errors instead of crashing — a background utility must not die
        // because of a single misbehaving window
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => AppLog.Error(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => AppLog.Error(e.ExceptionObject);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
#pragma warning disable WFO5001 // dark mode is marked experimental but stable in practice
        Application.SetColorMode(SystemColorMode.System);
#pragma warning restore WFO5001
        Application.SetDefaultFont(new Font("Segoe UI", 10f));
        Application.Run(new KeeperContext());
        return 0;
    }

    private static int UnknownArgument(string arg)
    {
        MessageBox.Show(Loc.F("Args.Unknown", arg),
            "WindowKeeper", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 1;
    }

}

// Self-installation: registers a scheduled task that starts WindowKeeper at
// logon with highest privileges. Elevated rights are required because e.g.
// Device Manager auto-elevates, and UIPI would otherwise block moving its
// windows. Success is silent — the appearing tray icon is the feedback.
internal static class Installer
{
    private const string LegacyTaskName = "WindowKeeper";
    private static readonly string TaskName = LegacyTaskName + "-" +
        (System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);
    private static readonly string InstallDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowKeeper");
    internal static readonly string InstalledExecutablePath = Path.Combine(InstallDirectory, "WindowKeeper.exe");

    public static int Install() => InstallCore(deployApplication: true, "--install");

    public static int RegisterTask() => InstallCore(deployApplication: false, "--register-task");

    private static int InstallCore(bool deployApplication, string elevationArgument)
    {
        if (!IsElevated())
            return RelaunchElevated(elevationArgument);
        try
        {
            dynamic service = CreateSchedulerService();
            service.Connect();
            dynamic folder = service.GetFolder("\\");
            TryStopTask(folder, TaskName);
            TryStopTask(folder, LegacyTaskName);
            DeleteTaskIfPresent(folder, LegacyTaskName);
            StopCurrentSessionInstances();
            if (deployApplication)
                DeployApplication();
            else
                EnsureRunningFromInstallDirectory();

            dynamic definition = service.NewTask(0);
            definition.RegistrationInfo.Description = "Restores windows to the position they were last closed at.";
            definition.Principal.RunLevel = 1;                    // TASK_RUNLEVEL_HIGHEST
            definition.Settings.DisallowStartIfOnBatteries = false;
            definition.Settings.StopIfGoingOnBatteries = false;
            definition.Settings.ExecutionTimeLimit = "PT0S";      // no time limit
            definition.Settings.MultipleInstances = 2;            // TASK_INSTANCES_IGNORE_NEW
            definition.Settings.StartWhenAvailable = true;
            definition.Settings.RestartCount = 3;
            definition.Settings.RestartInterval = "PT1M";
            dynamic trigger = definition.Triggers.Create(9);      // TASK_TRIGGER_LOGON
            trigger.UserId = Environment.UserDomainName + "\\" + Environment.UserName;
            dynamic action = definition.Actions.Create(0);        // TASK_ACTION_EXEC
            action.Path = InstalledExecutablePath;
            folder.RegisterTaskDefinition(TaskName, definition,
                6 /* TASK_CREATE_OR_UPDATE */, null, null, 3 /* TASK_LOGON_INTERACTIVE_TOKEN */, null);
            folder.GetTask("\\" + TaskName).Run(null);
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            MessageBox.Show(Loc.T("Install.Failed") + "\r\n" + ex.Message,
                "WindowKeeper", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    public static int Uninstall() => UninstallCore(removeInstalledFiles: true, "--uninstall");

    public static int UnregisterTask() => UninstallCore(removeInstalledFiles: false, "--unregister-task");

    private static int UninstallCore(bool removeInstalledFiles, string elevationArgument)
    {
        if (!IsElevated())
            return RelaunchElevated(elevationArgument);
        try
        {
            dynamic service = CreateSchedulerService();
            service.Connect();
            dynamic folder = service.GetFolder("\\");
            TryStopTask(folder, TaskName);
            TryStopTask(folder, LegacyTaskName);
            DeleteTaskIfPresent(folder, TaskName);
            DeleteTaskIfPresent(folder, LegacyTaskName);
            StopCurrentSessionInstances();
            if (removeInstalledFiles)
                CleanupInstalledFiles();
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            MessageBox.Show(Loc.T("Install.UninstallFailed") + "\r\n" + ex.Message,
                "WindowKeeper", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static bool IsElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private static int RelaunchElevated(string argument)
    {
        try
        {
            using Process? child = Process.Start(new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = argument,
                UseShellExecute = true,
                Verb = "runas", // UAC prompt
            });
            if (child is null)
                return 1;
            child.WaitForExit();
            return child.ExitCode;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            return 1; // elevation declined
        }
    }

    private static dynamic CreateSchedulerService()
    {
        Type type = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("Windows Task Scheduler is not available.");
        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Windows Task Scheduler could not be started.");
    }

    private static void TryStopTask(dynamic folder, string taskName)
    {
        try
        {
            folder.GetTask("\\" + taskName).Stop(0);
        }
        catch
        {
            // The task may not exist during a first install or repeated uninstall.
        }
    }

    private static void DeleteTaskIfPresent(dynamic folder, string taskName)
    {
        try
        {
            folder.DeleteTask(taskName, 0);
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x80070002))
        {
            // Deletion is idempotent; a missing task is the desired state.
            // Note: the dynamic COM binder maps 0x80070002 to
            // FileNotFoundException, not COMException — filter on HResult only.
        }
    }

    private static void DeployApplication()
    {
        string sourceDirectory = AppContext.BaseDirectory;
        if (string.Equals(
            Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(InstallDirectory).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Directory.CreateDirectory(InstallDirectory);
        string[] allowedExtensions = [".exe", ".dll", ".json", ".pdb"];
        foreach (string source in Directory.EnumerateFiles(sourceDirectory, "WindowKeeper.*"))
        {
            if (!allowedExtensions.Contains(Path.GetExtension(source), StringComparer.OrdinalIgnoreCase))
                continue;
            File.Copy(source, Path.Combine(InstallDirectory, Path.GetFileName(source)), true);
        }

        if (!File.Exists(InstalledExecutablePath))
            throw new FileNotFoundException("The installed executable was not created.", InstalledExecutablePath);
    }

    private static void EnsureRunningFromInstallDirectory()
    {
        if (!string.Equals(
            Path.GetFullPath(Application.ExecutablePath),
            Path.GetFullPath(InstalledExecutablePath),
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Installer integration is only allowed from '{InstalledExecutablePath}'.");
        }
    }

    private static void StopCurrentSessionInstances()
    {
        int currentSession = Process.GetCurrentProcess().SessionId;
        foreach (Process process in Process.GetProcessesByName("WindowKeeper"))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId)
                    continue;
                try
                {
                    if (process.SessionId != currentSession)
                        continue;
                    process.Kill();
                    process.WaitForExit(5_000);
                }
                catch (Exception ex)
                {
                    AppLog.Error(ex);
                }
            }
        }
    }

    private static void CleanupInstalledFiles()
    {
        if (!Directory.Exists(InstallDirectory))
            return;

        string currentExecutable = Path.GetFullPath(Application.ExecutablePath);
        bool runningFromInstallDirectory = string.Equals(
            currentExecutable, InstalledExecutablePath, StringComparison.OrdinalIgnoreCase);

        if (!runningFromInstallDirectory)
        {
            Directory.Delete(InstallDirectory, true);
            return;
        }

        _ = Process.Start(CreateCleanupCommand(InstallDirectory));
    }

    // Deletes the directory after this process has exited. The command line is
    // built by hand: cmd.exe does not understand the backslash-escaped quotes
    // that ProcessStartInfo.ArgumentList produces, and /s strips exactly the
    // outer pair of quotes.
    internal static ProcessStartInfo CreateCleanupCommand(string directory) => new()
    {
        FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
        Arguments = $"/d /s /c \"ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{directory}\"\"",
        // The directory cannot be removed while it is the current one.
        WorkingDirectory = Environment.SystemDirectory,
        UseShellExecute = false,
        CreateNoWindow = true,
        WindowStyle = ProcessWindowStyle.Hidden,
    };
}

internal sealed class KeeperContext : ApplicationContext
{
    private const int FirstPassMs = 150;
    // Some programs (e.g. MMC) set their position only after the window has
    // been created — hence a second delayed pass.
    private const int SecondPassMs = 700;
    private const int TrackingIntervalMs = 4000;
    // Threshold, minimum lifetime and entry expiry are user-configurable —
    // see the Settings class and settings.json.

    // Displays, taskbar and windows need a moment to settle after a change.
    private const int DisplaySettleMs = 1_500;
    // Windows may keep rearranging windows for a while after that.
    private const int RearrangeGraceMs = 10_000;
    // How long a notification may take that our own hide/show caused.
    private const int OwnShowTimeoutMs = 1_000;

    private readonly Settings settings;
    private readonly HookWindow hook;
    private readonly NotifyIcon tray;
    private ToolStripMenuItem enabledItem = null!;
    private readonly System.Windows.Forms.Timer trackingTimer;
    // Positions are stored per monitor configuration (profile), so that e.g.
    // an ultrawide setup and a TV resolution do not overwrite each other
    private readonly Dictionary<string, Dictionary<string, Placement>> profiles;
    private Dictionary<string, Placement> saved = null!; // active profile
    private string activeProfile = "";
    private readonly Dictionary<IntPtr, TrackedWindow> tracked = new();
    private readonly Dictionary<IntPtr, long> ownShows = new();
    private readonly System.Windows.Forms.Timer displaySettleTimer;
    private readonly Func<string> currentProfileKey;
    private bool displayChanging;
    private bool savePending;
    private bool backupOutdated;
    private Form? openDialog;
    private List<WindowRule> appliedRules;
    private bool enabled;

    public KeeperContext() : this(DisplayTopology.CurrentKey)
    {
    }

    internal KeeperContext(Func<string> profileKeySource)
    {
        currentProfileKey = profileKeySource;
        // SystemEvents raises its events on a thread of its own unless a
        // synchronization context exists when subscribing. All state here
        // belongs to the UI thread.
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext)
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        AtomicJsonFile.DeleteStaleTemporaries(AppPaths.SettingsPath);
        AtomicJsonFile.DeleteStaleTemporaries(AppPaths.PositionsPath);
        settings = Settings.Load();
        appliedRules = CopyRules(settings.Rules);
        Loc.Initialize(settings.Language);
        enabled = settings.Enabled;
        profiles = Load(settings.MaxAgeDays);
        if (ProfileStore.MergeEquivalentProfiles(profiles))
            Save();
        ApplyTitleRules();
        activeProfile = currentProfileKey();
        if (!profiles.TryGetValue(activeProfile, out Dictionary<string, Placement>? activeSaved))
        {
            activeSaved = new Dictionary<string, Placement>();
            profiles[activeProfile] = activeSaved;
        }
        saved = activeSaved;

        hook = new HookWindow();
        hook.WindowCreated += OnWindowCreated;
        hook.WindowDestroyed += OnWindowDestroyed;
        hook.WindowMoved += OnWindowMoved;
        hook.HotkeyToggle += Toggle;

        trackingTimer = new System.Windows.Forms.Timer { Interval = TrackingIntervalMs };
        trackingTimer.Tick += (s, e) => UpdateTracked();
        trackingTimer.Start();
        displaySettleTimer = new System.Windows.Forms.Timer { Interval = DisplaySettleMs };
        displaySettleTimer.Tick += (s, e) => CompleteDisplayChange();

        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Microsoft.Win32.SystemEvents.SessionEnding += OnSessionEnding;
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;

        tray = CreateTray();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        // windows that are already open when WindowKeeper starts (logon race,
        // tool restart) should have their closing position saved as well
        AdoptExistingWindows();

        Application.ApplicationExit += (s, e) => Cleanup();
    }

    private void AdoptExistingWindows()
    {
        if (!IsDisplaySettled())
            return; // repeated once the displays have settled
        var found = new List<(IntPtr Hwnd, string Key, Placement Placement)>();
        try
        {
            Win32.EnumWindows((hwnd, _) =>
            {
                try
                {
                    if (!tracked.ContainsKey(hwnd) && IsNormalWindow(hwnd))
                    {
                        string key = KeyFor(hwnd);
                        var rule = settings.RuleFor(WindowKey.ProcessOf(key));
                        Placement? placement = CurrentPlacement(hwnd);
                        if (placement != null && !IsMode(rule, "ignore") && !IsMode(rule, "center"))
                            found.Add((hwnd, key, placement));
                    }
                }
                catch
                {
                }
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
        }

        foreach (var group in found.GroupBy(window => window.Key))
        {
            foreach (var window in WindowTrackingPolicy.PrimaryFirst(
                group, window => window.Placement, saved.GetValueOrDefault(group.Key)))
            {
                TrackUnpositioned(window.Hwnd, window.Key, RearrangeGraceMs);
            }
        }
    }

    // Tracks a window that WindowKeeper did not place itself. Its present
    // position is only a starting point and must not replace a saved one.
    private void TrackUnpositioned(IntPtr hwnd, string key, int settlingMs)
    {
        bool isNew = !tracked.ContainsKey(hwnd);
        TrackedWindow? entry = Track(hwnd, key);
        if (isNew && entry != null)
            WindowTrackingPolicy.Protect(entry, Environment.TickCount64, settlingMs);
    }

    private static bool IsMode(WindowRule? rule, string mode) =>
        rule != null && string.Equals(rule.Mode, mode, StringComparison.OrdinalIgnoreCase);

    // ---- Profiles per monitor configuration ---------------------------------

    private void OnDisplayChanged(object? sender, EventArgs e) => BeginDisplayChange();

    // From here on, positions read from windows no longer belong to the active
    // profile. Nothing is read or moved until the displays have settled.
    private void BeginDisplayChange()
    {
        displayChanging = true;
        displaySettleTimer.Stop();
        displaySettleTimer.Start();
    }

    // Windows rearranges windows before it announces the change, so every
    // reading of positions has to verify the configuration first.
    private bool IsDisplaySettled()
    {
        if (displayChanging)
            return false;
        if (currentProfileKey() == activeProfile)
            return true;
        BeginDisplayChange();
        return false;
    }

    private void CompleteDisplayChange()
    {
        try
        {
            string profile = currentProfileKey();
            if (profile.Length == 0)
                return; // no display attached; the timer keeps checking

            displaySettleTimer.Stop();
            displayChanging = false;
            // Last positions read before the change still belong to the
            // profile we are leaving.
            RememberTracked();
            Save();

            if (profile != activeProfile)
            {
                activeProfile = profile;
                if (!profiles.TryGetValue(profile, out Dictionary<string, Placement>? profileSaved))
                {
                    profileSaved = new Dictionary<string, Placement>();
                    profiles[profile] = profileSaved;
                }
                saved = profileSaved;
            }

            RefreshTrackedPlacements();
            long now = Environment.TickCount64;
            foreach (TrackedWindow entry in tracked.Values)
                WindowTrackingPolicy.Protect(entry, now, RearrangeGraceMs);
            AdoptExistingWindows(); // windows opened during the change
            UpdateTrayIcon(); // the icon size depends on the scaling
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
        }
    }

    private void OnSessionEnding(object sender, Microsoft.Win32.SessionEndingEventArgs e) =>
        FlushTracked();

    private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock
            or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect
            or Microsoft.Win32.SessionSwitchReason.RemoteDisconnect)
        {
            FlushTracked();
        }
    }

    private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
            FlushTracked();
    }

    private void RefreshTrackedPlacements()
    {
        long now = Environment.TickCount64;
        foreach (var (hwnd, entry) in tracked)
        {
            Placement? placement = CurrentPlacement(hwnd);
            if (placement != null)
                WindowTrackingPolicy.Observe(entry, placement, now);
        }
    }

    // ---- Reacting to new windows --------------------------------------------

    private void OnWindowCreated(IntPtr hwnd)
    {
        // Hiding and re-showing a window makes the shell report it as new.
        // Reacting to that could repeat the correction forever.
        if (ownShows.Remove(hwnd, out long shownAt)
            && Environment.TickCount64 - shownAt < OwnShowTimeoutMs)
        {
            return;
        }
        if (!enabled)
            return;
        // Immediately: the window has only just become visible.
        CorrectImmediately(hwnd);
        // delayed passes as a safety net (MMC repositions itself late)
        Delay(FirstPassMs, () => CheckWindow(hwnd));
        Delay(SecondPassMs, () => CheckWindow(hwnd));
    }

    private void CorrectImmediately(IntPtr hwnd)
    {
        try
        {
            if (!IsDisplaySettled() || !IsNormalWindow(hwnd))
                return;

            // Saved positions apply everywhere — including windows that center
            // themselves or open beyond the threshold. The title may still be
            // generic at this point (MMC sets the console title later) — for
            // top-left openers a unique process|class match resolves the
            // target anyway.
            string key = KeyFor(hwnd);
            var rule = settings.RuleFor(WindowKey.ProcessOf(key));
            if (IsMode(rule, "ignore"))
                return;
            if (IsMode(rule, "center"))
            {
                Center(hwnd, hideDuringMove: true);
                return; // always centered, never remembered
            }
            if (Win32.IsIconic(hwnd) || Win32.IsZoomed(hwnd))
            {
                TrackUnpositioned(hwnd, key, SecondPassMs);
                return;
            }
            if (!Win32.GetWindowRect(hwnd, out var r))
                return;
            bool topLeft = PlacementGeometry.IsNearTopLeft(
                Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                Screen.FromHandle(hwnd).WorkingArea,
                settings.TopLeftThreshold);

            TrackedWindow? entry = Track(hwnd, key);
            if (entry == null)
                return;

            Placement? target = entry.AssignedTarget;
            if (target == null)
            {
                if (!saved.TryGetValue(key, out target) && topLeft)
                {
                    string prefix = WindowKey.FamilyPrefix(key);
                    var matches = saved
                        .Where(e => e.Key.StartsWith(prefix, StringComparison.Ordinal))
                        .Take(2).ToList();
                    if (matches.Count > 1)
                        return; // ambiguous -> the delayed passes will sort it out
                    target = matches.Count == 1 ? matches[0].Value : null;
                }

                if (target != null)
                {
                    target = entry.CascadeSlot == 0
                        ? EnsureVisible(target)
                        : EnsureVisible(PlacementGeometry.Cascade(
                            target, entry.CascadeSlot, settings.CascadeOffset));
                    entry.AssignedTarget = target;
                }
            }

            if (target != null)
            {
                if (target.Maximized)
                    return; // maximizing is handled by the delayed pass
                // Both sides in workspace coordinates; GetWindowRect would
                // differ whenever the taskbar is at the top or left.
                Placement? current = CurrentPlacement(hwnd);
                if (current == null || current.X != target.X || current.Y != target.Y)
                    MoveHidden(hwnd, () => Apply(hwnd, target));
            }
            else if (topLeft)
            {
                Placement? primary = PrimaryMatchingPlacement(hwnd, key);
                if (entry.CascadeSlot > 0 && primary != null)
                {
                    target = EnsureVisible(PlacementGeometry.Cascade(
                        primary, entry.CascadeSlot, settings.CascadeOffset));
                    Apply(hwnd, target);
                }
                else
                {
                    // Unknown first window without its own position management.
                    Center(hwnd, hideDuringMove: true);
                    target = CurrentPlacement(hwnd);
                }
                entry.AssignedTarget = target;
            }
            // track in every case so the closing position gets stored — even
            // for windows we do not (yet) touch
            Track(hwnd, key);
        }
        catch
        {
        }
    }

    private void CheckWindow(IntPtr hwnd)
    {
        if (!enabled)
            return;
        try
        {
            if (!IsDisplaySettled() || !IsNormalWindow(hwnd))
                return;

            string key = KeyFor(hwnd);
            var rule = settings.RuleFor(WindowKey.ProcessOf(key));
            if (IsMode(rule, "ignore"))
                return;
            if (IsMode(rule, "center"))
            {
                Center(hwnd);
                return;
            }
            if (Win32.IsIconic(hwnd) || Win32.IsZoomed(hwnd))
            {
                TrackUnpositioned(hwnd, key, SecondPassMs);
                return;
            }
            if (!Win32.GetWindowRect(hwnd, out var r))
                return;
            bool topLeft = PlacementGeometry.IsNearTopLeft(
                Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                Screen.FromHandle(hwnd).WorkingArea,
                settings.TopLeftThreshold);

            TrackedWindow? entry = Track(hwnd, key);
            if (entry == null)
                return;

            Placement? target = entry.AssignedTarget;
            if (target == null && saved.TryGetValue(key, out var p))
            {
                target = entry.CascadeSlot == 0
                    ? EnsureVisible(p)
                    : EnsureVisible(PlacementGeometry.Cascade(
                        p, entry.CascadeSlot, settings.CascadeOffset));
            }
            else if (target == null && topLeft)
            {
                Placement? primary = PrimaryMatchingPlacement(hwnd, key);
                if (entry.CascadeSlot == 0 || primary == null)
                {
                    Center(hwnd);
                    target = CurrentPlacement(hwnd);
                }
                else
                {
                    target = EnsureVisible(PlacementGeometry.Cascade(
                        primary, entry.CascadeSlot, settings.CascadeOffset));
                }
            }
            if (target != null)
            {
                entry.AssignedTarget = target;
                Apply(hwnd, target);
            }
            Track(hwnd, key);
        }
        catch
        {
        }
    }

    private void OnWindowDestroyed(IntPtr hwnd)
    {
        // Our own hide/show is reported as destroyed as well.
        if (Win32.IsWindow(hwnd) && Win32.IsWindowVisible(hwnd))
            return;
        if (tracked.Remove(hwnd, out var entry) && ShouldRemember(entry))
        {
            Remember(entry);
            Save();
        }
    }

    private Placement? PrimaryMatchingPlacement(IntPtr hwnd, string key) => tracked
        .Where(pair => pair.Key != hwnd && pair.Value.Key == key && Win32.IsWindow(pair.Key))
        .OrderBy(pair => pair.Value.CascadeSlot)
        .Select(pair => pair.Value.Last)
        .FirstOrDefault();

    private static Placement EnsureVisible(Placement placement)
    {
        Point workspaceOffset = Screen.PrimaryScreen?.WorkingArea.Location ?? Point.Empty;
        Rectangle[] workAreas = Screen.AllScreens.Select(screen => screen.WorkingArea).ToArray();
        return PlacementGeometry.EnsureVisible(placement, workAreas, workspaceOffset);
    }

    // ---- Tracking positions -------------------------------------------------

    // Update immediately when a move/resize ends — otherwise the new position
    // would be lost if the window is closed faster than the timer samples
    private void OnWindowMoved(IntPtr hwnd)
    {
        if (tracked.TryGetValue(hwnd, out var entry) && IsDisplaySettled())
        {
            var p = CurrentPlacement(hwnd);
            if (p != null)
            {
                entry.Last = p;
                entry.Baseline = null;
                entry.UserMoved = true; // MOVESIZEEND fires for interactive moves only
            }
        }
    }

    private TrackedWindow? Track(IntPtr hwnd, string key)
    {
        var p = CurrentPlacement(hwnd);
        if (p == null)
            return null;
        if (tracked.TryGetValue(hwnd, out var entry))
        {
            if (!string.Equals(entry.Key, key, StringComparison.Ordinal))
            {
                bool canKeepSlot = WindowTrackingPolicy.SameWindowFamily(entry.Key, key)
                    && !IsSlotOccupied(hwnd, key, entry.CascadeSlot);
                entry.Key = key; // the title may have settled since the first pass
                if (!canKeepSlot)
                    entry.CascadeSlot = NextCascadeSlot(hwnd, key);
                entry.AssignedTarget = null;
            }
            WindowTrackingPolicy.Observe(entry, p, Environment.TickCount64);
            return entry;
        }

        entry = new TrackedWindow
        {
            Key = key,
            Last = p,
            CascadeSlot = NextCascadeSlot(hwnd, key),
            OpenedAt = Environment.TickCount64,
        };
        tracked[hwnd] = entry;
        return entry;
    }

    private int NextCascadeSlot(IntPtr hwnd, string key) =>
        WindowTrackingPolicy.NextAvailableSlot(tracked
            .Where(pair => pair.Key != hwnd
                && pair.Value.Key == key
                && Win32.IsWindow(pair.Key))
            .Select(pair => pair.Value.CascadeSlot));

    private bool IsSlotOccupied(IntPtr hwnd, string key, int slot) => tracked.Any(pair =>
        pair.Key != hwnd
        && pair.Value.Key == key
        && pair.Value.CascadeSlot == slot
        && Win32.IsWindow(pair.Key));

    // Windows worth remembering: anything that already has an entry, was
    // moved or resized by the user, or stayed open beyond the splash-screen
    // lifetime.
    private bool ShouldRemember(TrackedWindow entry) =>
        entry.CascadeSlot == 0
        && (saved.ContainsKey(entry.Key)
            || entry.UserMoved
            || Environment.TickCount64 - entry.OpenedAt >= settings.MinLifetimeMs);

    private void Remember(TrackedWindow entry)
    {
        _ = WindowTrackingPolicy.TryRemember(saved, entry, DateTimeOffset.UtcNow);
    }

    private void RememberTracked()
    {
        foreach (TrackedWindow entry in tracked.Values)
        {
            if (ShouldRemember(entry))
                Remember(entry);
        }
    }

    private void UpdateTracked()
    {
        if (!IsDisplaySettled())
            return;
        bool changed = false;
        long now = Environment.TickCount64;
        foreach (var (hwnd, entry) in tracked.ToList())
        {
            if (!Win32.IsWindow(hwnd))
            {
                tracked.Remove(hwnd);
                if (ShouldRemember(entry))
                {
                    Remember(entry);
                    changed = true;
                }
                continue;
            }
            var p = CurrentPlacement(hwnd);
            if (p != null)
                WindowTrackingPolicy.Observe(entry, p, now);
            // flush open windows into the store as well, so a hard kill of
            // this process (task restart, crash) loses nothing
            if (ShouldRemember(entry) && WindowTrackingPolicy.NeedsFlush(saved, entry, now))
            {
                Remember(entry);
                changed = true;
            }
        }
        if (changed || savePending)
            Save();
    }

    // ---- Moving windows -----------------------------------------------------

    private static void Apply(IntPtr hwnd, Placement p)
    {
        var wp = Win32.WINDOWPLACEMENT.Create();
        if (!Win32.GetWindowPlacement(hwnd, ref wp))
            return;
        wp.rcNormalPosition = new Win32.RECT
        {
            Left = p.X,
            Top = p.Y,
            Right = p.X + p.Width,
            Bottom = p.Y + p.Height,
        };
        wp.showCmd = p.Maximized ? Win32.SW_SHOWMAXIMIZED : Win32.SW_SHOWNORMAL;
        Win32.SetWindowPlacement(hwnd, ref wp);
    }

    private bool Center(IntPtr hwnd, bool hideDuringMove = false)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd))
            return false;
        if (Win32.IsIconic(hwnd) || Win32.IsZoomed(hwnd))
            return false;
        if (!Win32.GetWindowRect(hwnd, out var r))
            return false;

        var window = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        Point target = PlacementGeometry.CenterLocation(
            window, Screen.FromHandle(hwnd).WorkingArea);
        if (!PlacementGeometry.NeedsMove(window, target))
            return false;

        void Move() => Win32.SetWindowPos(hwnd, IntPtr.Zero,
            target.X, target.Y, 0, 0,
            Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        if (hideDuringMove)
            MoveHidden(hwnd, Move);
        else
            Move();
        return true;
    }

    // Hides the window while it moves, so that the open animation plays at
    // the target position.
    private void MoveHidden(IntPtr hwnd, Action move)
    {
        long now = Environment.TickCount64;
        foreach (var (other, shownAt) in ownShows.ToList())
        {
            if (now - shownAt >= OwnShowTimeoutMs)
                ownShows.Remove(other); // the notification never arrived
        }
        ownShows[hwnd] = now;
        Win32.ShowWindow(hwnd, Win32.SW_HIDE);
        try
        {
            move();
        }
        finally
        {
            Win32.ShowWindow(hwnd, Win32.SW_SHOWNA);
        }
    }

    // ---- Helpers ------------------------------------------------------------

    internal static bool IsNormalWindow(IntPtr hwnd)
    {
        if (!Win32.IsWindow(hwnd) || !Win32.IsWindowVisible(hwnd))
            return false;
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId)
            return false;
        long style = Win32.GetWindowLongPtr(hwnd, Win32.GWL_STYLE).ToInt64();
        if ((style & Win32.WS_CAPTION) != Win32.WS_CAPTION)
            return false;
        long exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        if ((exStyle & Win32.WS_EX_TOOLWINDOW) != 0)
            return false;
        return WindowTitle(hwnd).Length > 0;
    }

    private string KeyFor(IntPtr hwnd)
    {
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        string process = "?";
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            process = proc.ProcessName;
        }
        catch
        {
        }
        return WindowKey.Build(process, ClassName(hwnd), WindowTitle(hwnd), settings.RuleFor(process));
    }

    private static Placement? CurrentPlacement(IntPtr hwnd)
    {
        var wp = Win32.WINDOWPLACEMENT.Create();
        if (!Win32.GetWindowPlacement(hwnd, ref wp))
            return null;
        var r = wp.rcNormalPosition;
        int width = r.Right - r.Left;
        int height = r.Bottom - r.Top;
        if (width <= 0 || height <= 0)
            return null;
        bool max = wp.showCmd == Win32.SW_SHOWMAXIMIZED
            || (wp.showCmd == Win32.SW_SHOWMINIMIZED && (wp.flags & Win32.WPF_RESTORETOMAXIMIZED) != 0);
        return new Placement
        {
            X = r.Left,
            Y = r.Top,
            Width = width,
            Height = height,
            Maximized = max,
        };
    }

    private static string WindowTitle(IntPtr hwnd)
    {
        int length = Math.Clamp(Win32.GetWindowTextLength(hwnd), 0, 32_767);
        var sb = new StringBuilder(length + 1);
        _ = Win32.GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        _ = Win32.GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static void Delay(int ms, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (s, e) =>
        {
            t.Stop();
            t.Dispose();
            action();
        };
        t.Start();
    }

    // ---- Persistence --------------------------------------------------------

    private static Dictionary<string, Dictionary<string, Placement>> Load(int maxAgeDays)
    {
        try
        {
            var profiles = AtomicJsonFile.Read<Dictionary<string, Dictionary<string, Placement>>>(
                AppPaths.PositionsPath);
            if (profiles != null)
            {
                ProfileStore.Prune(profiles, maxAgeDays);
                return profiles;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
        }
        return new Dictionary<string, Dictionary<string, Placement>>();
    }

    private void Save()
    {
        try
        {
            AtomicJsonFile.Write(AppPaths.PositionsPath, profiles);
            savePending = false;
            if (backupOutdated)
                AtomicJsonFile.DeleteBackup(AppPaths.PositionsPath);
            backupOutdated = false;
        }
        catch (Exception ex)
        {
            savePending = true; // the tracking timer tries again
            AppLog.Error(ex);
        }
    }

    // Titles hidden by a rule must disappear from the backup file as well.
    private void ApplyTitleRules()
    {
        if (!ProfileStore.ApplyTitleRules(profiles, settings.RuleFor))
            return;
        backupOutdated = true;
        Save();
    }

    // ---- Tray & lifecycle ---------------------------------------------------

    private NotifyIcon CreateTray()
    {
        // Explorer announces a new taskbar with this message, for example
        // after a crash. Windows withholds it from elevated processes unless
        // they ask for it, and the icon would stay missing.
        _ = Win32.ChangeWindowMessageFilter(
            Win32.RegisterWindowMessage("TaskbarCreated"), 1 /* MSGFLT_ADD */);
        var notifyIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = Loc.T(enabled ? "Tray.TooltipEnabled" : "Tray.TooltipDisabled"),
            Visible = true,
            ContextMenuStrip = BuildTrayMenu(),
        };
        notifyIcon.DoubleClick += (_, _) => OpenSettings();
        return notifyIcon;
    }

    private Icon CreateTrayIcon() =>
        IconRenderer.CreateTrayIcon(Theme.IsTaskbarLight(), enabled);

    private void UpdateTrayIcon()
    {
        Icon? previous = tray.Icon;
        tray.Icon = CreateTrayIcon();
        tray.Text = Loc.T(enabled ? "Tray.TooltipEnabled" : "Tray.TooltipDisabled");
        previous?.Dispose();
    }

    private void OnUserPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is Microsoft.Win32.UserPreferenceCategory.General
            or Microsoft.Win32.UserPreferenceCategory.VisualStyle
            or Microsoft.Win32.UserPreferenceCategory.Color)
        {
            UpdateTrayIcon();
        }
    }

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip
        {
            Padding = new Padding(4, 6, 4, 6),
            ShowImageMargin = false,
            ShowCheckMargin = true,
        };
        menu.HandleCreated += (s, _) => Win32.RoundCorners(((ContextMenuStrip)s!).Handle);
        var openSettings = new ToolStripMenuItem(Loc.T("Tray.Settings"));
        openSettings.Click += (_, _) => OpenSettings();
        enabledItem = new ToolStripMenuItem(Loc.T("Settings.Enable")) { Checked = enabled };
        enabledItem.Click += (_, _) => SetEnabled(!enabled);
        var exit = new ToolStripMenuItem(Loc.T("Tray.Exit"));
        exit.Click += (s, e) => ExitThread();
        menu.Items.Add(enabledItem);
        menu.Items.Add(openSettings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);
        return menu;
    }

    private void SetEnabled(bool value)
    {
        if (enabled == value)
            return;
        enabled = value;
        settings.Enabled = value;
        settings.Save();
        enabledItem.Checked = value;
        (openDialog as SettingsForm)?.ShowEnabled(value);
        UpdateTrayIcon();
        if (value)
            AdoptExistingWindows(); // windows opened in the meantime
    }

    private void ForgetPositions(IWin32Window owner, bool everyDisplaySetup)
    {
        string question = Loc.T(everyDisplaySetup ? "Forget.AllConfirm" : "Forget.CurrentConfirm");
        if (MessageBox.Show(owner, question, "WindowKeeper",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        if (everyDisplaySetup)
        {
            profiles.Clear();
            profiles[activeProfile] = saved;
        }
        saved.Clear();
        Save();
    }

    private void OpenSettings()
    {
        using (var form = new SettingsForm(settings, WindowCatalog.Capture()))
        {
            form.EnabledChangedByUser += SetEnabled;
            form.RulesChanged += ApplyRules;
            form.ForgetRequested += everyDisplaySetup => ForgetPositions(form, everyDisplaySetup);
            form.AboutRequested += ShowAbout;
            _ = ShowSingleDialog(form);
        }
        // Combines stored positions, which cannot be undone. Waiting until the
        // window closes leaves room to correct a wrong choice.
        ApplyTitleRules();
    }

    private void ApplyRules(IReadOnlyList<WindowRule> rules)
    {
        settings.Rules = CopyRules(rules);
        settings.Save();
        // Windows of unaffected processes keep their state; re-adopting them
        // would confuse primary and cascaded windows.
        foreach (var (hwnd, entry) in tracked.ToList())
        {
            string process = WindowKey.ProcessOf(entry.Key);
            if (!WindowRule.SameBehavior(
                appliedRules.LastOrDefault(rule => string.Equals(
                    rule.Process, process, StringComparison.OrdinalIgnoreCase)),
                settings.RuleFor(process)))
            {
                tracked.Remove(hwnd);
            }
        }
        appliedRules = CopyRules(settings.Rules);
        AdoptExistingWindows();
    }

    private static List<WindowRule> CopyRules(IEnumerable<WindowRule> rules) =>
        rules.Select(rule => rule.Copy()).ToList();

    private void ShowAbout(IWin32Window owner)
    {
        using var form = new AboutForm(Diagnostics.Build(
            profiles.Count, saved.Count, settings.Rules.Count));
        _ = form.ShowDialog(owner);
    }

    // The tray icon keeps reacting while a dialog is open. A second settings
    // dialog would silently overwrite the changes of the first one.
    private DialogResult ShowSingleDialog(Form form)
    {
        if (openDialog != null)
        {
            openDialog.Activate();
            return DialogResult.Cancel;
        }
        openDialog = form;
        try
        {
            return form.ShowDialog();
        }
        finally
        {
            openDialog = null;
        }
    }

    private void Toggle()
    {
        SetEnabled(!enabled);
        tray.ShowBalloonTip(1500, "WindowKeeper",
            Loc.T(enabled ? "Tray.BalloonEnabled" : "Tray.BalloonDisabled"), ToolTipIcon.Info);
    }

    private void Cleanup()
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        Microsoft.Win32.SystemEvents.SessionEnding -= OnSessionEnding;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        trackingTimer.Stop();
        FlushTracked();
        displaySettleTimer.Dispose();
        tray.Visible = false;
        tray.Dispose();
        hook.Release();
    }

    private void FlushTracked()
    {
        if (IsDisplaySettled())
            RefreshTrackedPlacements();
        RememberTracked();
        Save();
    }
}

// Invisible window that receives shell hook messages and hotkeys
internal sealed class HookWindow : NativeWindow
{
    private readonly uint shellMessage;
    private readonly Win32.WinEventDelegate winEventCallback; // keep a reference so the GC doesn't collect the delegate
    private readonly IntPtr moveHook;
    private readonly bool shellHookRegistered;
    private readonly bool hotkeyRegistered;

    public event Action<IntPtr>? WindowCreated;
    public event Action<IntPtr>? WindowDestroyed;
    public event Action<IntPtr>? WindowMoved;
    public event Action? HotkeyToggle;

    public HookWindow()
    {
        CreateHandle(new CreateParams());
        shellHookRegistered = Win32.RegisterShellHookWindow(Handle);
        if (!shellHookRegistered)
            AppLog.Error(new Win32Exception(Marshal.GetLastWin32Error(), "RegisterShellHookWindow failed."));
        shellMessage = Win32.RegisterWindowMessage("SHELLHOOK");
        if (shellMessage == 0)
            AppLog.Error(new Win32Exception(Marshal.GetLastWin32Error(), "RegisterWindowMessage failed."));
        // Win+Z stays free (Windows snap layouts live there);
        // only Win+Shift+Z toggles automatic positioning
        hotkeyRegistered = Win32.RegisterHotKey(
            Handle, 2, Win32.MOD_WIN | Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, Win32.VK_Z);
        if (!hotkeyRegistered)
            AppLog.Error(new Win32Exception(Marshal.GetLastWin32Error(), "Win+Shift+Z could not be registered."));
        winEventCallback = OnWinEvent;
        moveHook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MOVESIZEEND, Win32.EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero, winEventCallback, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        if (moveHook == IntPtr.Zero)
            AppLog.Error(new Win32Exception(Marshal.GetLastWin32Error(), "SetWinEventHook failed."));
    }

    private void OnWinEvent(IntPtr hook, uint eventId, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject == 0 && idChild == 0 && hwnd != IntPtr.Zero) // OBJID_WINDOW itself only
            WindowMoved?.Invoke(hwnd);
    }

    public void Release()
    {
        if (moveHook != IntPtr.Zero)
            _ = Win32.UnhookWinEvent(moveHook);
        if (hotkeyRegistered)
            _ = Win32.UnregisterHotKey(Handle, 2);
        if (shellHookRegistered)
            _ = Win32.DeregisterShellHookWindow(Handle);
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == shellMessage)
        {
            long eventId = (long)m.WParam & 0x7FFF;
            if (eventId == Win32.HSHELL_WINDOWCREATED)
                WindowCreated?.Invoke(m.LParam);
            else if (eventId == Win32.HSHELL_WINDOWDESTROYED)
                WindowDestroyed?.Invoke(m.LParam);
        }
        else if (m.Msg == Win32.WM_HOTKEY)
        {
            if ((long)m.WParam == 2)
                HotkeyToggle?.Invoke();
        }
        base.WndProc(ref m);
    }
}

internal static class Win32
{
    // Windows 11 rounds top-level windows automatically, but popup surfaces
    // like ContextMenuStrip need to opt in via DWM
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void RoundCorners(IntPtr handle)
    {
        int preference = 2; // DWMWCP_ROUND
        _ = DwmSetWindowAttribute(handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref preference, sizeof(int));
    }

    public const long HSHELL_WINDOWCREATED = 1;
    public const long HSHELL_WINDOWDESTROYED = 2;
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_SHIFT = 0x4;
    public const uint MOD_WIN = 0x8;
    public const uint MOD_NOREPEAT = 0x4000;
    public const uint VK_Z = 0x5A;
    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const long WS_CAPTION = 0x00C00000;
    public const long WS_EX_TOOLWINDOW = 0x00000080;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const int SW_HIDE = 0;
    public const int SW_SHOW = 5;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_SHOWNA = 8;
    public const int WPF_RESTORETOMAXIMIZED = 0x2;
    public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    public const uint WINEVENT_OUTOFCONTEXT = 0;

    public delegate void WinEventDelegate(IntPtr hook, uint eventId, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    public delegate bool EnumMonitorsProc(IntPtr monitor, IntPtr dc, ref RECT bounds, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;

        public static WINDOWPLACEMENT Create() => new() { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
    }

    public static uint DpiForScreen(Screen screen)
    {
        var center = new POINT
        {
            X = screen.Bounds.Left + screen.Bounds.Width / 2,
            Y = screen.Bounds.Top + screen.Bounds.Height / 2,
        };
        return DpiForMonitor(MonitorFromPoint(center, 2 /* MONITOR_DEFAULTTONEAREST */));
    }

    public static uint DpiForMonitor(IntPtr monitor)
    {
        try
        {
            if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0)
                return dpiX;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            AppLog.Error(ex);
        }
        return 96;
    }

    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterShellHookWindow(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool DeregisterShellHookWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint RegisterWindowMessage(string msg);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool ChangeWindowMessageFilter(uint message, uint flag);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mod, uint vk);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumMonitorsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
#pragma warning disable CA1838 // StringBuilder is adequate for these small, infrequent window metadata calls.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
#pragma warning restore CA1838
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT wp);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventDelegate callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT wp);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}
