// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The configuration reference of the documentation (docs-site/docs/administration/configuration-reference.mdx) against the code: every
/// key of the options bound from the <c>ContextIndex</c> section (<see cref="ContextIndexOptions"/> and the classes it holds, found by
/// reflection) and every key the hosts read directly from the configuration must have a row in the page, and the default in that row
/// must be the default of the code. A new option therefore fails this test until it is documented.
/// <para>
/// Generator: with the environment variable <c>CONTEXTINDEX_CONFIG_REFERENCE_OUT</c> set to a file path, the test writes every key as a
/// Markdown table row (key, type and allowed values, default) to that file, grouped like the page, as the starting point for new
/// rows. The failure message lists the rows that are missing or wrong in the same format.
/// </para>
/// </summary>
public sealed class ConfigurationReferenceTests
{
    private static readonly string Page = Path.Combine(TestHost.RepositoryRoot(), "docs-site", "docs", "administration", "configuration-reference.mdx");

    /// <summary>
    /// Keys that are read directly from <c>IConfiguration</c> rather than bound into <see cref="ContextIndexOptions"/> (rate limits, proxy
    /// networks, session revalidation, see Security/RateLimiting.cs and Security/SessionSecurity.cs; the observability section and the
    /// development mail server), with their type and default.
    /// </summary>
    public static readonly IReadOnlyList<ConfigurationKey> DirectKeys =
    [
        new("ContextIndex:RateLimiting:ApiRequestsPerMinute", "integer", "`ContextIndex:RemoteMcp:RequestsPerMinute`"),
        new("ContextIndex:RateLimiting:ApiBurst", "integer", "`ApiRequestsPerMinute` (240)"),
        new("ContextIndex:RateLimiting:ApiQueueLimit", "integer", "20"),
        new("ContextIndex:RateLimiting:AuthPermitLimit", "integer", "10"),
        new("ContextIndex:RateLimiting:AuthWindow", "time span", "00:05:00"),
        new("ContextIndex:RateLimiting:InteractiveConcurrency", "integer", "4"),
        new("ContextIndex:RateLimiting:PluginAdminRequestsPerMinute", "integer", "30"),
        new("ContextIndex:TrustedProxies", "list of IP addresses", "(none)"),
        new("ContextIndex:TrustedNetworks", "list of CIDR networks", "(none)"),
        new("ContextIndex:Security:SessionRevalidationInterval", "time span", "00:01:00"),
        // The telemetry export and the log store before the first save in the dashboard (ObservabilityInfrastructure, bound into
        // ObservabilitySettings; HeaderNames is not configuration: headers come from OTEL_EXPORTER_OTLP_HEADERS).
        new("ContextIndex:Observability:ExportEnabled", "boolean", "`true`"),
        new("ContextIndex:Observability:Endpoint", "text", "(none)"),
        new("ContextIndex:Observability:Protocol", "one of `grpc`, `http/protobuf`", "(none)"),
        new("ContextIndex:Observability:ExportIntervalSeconds", "integer", "10"),
        new("ContextIndex:Observability:MetricsEnabled", "boolean", "`true`"),
        new("ContextIndex:Observability:Metrics", "map", "every set except `api.keys`"),
        new("ContextIndex:Observability:TracesEnabled", "boolean", "`true`"),
        new("ContextIndex:Observability:TraceSampleRatio", "number", "1"),
        new("ContextIndex:Observability:LogsEnabled", "boolean", "`false`"),
        new("ContextIndex:Observability:LogMinimumLevel", "text", "`Information`"),
        new("ContextIndex:Observability:IncludeUserNames", "boolean", "`false`"),
        new("ContextIndex:Observability:LocalLogs:Enabled", "boolean", "`true`"),
        new("ContextIndex:Observability:LocalLogs:Directory", "text", "(none)"),
        new("ContextIndex:Observability:LocalLogs:MinimumLevel", "text", "`Information`"),
        new("ContextIndex:Observability:LocalLogs:MaxFileSizeMb", "integer", "32"),
        new("ContextIndex:Observability:LocalLogs:DiskFreeWarningMb", "integer", "2048"),
        new("ContextIndex:Observability:LocalLogs:Retention:RetentionDays", "integer", "0"),
        new("ContextIndex:Observability:LocalLogs:Retention:MaxTotalSizeMb", "integer", "0"),
        new("ContextIndex:Observability:LocalLogs:Retention:SizeCapAction", "one of `stop`, `delete-oldest`", "`stop`"),
        new("ContextIndex:Observability:LocalLogs:SecurityRetention:RetentionDays", "integer", "0"),
        new("ContextIndex:Observability:LocalLogs:SecurityRetention:MaxTotalSizeMb", "integer", "0"),
        new("ContextIndex:Observability:LocalLogs:SecurityRetention:SizeCapAction", "one of `stop`, `delete-oldest`", "`stop`"),
        // The development mail server (MailDev) the Aspire AppHost passes to the web host (DevelopmentMail.cs).
        new("ContextIndex:DevMail:Mode", "text", "capture"),
        new("ContextIndex:DevMail:AutoStart", "boolean", "`false`"),
        new("ContextIndex:DevMail:SmtpHost", "text", "127.0.0.1"),
        new("ContextIndex:DevMail:SmtpPort", "integer", "1025"),
        new("ContextIndex:DevMail:WebUrl", "text", "http://127.0.0.1:1080"),
    ];

