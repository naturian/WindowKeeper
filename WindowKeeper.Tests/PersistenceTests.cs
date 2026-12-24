using WindowKeeper;
using Xunit;

namespace WindowKeeper.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string directory = TestEnvironment.CreateDirectory();

    private string DataFile => Path.Combine(directory, "positions.json");

    public void Dispose() => Directory.Delete(directory, true);

    [Fact]
    public void ReadUsesBackupWhenPrimaryIsMissing()
    {
        AtomicJsonFile.Write(DataFile, new[] { 1 });
        AtomicJsonFile.Write(DataFile, new[] { 2 });
        File.Delete(DataFile);

        Assert.Equal([1], AtomicJsonFile.Read<int[]>(DataFile)!);
    }

    [Fact]
    public void ReadDoesNotQuarantineLockedFile()
    {
        AtomicJsonFile.Write(DataFile, new[] { 1 });
        AtomicJsonFile.Write(DataFile, new[] { 2 });

        using (new FileStream(DataFile, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal([1], AtomicJsonFile.Read<int[]>(DataFile)!);

        Assert.Equal([2], AtomicJsonFile.Read<int[]>(DataFile)!);
    }

    [Fact]
    public void WriteSurvivesShortLock()
    {
        AtomicJsonFile.Write(DataFile, new[] { 1 });
        var locked = new FileStream(DataFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = new Thread(() =>
        {
            Thread.Sleep(60);
            locked.Dispose();
        });
        release.Start();

        AtomicJsonFile.Write(DataFile, new[] { 2 });
        release.Join();

        Assert.Equal([2], AtomicJsonFile.Read<int[]>(DataFile)!);
    }

    [Fact]
    public void FailedWriteKeepsPrimaryAndBackup()
    {
        AtomicJsonFile.Write(DataFile, new[] { 1 });
        AtomicJsonFile.Write(DataFile, new[] { 2 });

        using (new FileStream(DataFile, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => AtomicJsonFile.Write(DataFile, new[] { 3 }));

        Assert.Equal([2], AtomicJsonFile.Read<int[]>(DataFile)!);
        Assert.Equal([1], AtomicJsonFile.Read<int[]>(DataFile + ".bak")!);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp-*"));
    }

    [Fact]
    public void StaleTemporariesAreRemoved()
    {
        File.WriteAllText(DataFile + ".tmp-123", "");
        File.WriteAllText(Path.Combine(directory, "settings.json.tmp-123"), "");

        AtomicJsonFile.DeleteStaleTemporaries(DataFile);

        Assert.Equal("settings.json.tmp-123", Path.GetFileName(Assert.Single(Directory.GetFiles(directory))));
    }

    [Fact]
    public void CleanupCommandRemovesDirectoryWithSpaces()
    {
        string target = Path.Combine(directory, "Program Files", "WindowKeeper");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "WindowKeeper.exe"), "");

        using System.Diagnostics.Process process =
            System.Diagnostics.Process.Start(Installer.CreateCleanupCommand(target))!;
        Assert.True(process.WaitForExit(15_000));

        Assert.False(Directory.Exists(target));
        Assert.True(Directory.Exists(Path.GetDirectoryName(target)));
    }
}
