using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Media.Infrastructure;

public static class Hashing
{
    /// <summary>Length of the short fingerprint hashes in the registry (hex characters of SHA-256).</summary>
    public const int ShortLength = 12;

    public static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));

    public static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    public static string Short(string text) => Sha256(text)[..ShortLength];

    /// <summary>A short hash of named parts (sorted by name, so the order of collection does not matter).</summary>
    public static string Combine(IEnumerable<KeyValuePair<string, string>> parts)
    {
        var builder = new StringBuilder();
        foreach (var (name, value) in parts.OrderBy(p => p.Key, StringComparer.Ordinal))
            builder.Append(name).Append('\u0001').Append(value).Append('\u0002');
        return Short(builder.ToString());
    }
}
