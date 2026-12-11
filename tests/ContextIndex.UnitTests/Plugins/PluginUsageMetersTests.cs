// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Plugins;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>
/// The SDK side of the plugin usage channel (plugin API 1.6): the meter name grammar, manifest declarations with wildcards for class suffixes,
/// the limits, the manifest member <c>usageMeters</c> (it needs plugin API 1.6) and the default of older hosts, which records nothing.
/// </summary>
public sealed class PluginUsageMetersTests
{
    private static string Manifest(int minor, string meters) => $$"""
        {
          "schemaVersion": 1, "id": "acme.proto-analyzer", "name": "Proto analyzer", "version": "2.1.0", "publisher": { "name": "Acme" },
          "license": "MIT", "pluginApiVersion": 1, "pluginApiMinorVersion": {{minor}}, "host": { "minVersion": "1.0.0" },
          "capabilities": ["content-analyzer"], "activation": { "requiresRestart": false }, "usageMeters": [{{meters}}]
        }
        """;

    private static (PluginManifest Manifest, IReadOnlyList<string> Errors) Read(string json)
    {
        var manifest = PluginManifestReader.Parse(Encoding.UTF8.GetBytes(json), out var error);
        Assert.True(manifest is not null, error);
        return (manifest, PluginManifestReader.Validate(manifest));
    }

    [Theory]
    [InlineData("licence.valid", true)]
    [InlineData("workers.dgpu.3-4", true)]
    [InlineData("combination.dgpu-npu", true)]
    [InlineData("mode", true)]
    [InlineData("17-plus", true)]
    [InlineData("Licence.valid", false)]
    [InlineData("combination.dgpu+npu", false)]
    [InlineData("a..b", false)]
    [InlineData(".a", false)]
    [InlineData("a.", false)]
    [InlineData("a_b", false)]
    [InlineData("a b", false)]
    [InlineData("path/to/file", false)]
    [InlineData(@"C:\Users\me", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Meter_names_are_lower_case_letters_digits_dots_and_dashes(string? name, bool valid)
    {
        Assert.Equal(valid, PluginUsageMeters.IsValidName(name));
    }

    [Fact]
    public void Names_are_limited_in_length()
    {
        Assert.True(PluginUsageMeters.IsValidName(new string('a', PluginUsageMeters.MaxNameLength)));
        Assert.False(PluginUsageMeters.IsValidName(new string('a', PluginUsageMeters.MaxNameLength + 1)));
        Assert.True(PluginUsageMeters.IsValidClass(new string('b', PluginUsageMeters.MaxClassLength)));
        Assert.False(PluginUsageMeters.IsValidClass(new string('b', PluginUsageMeters.MaxClassLength + 1)));
        // A pattern leaves room for at least one more segment.
        Assert.False(PluginUsageMeters.IsValidDeclaration(new string('a', PluginUsageMeters.MaxNameLength - 1) + ".*"));
        Assert.True(PluginUsageMeters.IsValidDeclaration(new string('a', PluginUsageMeters.MaxNameLength - 2) + ".*"));
    }

    [Fact]
    public void A_pattern_declares_every_class_below_it_but_not_itself()
    {
        IReadOnlyList<string> declared = ["licence.valid", "mode.*", "workers.*"];
        Assert.True(PluginUsageMeters.IsDeclared(declared, "licence.valid"));
        Assert.False(PluginUsageMeters.IsDeclared(declared, "licence.trial"));
        Assert.True(PluginUsageMeters.IsDeclared(declared, "mode.selected"));
        Assert.True(PluginUsageMeters.IsDeclared(declared, "workers.dgpu.3-4"));
        Assert.False(PluginUsageMeters.IsDeclared(declared, "mode"));
        Assert.False(PluginUsageMeters.IsDeclared(declared, "modes.selected"));
        Assert.False(PluginUsageMeters.IsDeclared(declared, "mode.Selected"));
        Assert.False(PluginUsageMeters.IsDeclared(null, "licence.valid"));
        Assert.False(PluginUsageMeters.IsDeclared([], "licence.valid"));
        Assert.False(PluginUsageMeters.IsDeclared(["*"], "anything"));
    }

    [Fact]
    public void The_manifest_declares_meters_under_plugin_api_1_6()
    {
        var (manifest, errors) = Read(Manifest(6, "\"licence.valid\", \"mode.*\""));
        Assert.Empty(errors);
        Assert.Equal(["licence.valid", "mode.*"], manifest.UsageMeters);
        Assert.Equal(6, PluginApiRevisions.UsageMeters);
        Assert.True(PluginApiRevisions.UsageMeters <= PluginSdk.ApiMinorVersion);

        var (_, older) = Read(Manifest(5, "\"licence.valid\""));
        Assert.Contains("usageMeters need plugin API 1.6: set pluginApiMinorVersion to 6 or higher.", older);

        // Without meters a manifest is unchanged (empty list).
        var (none, noErrors) = Read(Manifest(3, ""));
        Assert.Empty(none.UsageMeters);
        Assert.Empty(noErrors);
    }

    [Fact]
    public void Invalid_duplicate_and_too_many_declarations_are_refused()
    {
        var (_, errors) = Read(Manifest(6, "\"Bad Name\", \"*\", \"mode.*\", \"mode.*\", \"a.+\""));
        Assert.Contains(errors, e => e.Contains("'Bad Name'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'*'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'a.+'", StringComparison.Ordinal));
        Assert.Contains("usageMeters lists 'mode.*' more than once.", errors);

        var many = string.Join(", ", Enumerable.Range(0, PluginUsageMeters.MaxDeclared + 1).Select(i => $"\"m{i}\""));
        var (_, tooMany) = Read(Manifest(6, many));
        Assert.Contains($"usageMeters declares more than {PluginUsageMeters.MaxDeclared} entries.", tooMany);
    }

    [Fact]
    public void Hosts_before_plugin_api_1_6_record_nothing()
    {
        IPluginHost host = new FakePluginHost("acme.proto-analyzer", "instance", DateTimeOffset.UnixEpoch);
        var usage = host.Usage;
        Assert.Same(PluginUsageMeters.Disabled, usage);
        Assert.False(usage.IsEnabled);
        usage.Count("licence.valid");
        usage.Set("mode", "selected");
    }
}
