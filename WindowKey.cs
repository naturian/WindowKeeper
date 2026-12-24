using System.Security.Cryptography;
using System.Text;

namespace WindowKeeper;

// Position keys have the form process|windowClass|title. Only the title may
// itself contain the separator, so keys must be split from the left.
internal static class WindowKey
{
    private const string HashPrefix = "sha256:";

    public static string Build(string process, string windowClass, string title, WindowRule? rule) =>
        process + "|" + windowClass + "|" + StoredTitle(title, rule);

    public static string ProcessOf(string key)
    {
        int separator = key.IndexOf('|');
        return separator < 0 ? key : key[..separator];
    }

    // process|windowClass| including the trailing separator
    public static string FamilyPrefix(string key)
    {
        int first = key.IndexOf('|');
        int second = first < 0 ? -1 : key.IndexOf('|', first + 1);
        return second < 0 ? key : key[..(second + 1)];
    }

    // Rewrites a stored key so that it complies with the current title rule.
    public static string ApplyRule(string key, WindowRule? rule)
    {
        string prefix = FamilyPrefix(key);
        return prefix.Length == key.Length ? key : prefix + StoredTitle(key[prefix.Length..], rule);
    }

    private static string StoredTitle(string title, WindowRule? rule)
    {
        if (rule?.IgnoreTitle == true)
            return "";
        if (rule?.HashTitle != true || title.Length == 0 || IsHashed(title))
            return title;
        return HashPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(title)));
    }

    private static bool IsHashed(string title) =>
        title.Length == HashPrefix.Length + SHA256.HashSizeInBytes * 2
        && title.StartsWith(HashPrefix, StringComparison.Ordinal)
        && title.Skip(HashPrefix.Length).All(char.IsAsciiHexDigitUpper);
}
