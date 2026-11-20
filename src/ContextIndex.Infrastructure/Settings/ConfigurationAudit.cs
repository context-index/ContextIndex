using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;

namespace ContextIndex.Infrastructure.Settings;

/// <summary>
/// Describes configuration changes for the audit log: which settings changed, from what to what. Values that may carry
/// credentials (user info in endpoint URLs) are redacted; settings and embedding profiles contain no other secrets.
/// </summary>
public static partial class ConfigurationAudit
{
    private const int MaxListItems = 10;

    /// <summary>"Name: old → new; …" for every changed system setting, or null when nothing changed.</summary>
    public static string? DescribeChanges(SystemSettings before, SystemSettings after) => Describe(before, after, typeof(SystemSettings));

    /// <summary>Changes of an embedding profile (or its initial values when <paramref name="before"/> is null).</summary>
    public static string? DescribeChanges(EmbeddingProfile? before, EmbeddingProfile after) =>
        Describe(before, after, typeof(EmbeddingProfile), nameof(EmbeddingProfile.CreatedAt));

    /// <summary>Changes of the update-check settings.</summary>
    public static string? DescribeChanges(Updates.UpdateSettings before, Updates.UpdateSettings after) =>
        Describe(before, after, typeof(Updates.UpdateSettings));

    private static string? Describe(object? before, object after, Type type, params string[] ignored)
    {
        var changes = new List<string>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => p.CanRead && p.CanWrite && !ignored.Contains(p.Name)).OrderBy(p => p.MetadataToken))
        {
            var newValue = property.GetValue(after);
            if (before is null)
            {
                if (newValue is not null && !(newValue is IList { Count: 0 })) changes.Add($"{property.Name}: {Format(property.Name, newValue)}");
                continue;
            }
            var oldValue = property.GetValue(before);
            if (oldValue is IList oldList && newValue is IList newList)
            {
                var removed = oldList.Cast<object?>().Select(Text).Except(newList.Cast<object?>().Select(Text), StringComparer.Ordinal).ToList();
                var added = newList.Cast<object?>().Select(Text).Except(oldList.Cast<object?>().Select(Text), StringComparer.Ordinal).ToList();
                if (added.Count + removed.Count == 0) continue;
                changes.Add($"{property.Name}: {Items("+", added)}{(added.Count > 0 && removed.Count > 0 ? " " : "")}{Items("-", removed)}");
            }
            else if (!Equals(oldValue, newValue))
            {
                changes.Add($"{property.Name}: {Format(property.Name, oldValue)} → {Format(property.Name, newValue)}");
            }
        }
        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static string Items(string sign, List<string> items) => items.Count == 0 ? ""
        : string.Join(" ", items.Take(MaxListItems).Select(i => sign + i)) + (items.Count > MaxListItems ? $" (+{items.Count - MaxListItems} more)" : "");

    private static string Format(string name, object? value)
    {
        if (value is null) return "(none)";
        if (value is IList list) return "[" + string.Join(", ", list.Cast<object?>().Take(MaxListItems).Select(Text)) + (list.Count > MaxListItems ? ", …" : "") + "]";
        var text = Text(value);
        return name.Contains("Endpoint", StringComparison.Ordinal) ? Redact(text) : text;
    }

    private static string Text(object? value) => value switch
    {
        null => "(none)",
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>Removes user info (user:password@) from URLs.</summary>
    public static string Redact(string value) => UserInfo().Replace(value, "://***@");

    [GeneratedRegex(@"://[^/@\s]+@", RegexOptions.CultureInvariant)]
    private static partial Regex UserInfo();
}
