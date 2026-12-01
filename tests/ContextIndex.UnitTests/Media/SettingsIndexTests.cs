// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.UnitTests.Media;

/// <summary>The settings part of a feature's fingerprint: exact keys resolved to their definitions, never word matches.</summary>
public sealed class SettingsIndexTests
{
    private const string Root = """
        namespace App.Configuration;

        public sealed class AppOptions
        {
            public const string SectionName = "App";
            public const string ProductName = "App";
            public MonitoringOptions Monitoring { get; set; } = new();
            public string? PublicBaseUrl { get; set; }
        }

        public sealed class MonitoringOptions
        {
            /// <summary>Turns monitoring on (App:Monitoring:Enabled).</summary>
            [Required]
            public bool Enabled { get; set; } = true;
            public int MaxSeries { get; set; } = 100;
            public bool Effective => Enabled && MaxSeries > 0;
        }
        """;

    private const string Runtime = """
        namespace App.Notifications;

        public sealed class NotificationSettings
        {
            public bool Enabled { get; set; } = false;
            public Dictionary<string, ChannelPolicy> Channels { get; set; } = new(StringComparer.Ordinal);
            public EmailSettings Email { get; set; } = new();
            public void Normalize() { if (Email.Enabled && !Enabled) Email = new(); }
        }

        public sealed class ChannelPolicy
        {
            public string MinSeverity { get; set; } = "info";
        }

        public sealed class EmailSettings
        {
            public bool Enabled { get; set; }
            public int Port { get; set; } = 587;
            public EmailSecurity Security { get; set; } = EmailSecurity.StartTls;
        }

        public enum EmailSecurity { None, StartTls, Tls }

        public sealed record PackagePolicy(bool AllowUnverified, int MaxSizeMegabytes = 50);
        """;

    private const string Readers = """
        namespace App.Web;

        public static class ObservabilityReader
        {
            public const string SectionName = "App:Observability";

            public static ObservabilitySettings Read(IConfiguration configuration) =>
                configuration.GetSection(SectionName).Get<ObservabilitySettings>() ?? new();
        }

        public sealed class ObservabilitySettings
        {
            public string? Endpoint { get; set; }
        }

        public static class RateLimits
        {
            public static int Read(IConfiguration configuration)
            {
                var section = configuration.GetSection("App:RateLimiting");
                return section.GetValue<int?>("PerMinute") ?? 240;
            }

            public static TimeSpan Revalidation(IConfiguration configuration) =>
                configuration.GetValue<TimeSpan?>("App:Security:Revalidation") ?? TimeSpan.FromMinutes(1);

            public static string? Otlp => Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        }

        public sealed class MonitoringHost(AppOptions options)
        {
            public bool On => options.Monitoring.Enabled;
        }
        """;

    private static MemoryFiles Repo() => new(new Dictionary<string, string>
    {
        ["src/App/Configuration/AppOptions.cs"] = Root,
        ["src/App/Notifications/NotificationSettings.cs"] = Runtime,
        ["src/App/Web/Readers.cs"] = Readers,
        ["src/App/Web/appsettings.json"] = """{ "App": { "Monitoring": { "MaxSeries": 200 } } }""",
    });

    private static string Hash(IRepoFiles files, string key) => new SettingsIndex(files).HashOf(key);

