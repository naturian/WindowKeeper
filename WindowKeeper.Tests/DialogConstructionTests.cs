using WindowKeeper;
using Xunit;

namespace WindowKeeper.Tests;

public sealed class DialogConstructionTests
{
    [Fact]
    public void SettingsDialogConstructsWithOpenWindowChoices()
    {
        var settings = new Settings
        {
            Rules = [new WindowRule { Process = "notepad", Mode = "center" }],
        };

        using var dialog = new SettingsForm(settings,
            [new OpenApp("explorer", "Windows Explorer")]);

        Assert.Equal("WindowKeeper", dialog.Text);
        Assert.True(dialog.Controls.Count > 0);
    }

    [Fact]
    public void AddingAnAppReportsTheNewRuleImmediately()
    {
        using var dialog = new SettingsForm(new Settings(), []);
        IReadOnlyList<WindowRule>? reported = null;
        dialog.RulesChanged += rules => reported = rules;

        dialog.AddRule("msedge");
        dialog.AddRule("MSEDGE");

        WindowRule rule = Assert.Single(reported!);
        Assert.Equal(AppBehavior.SharedPosition, AppBehaviors.Of(rule));
    }

    [Fact]
    public void ShowingTheStateIsNotReportedAsUserChange()
    {
        using var dialog = new SettingsForm(new Settings { Enabled = true }, []);
        int changes = 0;
        dialog.EnabledChangedByUser += _ => changes++;

        dialog.ShowEnabled(false);

        Assert.Equal(0, changes);
    }

    [Theory]
    [InlineData("normal", false, true, AppBehavior.HiddenTitles)]
    [InlineData("normal", false, false, AppBehavior.Default)]
    public void UncommonRulesStaySelectable(string mode, bool ignoreTitle, bool hashTitle, object expected)
    {
        var rule = new WindowRule { Process = "a", Mode = mode, IgnoreTitle = ignoreTitle, HashTitle = hashTitle };

        Assert.Equal((AppBehavior)expected, AppBehaviors.Of(rule));
        Assert.Contains((AppBehavior)expected, AppBehaviors.ChoicesFor(rule));
        Assert.Equal(3, AppBehaviors.ChoicesFor(new WindowRule { Mode = "center" }).Count);
    }

    [Fact]
    public void AboutDialogConstructsWithDiagnostics()
    {
        using var dialog = new AboutForm("diagnostic report");

        Assert.Equal("About WindowKeeper", dialog.Text);
        Assert.True(dialog.Controls.Count > 0);
    }
}
