namespace WindowKeeper;

// Every change takes effect immediately; there is nothing to confirm. Rarely
// needed values are available in settings.json only.
internal sealed class SettingsForm : Form
{
    private const int ContentWidth = 480;
    private const int VisibleRows = 6;

    private readonly Theme theme = Theme.Current;
    private readonly IReadOnlyList<OpenApp> openApps;
    private readonly List<WindowRule> rules;
    private readonly ToggleSwitch enabledSwitch;
    private readonly TableLayoutPanel root;
    private readonly CardPanel exceptions;
    private readonly List<(Control Control, string Family, float Ratio)> derivedFonts = [];
    private bool synchronizing;

    public event Action<bool>? EnabledChangedByUser;
    public event Action<IReadOnlyList<WindowRule>>? RulesChanged;
    public event Action<bool>? ForgetRequested; // true: every display setup
    public event Action<IWin32Window>? AboutRequested;

    public SettingsForm(Settings settings, IReadOnlyList<OpenApp> openApps)
    {
        this.openApps = openApps;
        rules = settings.Rules.Select(rule => rule.Copy()).ToList();

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "WindowKeeper";
        BackColor = theme.Window;
        ForeColor = theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(ContentWidth, 400);

        enabledSwitch = new ToggleSwitch(theme)
        {
            Checked = settings.Enabled,
            AccessibleName = Loc.T("Settings.Enable"),
            BackColor = theme.Card,
            Anchor = AnchorStyles.Right,
        };
        enabledSwitch.CheckedChanged += (_, _) =>
        {
            if (!synchronizing)
                EnabledChangedByUser?.Invoke(enabledSwitch.Checked);
        };

        exceptions = new CardPanel(theme)
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            Padding = new Padding(1, 4, 1, 4),
        };

