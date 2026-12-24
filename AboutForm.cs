using System.Diagnostics;

namespace WindowKeeper;

internal sealed class AboutForm : Form
{
    private readonly string diagnostics;
    private readonly Button checkUpdates = new() { Text = Loc.T("About.CheckUpdates"), AutoSize = true };
    private readonly Label updateStatus = new() { AutoSize = true, Anchor = AnchorStyles.Left };

    public AboutForm(string diagnosticText)
    {
        diagnostics = diagnosticText;
        Text = Loc.T("About.Title");
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        ClientSize = new Size(660, 500);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Controls.Add(BuildLayout());
    }

    private TableLayoutPanel BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 5,
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(new Label
        {
            Text = $"WindowKeeper {Diagnostics.VersionText}",
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 15f),
            Margin = new Padding(0, 0, 0, 4),
        }, 0, 0);
        root.Controls.Add(new Label
        {
            Text = Loc.T("About.Tagline"),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 12),
        }, 0, 1);

        var report = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = new Font("Cascadia Mono", 9.5f),
            Text = diagnostics,
        };
        root.Controls.Add(report, 0, 2);

        var updateRow = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 10, 0, 4),
        };
        checkUpdates.Click += CheckUpdatesClicked;
        updateRow.Controls.Add(checkUpdates);
        updateRow.Controls.Add(updateStatus);
        root.Controls.Add(updateRow, 0, 3);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
        };
        var close = new Button { Text = Loc.T("Common.Close"), AutoSize = true, DialogResult = DialogResult.OK, MinimumSize = new Size(104, 34) };
        var issues = new Button { Text = Loc.T("About.ReportProblem"), AutoSize = true, MinimumSize = new Size(0, 34) };
        issues.Click += (_, _) => OpenUrl("https://github.com/naturian/WindowKeeper/issues/new");
        var data = new Button { Text = Loc.T("About.OpenData"), AutoSize = true, MinimumSize = new Size(0, 34) };
        data.Click += (_, _) => OpenFolder(AppPaths.DataDirectory);
        var logs = new Button { Text = Loc.T("About.OpenLogs"), AutoSize = true, MinimumSize = new Size(0, 34) };
        logs.Click += (_, _) => OpenFolder(AppPaths.LogDirectory);
        var copy = new Button { Text = Loc.T("About.CopyDiagnostics"), AutoSize = true, MinimumSize = new Size(0, 34) };
        copy.Click += (_, _) => Clipboard.SetText(diagnostics);
        buttons.Controls.Add(close);
        buttons.Controls.Add(issues);
        buttons.Controls.Add(logs);
        buttons.Controls.Add(data);
        buttons.Controls.Add(copy);
        root.Controls.Add(buttons, 0, 4);
        AcceptButton = close;
        Shown += (_, _) => close.Select(); // otherwise the report starts out selected
        return root;
    }

    private async void CheckUpdatesClicked(object? sender, EventArgs e)
    {
        checkUpdates.Enabled = false;
        updateStatus.Text = Loc.T("About.Checking");
        try
        {
            UpdateResult result = await UpdateChecker.CheckAsync();
            if (!result.Available)
            {
                updateStatus.Text = Loc.T("About.UpToDate");
                return;
            }

            updateStatus.Text = Loc.F("About.UpdateAvailable", result.LatestVersion);
            if (MessageBox.Show(
                Loc.F("About.UpdatePrompt", result.LatestVersion),
                Loc.T("About.UpdateTitle"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Information) == DialogResult.Yes)
            {
                OpenUrl(result.ReleaseUrl);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            updateStatus.Text = Loc.T("About.UpdateFailed");
        }
        finally
        {
            checkUpdates.Enabled = true;
        }
    }

    private static void OpenFolder(string directory)
    {
        Directory.CreateDirectory(directory);
        _ = Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
    }

    private static void OpenUrl(string url) =>
        _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