    /// <summary>Every documented key: the bound options and <see cref="DirectKeys"/>.</summary>
    public static IReadOnlyList<ConfigurationKey> AllKeys() => [.. Collect(typeof(ContextIndexOptions), new ContextIndexOptions(), ContextIndexOptions.SectionName), .. DirectKeys];

    [Fact]
    public void Every_configuration_key_is_documented_with_its_default()
    {
        var keys = AllKeys();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_CONFIG_REFERENCE_OUT") is { Length: > 0 } output)
            File.WriteAllText(output, string.Join('\n', keys.Select(k => k.Row)) + "\n");

        var rows = DocumentedRows(File.ReadAllText(Page));
        var problems = new List<string>();
        foreach (var key in keys)
        {
            if (!rows.TryGetValue(key.Key, out var row)) problems.Add("missing: " + key.Row);
            else if (Normalize(row.Default) != Normalize(key.Default)) problems.Add($"default of {key.Key} is {row.Default} in the page, {key.Default} in the code: {key.Row}");
        }
        foreach (var documented in rows.Keys.Where(k => keys.All(key => key.Key != k)))
            problems.Add($"documented but not a configuration key (renamed or removed?): {documented}");
        Assert.True(problems.Count == 0, $"{Path.GetFileName(Page)} is out of date:\n" + string.Join('\n', problems));
    }

