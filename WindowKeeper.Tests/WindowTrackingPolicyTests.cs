using WindowKeeper;
using Xunit;

namespace WindowKeeper.Tests;

public sealed class WindowTrackingPolicyTests
{
    [Fact]
    public void NextAvailableSlotUsesFirstGap()
    {
        Assert.Equal(1, WindowTrackingPolicy.NextAvailableSlot([0, 2, 3]));
    }

    [Theory]
    [InlineData("mmc|MMCMainFrame|Console", "mmc|MMCMainFrame|Geräte-Manager", true)]
    [InlineData("mmc|MMCMainFrame|Geräte-Manager", "mmc|OtherClass|Geräte-Manager", false)]
    [InlineData("explorer|CabinetWClass|A", "notepad|Notepad|A", false)]
    [InlineData("msedge|Chrome|Page | Site", "msedge|Chrome|Other", true)]
    public void WindowFamilyIgnoresOnlyTheSettlingTitle(
        string first, string second, bool expected)
    {
        Assert.Equal(expected, WindowTrackingPolicy.SameWindowFamily(first, second));
    }

    [Fact]
    public void SecondaryWindowCannotDriftCanonicalPositionAcrossCycles()
    {
        const string key = "mmc|MMCMainFrame|Geräte-Manager";
        var canonical = new Placement
        {
            X = 2_400,
            Y = 500,
            Width = 800,
            Height = 600,
        };
        var saved = new Dictionary<string, Placement> { [key] = canonical };

        for (int cycle = 0; cycle < 5; cycle++)
        {
            Placement secondaryPosition = PlacementGeometry.Cascade(saved[key], 1, 32);
            var secondary = new TrackedWindow
            {
                Key = key,
                CascadeSlot = 1,
                Last = secondaryPosition,
            };

            Assert.False(WindowTrackingPolicy.TryRemember(
                saved, secondary, DateTimeOffset.UtcNow));
            Assert.Equal((2_400, 500), (saved[key].X, saved[key].Y));
            Assert.Equal((2_432, 532), (secondaryPosition.X, secondaryPosition.Y));
        }
    }

    [Fact]
    public void PrimaryWindowStillUpdatesCanonicalPosition()
    {
        const string key = "mmc|MMCMainFrame|Geräte-Manager";
        var saved = new Dictionary<string, Placement>();
        var timestamp = new DateTimeOffset(2026, 7, 20, 8, 0, 0, TimeSpan.Zero);
        var primary = new TrackedWindow
        {
            Key = key,
            CascadeSlot = 0,
            Last = new Placement { X = 100, Y = 200, Width = 800, Height = 600 },
        };

        Assert.True(WindowTrackingPolicy.TryRemember(saved, primary, timestamp));
        Assert.Same(primary.Last, saved[key]);
        Assert.Equal(timestamp, saved[key].LastUsed);
    }

    [Fact]
    public void RearrangedWindowDoesNotReplaceSavedPosition()
    {
        var saved = new Dictionary<string, Placement> { ["k"] = At(100) };
        var entry = new TrackedWindow { Key = "k", Last = At(100) };

        entry.Last = At(0); // moved by Windows during the display change
        WindowTrackingPolicy.Protect(entry, now: 0, settlingMs: 1_000);
        WindowTrackingPolicy.Observe(entry, At(5), now: 500);
        WindowTrackingPolicy.Observe(entry, At(5), now: 5_000);

        Assert.False(WindowTrackingPolicy.NeedsFlush(saved, entry, 5_000));
        Assert.False(WindowTrackingPolicy.TryRemember(saved, entry, DateTimeOffset.UnixEpoch));
        Assert.Equal(100, saved["k"].X);
        Assert.Equal(DateTimeOffset.UnixEpoch, saved["k"].LastUsed);
    }

    [Fact]
    public void MovingARearrangedWindowIsRememberedAgain()
    {
        var saved = new Dictionary<string, Placement> { ["k"] = At(100) };
        var entry = new TrackedWindow { Key = "k", Last = At(0) };
        WindowTrackingPolicy.Protect(entry, now: 0, settlingMs: 1_000);

        WindowTrackingPolicy.Observe(entry, At(300), now: 2_000);

        Assert.True(WindowTrackingPolicy.NeedsFlush(saved, entry, 2_000));
        Assert.True(WindowTrackingPolicy.TryRemember(saved, entry, DateTimeOffset.UtcNow));
        Assert.Equal(300, saved["k"].X);
    }

    [Fact]
    public void UnknownRearrangedWindowIsStoredOnceSettled()
    {
        var saved = new Dictionary<string, Placement>();
        var entry = new TrackedWindow { Key = "k", Last = At(0) };
        WindowTrackingPolicy.Protect(entry, now: 0, settlingMs: 1_000);

        Assert.False(WindowTrackingPolicy.NeedsFlush(saved, entry, 500));
        Assert.True(WindowTrackingPolicy.NeedsFlush(saved, entry, 1_500));
    }

    [Fact]
    public void WindowAtSavedPositionBecomesPrimary()
    {
        Placement[] topmostFirst = [At(164), At(132), At(100)];

        Assert.Equal([100, 132, 164], WindowTrackingPolicy
            .PrimaryFirst(topmostFirst, placement => placement, At(100))
            .Select(placement => placement.X));
    }

    private static Placement At(int x) => new() { X = x, Y = 50, Width = 800, Height = 600 };
}
