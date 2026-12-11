// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Analyzers.Manifests;

namespace ContextIndex.UnitTests.Analyzers.Manifests;

/// <summary>YAML manifests are parsed with a size cap and a node budget: nested aliases ("billion laughs") cannot exhaust CPU or memory.</summary>
public sealed class YamlManifestLimitsTests
{
    private static string BillionLaughs()
    {
        var yaml = new StringBuilder("name: laughs\na: &a [\"lol\",\"lol\",\"lol\",\"lol\",\"lol\",\"lol\",\"lol\",\"lol\",\"lol\"]\n");
        var previous = 'a';
        for (var level = 'b'; level <= 'j'; level++)
        {
            yaml.Append(level).Append(": &").Append(level).Append(" [");
            yaml.Append(string.Join(",", Enumerable.Repeat("*" + previous, 9)));
            yaml.Append("]\n");
            previous = level;
        }
        return yaml.Append("dependencies:\n  x: *j\n").ToString();
    }

    [Fact(Timeout = 10_000)]
    public async Task Nested_aliases_stop_at_the_node_budget_quickly()
    {
        await Task.Delay(0, TestContext.Current.CancellationToken);
        var stopwatch = Stopwatch.StartNew();
        var root = YamlLite.Parse(BillionLaughs(), out var error);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), stopwatch.Elapsed.ToString());
        Assert.NotNull(error);
        Assert.Contains("50000", error, StringComparison.Ordinal);
        Assert.Null(root["name"]);
    }

    [Fact(Timeout = 10_000)]
    public async Task A_pubspec_with_nested_aliases_is_reported_as_malformed()
    {
        await Task.Delay(0, TestContext.Current.CancellationToken);
        var manifest = PackageManifests.Pubspec("app/pubspec.yaml", BillionLaughs(), "repo");
        Assert.Contains(manifest.Problems, p => p.Contains("50000", StringComparison.Ordinal));
    }

    [Fact]
    public void Oversized_documents_are_not_parsed()
    {
        var root = YamlLite.Parse("name: big\n" + new string('#', YamlLite.MaxChars), out var error);
        Assert.NotNull(error);
        Assert.Null(root["name"]);
    }

    [Fact]
    public void Ordinary_aliases_still_work()
    {
        var root = YamlLite.Parse("base: &base\n  sdk: \">=3.0.0\"\nenvironment: *base\n", out var error);
        Assert.Null(error);
        Assert.Equal(">=3.0.0", root.Get("environment", "sdk")?.Text);
    }
}
