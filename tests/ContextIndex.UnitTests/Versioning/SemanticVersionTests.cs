// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Versioning;

namespace ContextIndex.UnitTests.Versioning;

public sealed class SemanticVersionTests
{
    [Fact]
    public void Precedence_follows_the_semver_specification_example()
    {
        // https://semver.org/#spec-item-11
        string[] ordered = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0",
                            "1.0.1", "1.1.0-rc.1", "1.1.0", "2.0.0", "10.0.0"];
        var parsed = ordered.Select(v => SemanticVersion.Parse(v)).ToList();
        for (var i = 1; i < parsed.Count; i++)
        {
            Assert.True(parsed[i - 1] < parsed[i], $"{parsed[i - 1]} < {parsed[i]}");
            Assert.True(parsed[i] > parsed[i - 1]);
        }
        Assert.Equal(ordered, parsed.OrderBy(v => v).Select(v => v.ToString()));
    }

    [Fact]
    public void Build_metadata_is_ignored_for_precedence_but_kept_in_the_text()
    {
        var a = SemanticVersion.Parse("1.2.3+abc");
        var b = SemanticVersion.Parse("1.2.3+def.1");
        Assert.Equal(0, a.CompareTo(b));
        Assert.True(a == b);
        Assert.Equal("1.2.3+abc", a.ToString());
        Assert.Equal("1.2.3", a.Core);
        Assert.Equal("1.0.0-dev+f75f9a4244c8", SemanticVersion.Parse("1.0.0-dev+f75f9a4244c8").ToString());
    }

    [Theory]
    [InlineData("v1.2.3", true, "1.2.3")]
    [InlineData("V2.0.0-rc.1", true, "2.0.0-rc.1")]
    [InlineData("v1.2.3", false, null)]
    [InlineData("1.2", false, null)]
    [InlineData("1.2.3.4", false, null)]
    [InlineData("01.2.3", false, null)]
    [InlineData("1.2.3-01", false, null)]
    [InlineData("1.2.3-", false, null)]
    [InlineData("1.2.3-a..b", false, null)]
    [InlineData("1.2.3+", false, null)]
    [InlineData("1.2.3-ä", false, null)]
    [InlineData("-1.2.3", false, null)]
    [InlineData(" 1.2.3", false, null)]
    [InlineData("1.2.3-0a", false, "1.2.3-0a")]
    [InlineData("1.2.3+001", false, "1.2.3+001")]
    [InlineData("99999999999999999999.0.0", false, null)]
    public void Parsing_accepts_only_valid_versions(string text, bool allowTagPrefix, string? expected)
    {
        var ok = SemanticVersion.TryParse(text, out var version, allowTagPrefix);
        Assert.Equal(expected is not null, ok);
        if (expected is not null) Assert.Equal(expected, version!.ToString());
    }

    [Fact]
    public void Hostile_input_is_rejected_cheaply()
    {
        Assert.False(SemanticVersion.TryParse(new string('1', 10_000), out _));
        Assert.False(SemanticVersion.TryParse("1.0.0-" + string.Join('.', Enumerable.Repeat("a", 200)), out _));
        Assert.False(SemanticVersion.TryParse(null, out _));
        Assert.Throws<FormatException>(() => SemanticVersion.Parse("nope"));
    }

    [Fact]
    public void Numeric_prerelease_identifiers_beyond_long_compare_numerically()
    {
        Assert.True(SemanticVersion.Parse("1.0.0-99999999999999999999") > SemanticVersion.Parse("1.0.0-9999999999999999999"));
        Assert.True(SemanticVersion.Parse("1.0.0-1") < SemanticVersion.Parse("1.0.0-a"));
    }
}