    private static MemoryFiles Edit(MemoryFiles files, string path, string from, string to)
    {
        var text = files.Get(path)!;
        Assert.Contains(from, text, StringComparison.Ordinal);
        return files.With(path, text.Replace(from, to, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("App:Monitoring:Enabled", "section App (AppOptions)")]
    [InlineData("App:PublicBaseUrl", "section App (AppOptions)")]
    [InlineData("App:Observability:Endpoint", "section App:Observability (ObservabilitySettings)")]
    [InlineData("App:RateLimiting:PerMinute", "keyed reads of App:RateLimiting")]
    [InlineData("App:Security:Revalidation", "path")]
    [InlineData("runtime:NotificationSettings.Channels.<channel>.MinSeverity", "runtime NotificationSettings")]
    [InlineData("runtime:PackagePolicy.MaxSizeMegabytes", "runtime PackagePolicy")]
    [InlineData("OTEL_EXPORTER_OTLP_ENDPOINT", "name")]
    [InlineData("App:Monitoring:Missing", "unresolved")]
    [InlineData("runtime:NoSuchSettings.Enabled", "unresolved")]
    public void Keys_resolve_to_their_binding(string key, string how) => Assert.Equal(how, new SettingsIndex(Repo()).Resolve(key).How);

    [Fact]
    public void A_property_contributes_its_declaration_its_own_uses_and_the_reads_through_its_parent()
    {
        var parts = new SettingsIndex(Repo()).Resolve("App:Monitoring:Enabled").Parts.ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("[Required] public bool Enabled { get; set; } = true;", parts["decl:MonitoringOptions.Enabled"]);
        Assert.Equal("public MonitoringOptions Monitoring { get; set; } = new();", parts["decl:AppOptions.Monitoring"]);
        Assert.Contains("public bool Effective => Enabled && MaxSeries > 0;", parts.Values);
        Assert.Contains("public bool On => options.Monitoring.Enabled;", parts.Values);
        // Comments do not count, and a constant of the same value that is not a section name binds nothing.
        Assert.DoesNotContain(parts.Values, v => v.Contains("Turns monitoring on", StringComparison.Ordinal));
        Assert.DoesNotContain(parts.Keys, k => k.Contains("ProductName", StringComparison.Ordinal));
    }

    [Fact]
    public void Unrelated_members_with_the_same_name_change_nothing()
    {
        var before = Repo();
        var after = before
            .With("src/App/Licensing/LicensingOptions.cs", """
                public sealed class LicensingOptions
                {
                    public bool Enabled { get; set; } = true;
                    public string? Email { get; set; }
                    public int Port { get; set; } = 443;
                }
                public sealed class LicenseService(LicensingOptions options, EmailSettings email)
                {
                    public bool Active => options.Enabled && email.Port > 0;
                }
                """);
        after = Edit(after, "src/App/Notifications/NotificationSettings.cs", "if (Email.Enabled && !Enabled)", "if (Email.Enabled && !Enabled && Channels.Count > 0)");
        after = Edit(after, "src/App/Configuration/AppOptions.cs", "Turns monitoring on", "Switches the monitoring on");
        after = after.With("src/App/Web/appsettings.json", """{ "App": { "Monitoring": { "MaxSeries": 200 }, "Licensing": { "Enabled": false } } }""");
        foreach (var key in new[] { "App:Monitoring:Enabled", "runtime:NotificationSettings.Email.Port", "runtime:NotificationSettings.Channels.<channel>.MinSeverity",
                     "App:Observability:Endpoint", "App:RateLimiting:PerMinute", "runtime:PackagePolicy.AllowUnverified" })
            Assert.Equal(Hash(before, key), Hash(after, key));
    }

    [Theory]
    [InlineData("App:Monitoring:Enabled", "src/App/Configuration/AppOptions.cs", "public bool Enabled { get; set; } = true;", "public bool Enabled { get; set; }")]
    [InlineData("App:Monitoring:Enabled", "src/App/Web/Readers.cs", "options.Monitoring.Enabled;", "!options.Monitoring.Enabled;")]
    [InlineData("App:Monitoring:MaxSeries", "src/App/Web/appsettings.json", "200", "300")]
    [InlineData("App:Observability:Endpoint", "src/App/Web/Readers.cs", "public string? Endpoint { get; set; }", "public Uri? Endpoint { get; set; }")]
    [InlineData("App:RateLimiting:PerMinute", "src/App/Web/Readers.cs", "?? 240", "?? 120")]
    [InlineData("App:Security:Revalidation", "src/App/Web/Readers.cs", "FromMinutes(1)", "FromMinutes(5)")]
    [InlineData("runtime:NotificationSettings.Email.Security", "src/App/Notifications/NotificationSettings.cs", "None, StartTls, Tls", "StartTls, Tls")]
    [InlineData("runtime:NotificationSettings.Email", "src/App/Notifications/NotificationSettings.cs", "Port { get; set; } = 587", "Port { get; set; } = 25")]
    [InlineData("runtime:NotificationSettings.Channels.<channel>.MinSeverity", "src/App/Notifications/NotificationSettings.cs", "= \"info\"", "= \"warning\"")]
    [InlineData("runtime:PackagePolicy.MaxSizeMegabytes", "src/App/Notifications/NotificationSettings.cs", "MaxSizeMegabytes = 50", "MaxSizeMegabytes = 80")]
    [InlineData("runtime:NotificationSettings.Enabled", "src/App/Notifications/NotificationSettings.cs", "public bool Enabled { get; set; } = false;", "public bool Enabled { get; set; } = true;")]
    public void A_change_of_the_definition_or_a_read_of_the_key_changes_its_hash(string key, string path, string from, string to)
    {
        var before = Repo();
        Assert.True(new SettingsIndex(before).Resolve(key).Resolved);
        Assert.NotEqual(Hash(before, key), Hash(Edit(before, path, from, to), key));
    }

    [Fact]
    public void A_renamed_property_is_reported_unresolved()
    {
        var renamed = Edit(Repo(), "src/App/Configuration/AppOptions.cs", "public int MaxSeries { get; set; } = 100;", "public int SeriesLimit { get; set; } = 100;");
        // Still configured in appsettings.json: that value is all that is left of it.
        Assert.Equal("path", new SettingsIndex(renamed).Resolve("App:Monitoring:MaxSeries").How);
        var gone = renamed.With("src/App/Web/appsettings.json", "{}");
        Assert.Equal(["App:Monitoring:MaxSeries"], new SettingsIndex(gone).Unresolved(["App:Monitoring:MaxSeries", "App:Monitoring:Enabled"]));
        Assert.Equal(["runtime:EmailSettings.Missing"], new SettingsIndex(Repo()).Unresolved(["runtime:EmailSettings.Missing", "runtime:EmailSettings.Port"]));
    }
}