    [Fact]
    public void Keys_named_in_the_code_are_in_the_reference()
    {
        // String literals such as "ContextIndex:Security:SessionRevalidationInterval" in the hosts: each one must be a documented key or
        // the section of documented keys (e.g. "ContextIndex:RateLimiting").
        var keys = AllKeys().Select(k => k.Key).ToList();
        var source = Path.Combine(TestHost.RepositoryRoot(), "src");
        var named = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}ContextIndex.AppHost{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"(ContextIndex:[A-Za-z0-9:]+)\"").Select(m => m.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(named);
        var unknown = named.Where(n => !keys.Any(k => k.Equals(n, StringComparison.OrdinalIgnoreCase) || k.StartsWith(n + ":", StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.True(unknown.Count == 0, "Configuration keys named in the code but not in the reference (add them to DirectKeys and the page): " + string.Join(", ", unknown));
    }

    [Fact]
    public void Reflection_finds_nested_lists_enums_and_time_spans()
    {
        var keys = AllKeys().ToDictionary(k => k.Key, StringComparer.Ordinal);
        Assert.Equal("Local", keys["ContextIndex:DeploymentMode"].Default);
        Assert.Contains("Local", keys["ContextIndex:DeploymentMode"].Type, StringComparison.Ordinal);
        Assert.Equal("`openid`, `profile`, `email`", keys["ContextIndex:Oidc:Scopes"].Default);
        Assert.Equal("1.00:00:00", keys["ContextIndex:Oidc:MaxSessionLifetime"].Default);
        Assert.True(keys.ContainsKey("ContextIndex:Plugins:Signing:TrustedPublisherKeys:n:PublicKey"));
        Assert.False(keys.ContainsKey("ContextIndex:Oidc:EffectiveMaxSessionLifetime"));
        Assert.False(keys.ContainsKey("ContextIndex:Chat:EffectiveDownloadHosts"));
    }

    // ------------------------------------------------------------------ reflection

    /// <summary>The keys below <paramref name="prefix"/>: one per settable leaf property, lists of objects as <c>…:n:Property</c>.</summary>
    public static IEnumerable<ConfigurationKey> Collect(Type type, object? defaults, string prefix)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.MetadataToken))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is null) continue;
            var key = $"{prefix}:{property.Name}";
            var propertyType = property.PropertyType;
            // Computed values (e.g. EffectiveMaxSessionLifetime) are not configuration: only settable leaves and bound objects are.
            if (IsLeaf(propertyType) && property.SetMethod is not { IsPublic: true }) continue;
            // A get-only property without a backing field is computed too (EffectiveDownloadHosts, Capabilities).
            if (property.SetMethod is not { IsPublic: true }
                && type.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is null) continue;
            var value = defaults is null ? null : property.GetValue(defaults);
            if (IsLeaf(propertyType))
            {
                yield return new ConfigurationKey(key, TypeName(propertyType), Format(value));
            }
            else if (ElementType(propertyType) is { } element)
            {
                if (IsLeaf(element)) yield return new ConfigurationKey(key, "list of " + TypeName(element, plural: true), Format(value));
                else
                    foreach (var nested in Collect(element, Activator.CreateInstance(element), key + ":n")) yield return nested;
            }
            else if (IsDictionary(propertyType))
            {
                yield return new ConfigurationKey(key, "map", Format(value));
            }
            else if (propertyType.IsClass)
            {
                foreach (var nested in Collect(propertyType, value ?? Activator.CreateInstance(propertyType), key)) yield return nested;
            }
        }
    }

    private static bool IsLeaf(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(TimeSpan) || type == typeof(Uri)
               || type == typeof(DateTimeOffset) || type == typeof(Guid);
    }

    private static bool IsDictionary(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() is var d
        && (d == typeof(Dictionary<,>) || d == typeof(IDictionary<,>) || d == typeof(IReadOnlyDictionary<,>));

    private static Type? ElementType(Type type)
    {
        if (type == typeof(string)) return null;
        if (type.IsArray) return type.GetElementType();
        if (type.IsGenericType && !IsDictionary(type) && typeof(IEnumerable).IsAssignableFrom(type)) return type.GetGenericArguments()[0];
        return null;
    }

    private static string TypeName(Type type, bool plural = false)
    {
        var nullable = Nullable.GetUnderlyingType(type);
        type = nullable ?? type;
        if (type.IsEnum) return "one of " + string.Join(", ", Enum.GetNames(type).Select(n => $"`{n}`"));
        var name = type == typeof(bool) ? "boolean"
            : type == typeof(int) || type == typeof(long) || type == typeof(short) ? "integer"
            : type == typeof(double) || type == typeof(float) || type == typeof(decimal) ? "number"
            : type == typeof(TimeSpan) ? "time span"
            : type == typeof(Uri) ? "URL"
            : type == typeof(string) ? "text"
            : type.Name;
        return plural ? name switch { "text" => "texts", "integer" => "integers", _ => name } : name;
    }

    private static string Format(object? value) => value switch
    {
        null => "(none)",
        string s when s.Length == 0 => "(empty)",
        string s => $"`{s}`",
        bool b => b ? "`true`" : "`false`",
        TimeSpan t => t.ToString("c", CultureInfo.InvariantCulture),
        Enum e => e.ToString(),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        IDictionary { Count: 0 } => "(none)",
        IEnumerable list when list.Cast<object?>().ToList() is var items => items.Count == 0 ? "(none)" : string.Join(", ", items.Select(Format)),
        _ => value.ToString() ?? "(none)",
    };

    // ------------------------------------------------------------------ the page

    /// <summary>The rows of the page's key tables: <c>| `Key` | type | default | effect |</c>.</summary>
    private static Dictionary<string, (string Type, string Default)> DocumentedRows(string page)
    {
        var rows = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var line in page.Split('\n'))
        {
            var match = Regex.Match(line, @"^\|\s*`(ContextIndex:[A-Za-z0-9:]+)`\s*\|([^|]*)\|([^|]*)\|");
            if (match.Success) rows[match.Groups[1].Value] = (match.Groups[2].Value.Trim(), match.Groups[3].Value.Trim());
        }
        return rows;
    }

    private static string Normalize(string value) => Regex.Replace(value, @"\s+", " ").Trim();
}

/// <summary>A configuration key with its type (and allowed values) and its default, formatted as in the reference page.</summary>
public sealed record ConfigurationKey(string Key, string Type, string Default)
{
    /// <summary>The environment variable of the key (<c>ContextIndex__Section__Key</c>).</summary>
    public string EnvironmentVariable => Key.Replace(":", "__", StringComparison.Ordinal);

    /// <summary>The key as a table row of the reference page (the effect column is written by hand).</summary>
    public string Row => $"| `{Key}` | {Type} | {Default} | |";
}
