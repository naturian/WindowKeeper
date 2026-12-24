using System.Text;
using System.Text.Json;

namespace WindowKeeper;

internal static class AtomicJsonFile
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);
    internal static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    // Virus scanners and indexers briefly lock freshly written files. The
    // delays add up to 300 ms because writes happen on the UI thread.
    private static readonly int[] RetryDelaysMs = [20, 40, 80, 160];

    public static T? Read<T>(string path)
    {
        // A failed replace can leave only the backup behind.
        if (!File.Exists(path))
            return ReadBackup<T>(path + ".bak");

        try
        {
            string json = WithRetry(() => File.ReadAllText(path, Utf8WithoutBom));
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException ex)
        {
            AppLog.Error(ex);
            Quarantine(path);
            return ReadBackup<T>(path + ".bak");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable is not corrupt: leave the file where it is.
            AppLog.Error(ex);
            return ReadBackup<T>(path + ".bak");
        }
    }

    public static void Write<T>(string path, T value)
    {
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
            throw new InvalidOperationException($"No directory is available for '{path}'.");

        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp-" + Environment.ProcessId;

        try
        {
            string json = JsonSerializer.Serialize(value, Options);
            WithRetry(() =>
            {
                File.WriteAllText(temporary, json, Utf8WithoutBom);
                return true;
            });
            WithRetry(() =>
            {
                // Re-evaluated on every attempt: a partially failed replace may
                // already have moved the original to the backup name.
                if (File.Exists(path))
                    File.Replace(temporary, path, path + ".bak", true);
                else
                    File.Move(temporary, path);
                return true;
            });
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    // Removes the previous generation, for example when it still contains
    // window titles that must no longer be stored.
    public static void DeleteBackup(string path) => TryDelete(path + ".bak");

    // Temporary files survive when the process is killed during a write.
    public static void DeleteStaleTemporaries(string path)
    {
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                return;
            foreach (string file in Directory.GetFiles(directory, Path.GetFileName(path) + ".tmp-*"))
                TryDelete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error(ex);
        }
    }

    private static TResult WithRetry<TResult>(Func<TResult> action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (Exception ex) when (attempt < RetryDelaysMs.Length
                && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            WithRetry(() =>
            {
                File.Delete(path); // does nothing when the file is missing
                return true;
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error(ex);
        }
    }

    private static T? ReadBackup<T>(string backupPath)
    {
        if (!File.Exists(backupPath))
            return default;
        try
        {
            return JsonSerializer.Deserialize<T>(
                WithRetry(() => File.ReadAllText(backupPath, Utf8WithoutBom)));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error(ex);
            return default;
        }
    }

    private static void Quarantine(string path)
    {
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory) || !File.Exists(path))
                return;

            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);
            string quarantine = Path.Combine(directory,
                $"{name}.corrupt-{DateTimeOffset.Now:yyyyMMdd-HHmmss}{extension}");
            File.Move(path, quarantine, true);
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
        }
    }
}
