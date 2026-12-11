// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;

namespace ContextIndex.UnitTests.Versioning;

public sealed class ProductInfoTests
{
    private static readonly DateTimeOffset FileTime = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Release_builds_report_the_tag_version_channel_commit_and_build_time()
    {
        var build = ProductInfo.Parse("1.4.2+0123456789abcdef0123456789abcdef01234567", "stable", "2026-11-19T10:00:00Z", "acme/contextindex", FileTime);
        Assert.Equal("1.4.2", build.Version);
        Assert.Equal(ReleaseChannels.Stable, build.Channel);
        Assert.False(build.IsDevelopmentBuild);
        Assert.Equal("0123456789abcdef0123456789abcdef01234567", build.Commit);
        Assert.Equal("0123456789ab", build.ShortCommit);
        Assert.Equal(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero), build.BuildTimestamp);
        Assert.False(build.BuildTimestampApproximate);
        Assert.Equal("acme/contextindex", build.Repository);
        Assert.Equal("ContextIndex 1.4.2 (stable, commit 0123456789ab, built 2026-11-19T10:00:00Z)", build.Describe());

        var rc = ProductInfo.Parse("2.0.0-rc.1+abcdef1", "prerelease", null, null, FileTime);
        Assert.Equal("2.0.0-rc.1", rc.Version);
        Assert.Equal(ReleaseChannels.Prerelease, rc.Channel);
    }

    [Fact]
    public void Development_builds_can_never_look_like_releases()
    {
        var dev = ProductInfo.Parse("1.0.0-dev+f75f9a4244c85de6953b75d43fb081194889e3ad", "dev", null, null, FileTime);
        Assert.Equal("1.0.0-dev+f75f9a4244c8", dev.Version);
        Assert.True(dev.IsDevelopmentBuild);
        Assert.True(dev.Semantic.IsPrerelease);
        Assert.True(dev.BuildTimestampApproximate);
        Assert.Equal(FileTime, dev.BuildTimestamp);
        Assert.Contains("(file time)", dev.Describe(), StringComparison.Ordinal);

        // A channel claim that does not match the version is not trusted.
        Assert.Equal(ReleaseChannels.Development, ProductInfo.Parse("1.0.0-dev", "stable", null, null, null).Channel);
        Assert.Equal(ReleaseChannels.Development, ProductInfo.Parse("1.0.0", "prerelease", null, null, null).Channel);
        Assert.Equal(ReleaseChannels.Development, ProductInfo.Parse("1.0.0", null, null, null, null).Channel);
        // Missing or broken metadata degrades to an unknown development build.
        Assert.Equal("0.0.0-dev", ProductInfo.Parse(null, null, null, null, null).Version);
        Assert.Equal("0.0.0-dev", ProductInfo.Parse("garbage", "stable", "not a date", "../evil", null).Version);
        Assert.Null(ProductInfo.Parse("1.0.0", "stable", null, "../evil", null).Repository);
        Assert.Null(ProductInfo.Parse("1.0.0+not-a-commit", "stable", null, null, null).Commit);
    }

    [Theory]
    [InlineData("owner/repo", true)]
    [InlineData("my-org/Context.Index_2", true)]
    [InlineData("owner", false)]
    [InlineData("owner/repo/extra", false)]
    [InlineData("../repo", false)]
    [InlineData("owner/..", false)]
    [InlineData("owner/re po", false)]
    [InlineData("https://github.com/owner/repo", false)]
    public void Repository_names_are_validated(string value, bool valid) => Assert.Equal(valid, ProductInfo.IsRepositoryName(value));

    [Fact]
    public void Every_contextindex_assembly_of_this_build_carries_the_same_version()
    {
        var current = ProductInfo.Current;
        Assert.Equal(current.Version, ProductInfo.Read(typeof(ProductInfo).Assembly).Version);
        var assemblies = new[] { typeof(ProductInfo).Assembly, typeof(PluginSdk).Assembly, typeof(ContextIndex.Analyzers.BuiltInAnalyzers).Assembly };
        var versions = assemblies.Select(a => a.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion).Distinct().ToList();
        Assert.Single(versions);
        Assert.StartsWith(current.Semantic.Core.Split('+')[0], versions[0], StringComparison.Ordinal);
        Assert.Equal(current.Semantic.Core, PluginSdk.Version.Split('+')[0]);
        // Binding identity of the contract assemblies follows the plugin API version.
        Assert.Equal(PluginSdk.ApiVersion, typeof(PluginSdk).Assembly.GetName().Version!.Major);
        Assert.Equal(PluginSdk.ApiVersion, typeof(ProductInfo).Assembly.GetName().Version!.Major);
    }
}