        root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            Padding = new Padding(20, 20, 20, 16),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildEnabledCard());
        root.Controls.Add(BuildExceptionsHeader());
        root.Controls.Add(exceptions);
        root.Controls.Add(BuildFooter());
        root.SizeChanged += (_, _) => FitHeight();
        Controls.Add(root);

        RebuildExceptions();
        ResumeLayout(true);
        FitHeight();
    }

    // Reflects a change made elsewhere, for example with the hotkey.
    public void ShowEnabled(bool value)
    {
        synchronizing = true;
        enabledSwitch.Checked = value;
        synchronizing = false;
    }

    // Moving to a monitor with different scaling changes only the font of the
    // window itself; fonts set on individual controls have to follow.
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        foreach (var (control, family, ratio) in derivedFonts)
            control.Font = new Font(family, Font.Size * ratio);
    }

    private T WithFont<T>(T control, string family, float ratio) where T : Control
    {
        derivedFonts.Add((control, family, ratio));
        control.Font = new Font(family, Font.Size * ratio);
        return control;
    }

    private void FitHeight() => ClientSize = new Size(ClientSize.Width, root.Height);

    private CardPanel BuildEnabledCard()
    {
        var card = new CardPanel(theme)
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            Padding = new Padding(14, 12, 12, 12),
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Label title = Caption(Loc.T("Settings.Enable"));
        title.BackColor = theme.Card;
        title.Click += (_, _) => enabledSwitch.Checked = !enabledSwitch.Checked;
        card.Controls.Add(title, 0, 0);
        card.Controls.Add(WithFont(new Label
        {
            Text = Loc.T("Settings.Hotkey"),
            AutoSize = true,
            BackColor = theme.Card,
            ForeColor = theme.SecondaryText,
            Margin = new Padding(0, 2, 0, 0),
        }, Font.FontFamily.Name, 0.9f), 0, 1);
        card.Controls.Add(enabledSwitch, 1, 0);
        card.SetRowSpan(enabledSwitch, 2);
        return card;
    }

    private TableLayoutPanel BuildExceptionsHeader()
    {
        var header = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 20, 0, 8),
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Label title = Caption(Loc.T("Settings.Exceptions"));
        title.Anchor = AnchorStyles.Left;
        header.Controls.Add(title, 0, 0);
        ThemedButton add = FlatButton(Loc.T("Settings.AddApp"));
        add.Click += (_, _) => ShowMenu(BuildAddMenu(), add);
        header.Controls.Add(add, 1, 0);
        return header;
    }

    private TableLayoutPanel BuildFooter()
    {
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 20, 0, 0),
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ThemedButton forget = FlatButton(Loc.T("Settings.Forget"));
        forget.Anchor = AnchorStyles.Left;
        forget.Click += (_, _) => ShowMenu(BuildForgetMenu(), forget);
        footer.Controls.Add(forget, 0, 0);
        var about = new LinkLabel
        {
            Text = Loc.F("Settings.About", Diagnostics.VersionText),
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            LinkBehavior = LinkBehavior.HoverUnderline,
            LinkColor = theme.Accent,
            ActiveLinkColor = theme.Accent,
            Margin = Padding.Empty,
        };
        about.LinkClicked += (_, _) => AboutRequested?.Invoke(this);
        footer.Controls.Add(WithFont(about, Font.FontFamily.Name, 0.9f), 1, 0);
        return footer;
    }

    private void RebuildExceptions()
    {
        exceptions.SuspendLayout();
        foreach (Control previous in exceptions.Controls.Cast<Control>().ToList())
            previous.Dispose();
        exceptions.RowStyles.Clear();

        Control content;
        if (rules.Count == 0)
        {
            content = new Label
            {
                Text = Loc.T("Settings.NoExceptions"),
                AutoSize = true,
                BackColor = theme.Card,
                ForeColor = theme.SecondaryText,
                Margin = new Padding(13, 10, 13, 10),
                MaximumSize = new Size(ContentWidth - 70, 0),
            };
        }
        else
        {
            content = BuildRuleList();
        }
        // Automatic scaling covers only what exists before the window is shown.
        if (IsHandleCreated && DeviceDpi != 96)
            content.Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        exceptions.Controls.Add(content);
        exceptions.ResumeLayout(true);
    }

    private Panel BuildRuleList()
    {
        const int rowHeight = 42;
        var list = new Panel
        {
            AutoScroll = rules.Count > VisibleRows,
            BackColor = theme.Card,
            Dock = DockStyle.Top,
            Height = rowHeight * Math.Min(rules.Count, VisibleRows),
            Margin = Padding.Empty,
        };
        // Docked controls stack in reverse order.
        foreach (WindowRule rule in Enumerable.Reverse(rules))
            list.Controls.Add(BuildRuleRow(rule, rowHeight));
        for (int i = 0; i < list.Controls.Count; i++)
            list.Controls[i].TabIndex = list.Controls.Count - i;
        return list;
    }

    private TableLayoutPanel BuildRuleRow(WindowRule rule, int height)
    {
        string name = NameOf(rule.Process);
        var row = new TableLayoutPanel
        {
            BackColor = theme.Card,
            ColumnCount = 3,
            Dock = DockStyle.Top,
            Height = height,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 6, 0),
            RowCount = 1,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 232));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = name,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        }, 0, 0);

        IReadOnlyList<AppBehavior> choices = AppBehaviors.ChoicesFor(rule);
        var behavior = new ComboBox
        {
            AccessibleName = name,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(4, 0, 4, 0),
        };
        behavior.Items.AddRange(choices.Select(AppBehaviors.Label).ToArray<object>());
        behavior.SelectedIndex = choices.ToList().IndexOf(AppBehaviors.Of(rule));
        // Scrolling the list must not change a setting in passing.
        behavior.MouseWheel += (_, e) => ((HandledMouseEventArgs)e).Handled = !behavior.DroppedDown;
        behavior.SelectionChangeCommitted += (_, _) =>
        {
            AppBehaviors.Apply(rule, choices[behavior.SelectedIndex]);
            RulesChanged?.Invoke(rules);
        };
        row.Controls.Add(behavior, 1, 0);

        var remove = new ThemedButton(theme)
        {
            AccessibleName = Loc.F("Settings.RemoveApp", name),
            Anchor = AnchorStyles.None,
            BackColor = theme.Card,
            Size = new Size(30, 30),
        };
        remove.Click += (_, _) => BeginInvoke(() =>
        {
            rules.Remove(rule);
            RebuildExceptions();
            RulesChanged?.Invoke(rules);
        });
        row.Controls.Add(remove, 2, 0);
        return row;
    }

    private ContextMenuStrip BuildAddMenu()
    {
        ContextMenuStrip menu = CreateMenu();
        foreach (OpenApp app in openApps)
        {
            if (rules.Any(rule => string.Equals(rule.Process, app.Process, StringComparison.OrdinalIgnoreCase)))
                continue;
            menu.Items.Add(EscapeMnemonic(app.Name), null, (_, _) => AddRule(app.Process));
        }
        if (menu.Items.Count > 0)
            menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Settings.BrowseApp"), null, (_, _) => BrowseForApp());
        return menu;
    }

    private ContextMenuStrip BuildForgetMenu()
    {
        ContextMenuStrip menu = CreateMenu();
        menu.Items.Add(Loc.T("Settings.ForgetCurrent"), null, (_, _) => ForgetRequested?.Invoke(false));
        menu.Items.Add(Loc.T("Settings.ForgetAll"), null, (_, _) => ForgetRequested?.Invoke(true));
        return menu;
    }

    private void BrowseForApp()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = Loc.T("Settings.BrowseFilter") + "|*.exe",
            Title = Loc.T("Settings.BrowseTitle"),
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            AddRule(Path.GetFileNameWithoutExtension(dialog.FileName));
    }

    internal void AddRule(string process)
    {
        if (rules.Any(rule => string.Equals(rule.Process, process, StringComparison.OrdinalIgnoreCase)))
            return;
        var added = new WindowRule { Process = process };
        AppBehaviors.Apply(added, AppBehavior.SharedPosition);
        rules.Add(added);
        RebuildExceptions();
        RulesChanged?.Invoke(rules);
    }

    private string NameOf(string process) => openApps.FirstOrDefault(app => string.Equals(
        app.Process, process, StringComparison.OrdinalIgnoreCase))?.Name ?? process;

    private Label Caption(string text) => WithFont(new Label
    {
        Text = text,
        AutoSize = true,
        Margin = Padding.Empty,
    }, "Segoe UI Semibold", 1.05f);

    private ThemedButton FlatButton(string text) => new(theme) { Text = text, AutoSize = true };

    private static ContextMenuStrip CreateMenu()
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, Padding = new Padding(4, 6, 4, 6) };
        menu.HandleCreated += (_, _) => Win32.RoundCorners(menu.Handle);
        return menu;
    }

    private void ShowMenu(ContextMenuStrip menu, Control below)
    {
        // Dispose only after the click handler of the chosen item has run.
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(below, new Point(0, below.Height + 2));
    }

    private static string EscapeMnemonic(string text) => text.Replace("&", "&&", StringComparison.Ordinal);
}
