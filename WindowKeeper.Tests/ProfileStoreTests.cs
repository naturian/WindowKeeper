using System.Drawing;
using WindowKeeper;
using Xunit;

namespace WindowKeeper.Tests;

public sealed class ProfileStoreTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Placement At(int x, int daysAgo = 0) =>
        new() { X = x, Width = 800, Height = 600, LastUsed = Now.AddDays(-daysAgo) };

    [Theory]
    [InlineData(@"\\.\DISPLAY1:5120x1440@0,0:work=0,0,5120x1392:dpi=96", "5120x1440@0,0:dpi=96")]
    [InlineData(@"\\.\DISPLAY43:5120x1440@0,0:work=0,0,5120x1440:dpi=96", "5120x1440@0,0:dpi=96")]
    [InlineData(@"\\.\DISPLAY2:1920x1080@-1920,0:work=-1920,0,1920x1080:dpi=96;\\.\DISPLAY1:5120x1440@0,0:work=0,0,5120x1392:dpi=144",
        "1920x1080@-1920,0:dpi=96;5120x1440@0,0:dpi=144")]
    [InlineData(@"\\.\DISPLAY1:1920x1080@0,0", "1920x1080@0,0")]
    [InlineData("5120x1440@0,0:dpi=96", "5120x1440@0,0:dpi=96")]
    [InlineData("something else", "something else")]
    public void LegacyKeysAreReducedToGeometryAndScaling(string key, string expected) =>
        Assert.Equal(expected, DisplayTopology.NormalizeKey(key));

    [Fact]
    public void KeyDoesNotDependOnEnumerationOrder()
    {
        (Rectangle, uint) first = (new Rectangle(0, 0, 5120, 1440), 96);
        (Rectangle, uint) second = (new Rectangle(-1920, 0, 1920, 1080), 144);

        string key = DisplayTopology.BuildKey([first, second]);

        Assert.Equal("1920x1080@-1920,0:dpi=144;5120x1440@0,0:dpi=96", key);
        Assert.Equal(key, DisplayTopology.BuildKey([second, first]));
        Assert.Equal(key, DisplayTopology.NormalizeKey(key));
    }

    [Fact]
    public void MergingKeepsTheMostRecentPosition()
    {
        var profiles = new Dictionary<string, Dictionary<string, Placement>>
        {
            [@"\\.\DISPLAY1:100x100@0,0:work=0,0,100x90:dpi=96"] = new() { ["a"] = At(1, 5), ["b"] = At(2, 1) },
            [@"\\.\DISPLAY7:100x100@0,0:work=0,0,100x100:dpi=96"] = new() { ["a"] = At(3, 2), ["b"] = At(4, 9), ["c"] = At(5) },
        };

        Assert.True(ProfileStore.MergeEquivalentProfiles(profiles));

        Dictionary<string, Placement> merged = Assert.Single(profiles).Value;
        Assert.Equal((3, 2, 5), (merged["a"].X, merged["b"].X, merged["c"].X));
        Assert.False(ProfileStore.MergeEquivalentProfiles(profiles));
    }

    [Fact]
    public void PruneKeepsEmptyActiveProfile()
    {
        var active = new Dictionary<string, Placement>();
        var profiles = new Dictionary<string, Dictionary<string, Placement>>
        {
            ["active"] = active,
            ["old"] = new() { ["a"] = At(1, 100) },
        };

        ProfileStore.Prune(profiles, 90, "active");

        Assert.Same(active, Assert.Single(profiles).Value);
    }

    [Fact]
    public void HidingTitlesRewritesExistingEntriesInEveryProfile()
    {
        const string key = "msedge|Chrome|Bank | Edge";
        var profiles = new Dictionary<string, Dictionary<string, Placement>>
        {
            ["one"] = new() { [key] = At(1), ["code|Chrome|x"] = At(2) },
            ["two"] = new() { [key] = At(3) },
        };
        var settings = new Settings { Rules = [new WindowRule { Process = "msedge", HashTitle = true }] };

        Assert.True(ProfileStore.ApplyTitleRules(profiles, settings.RuleFor));

        Assert.DoesNotContain(profiles.Values.SelectMany(profile => profile.Keys), stored => stored.Contains("Bank"));
        Assert.Contains("code|Chrome|x", profiles["one"].Keys);
        string hashed = WindowKey.Build("msedge", "Chrome", "Bank | Edge", settings.Rules[0]);
        Assert.Equal(1, profiles["one"][hashed].X);
        Assert.False(ProfileStore.ApplyTitleRules(profiles, settings.RuleFor));
    }

    [Fact]
    public void SharingPositionsKeepsTheMostRecentEntry()
    {
        var profiles = new Dictionary<string, Dictionary<string, Placement>>
        {
            ["one"] = new() { ["code|C|a"] = At(1, 3), ["code|C|b"] = At(2, 1), ["code|C|c"] = At(3, 2) },
        };
        var settings = new Settings { Rules = [new WindowRule { Process = "code", IgnoreTitle = true }] };

        ProfileStore.ApplyTitleRules(profiles, settings.RuleFor);

        (string key, Placement placement) = Assert.Single(profiles["one"]);
        Assert.Equal(("code|C|", 2), (key, placement.X));
    }
}
