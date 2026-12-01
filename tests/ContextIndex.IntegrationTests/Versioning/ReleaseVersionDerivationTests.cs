// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;

namespace ContextIndex.IntegrationTests.Versioning;

/// <summary>
/// The version a build derives from <c>Directory.Build.props</c> (docs/VERSIONING.md, "Version plan"): the first release tag
/// <c>v0.9.0-beta.1</c> (the release workflow passes <c>-p:ContextIndexReleaseVersion=0.9.0-beta.1</c>, see
/// <c>scripts/release/validate-tag.sh</c>, whose self-test covers the tag itself) produces 0.9.0-beta.1 for assemblies, the
/// NuGet package and every surface reading <see cref="ProductInfo"/>; every other build is <c>0.9.0-dev</c>. Evaluation only
/// (<c>dotnet msbuild -getProperty</c>): nothing is built or written.
/// </summary>
public sealed class ReleaseVersionDerivationTests
{
    private static readonly string[] Properties = ["Version", "PackageVersion", "FileVersion", "AssemblyVersion", "ContextIndexChannel", "ContextIndexVersionPrefix"];

    private static async Task<IReadOnlyDictionary<string, string>> EvaluateAsync(string project, params string[] globalProperties)
    {
        var root = PluginLoaderTests.FindRepositoryRoot() ?? throw new InvalidOperationException("Repository root not found.");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        // The test host may run inside an MSBuild process; its MSBuild variables must not leak into the child evaluation.
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(key);
        start.Environment["DOTNET_NOLOGO"] = "true";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true";
        start.ArgumentList.Add("msbuild");
        start.ArgumentList.Add(Path.Combine(root, project));
        foreach (var property in Properties) start.ArgumentList.Add("-getProperty:" + property);
        foreach (var property in globalProperties) start.ArgumentList.Add("-p:" + property);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        var text = await output;
        Assert.True(process.ExitCode == 0, text + await error);
        var json = JsonDocument.Parse(text[text.IndexOf('{', StringComparison.Ordinal)..]);
        return json.RootElement.GetProperty("Properties").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_first_release_tag_produces_0_9_0_beta_1_everywhere()
    {
        // What release.yml passes for the tag v0.9.0-beta.1.
        var tag = SemanticVersion.Parse("v0.9.0-beta.1", allowTagPrefix: true);
        Assert.True(tag.IsPrerelease);
        var release = "ContextIndexReleaseVersion=" + tag.Core;

        var product = await EvaluateAsync(Path.Combine("src", "ContextIndex.Infrastructure", "ContextIndex.Infrastructure.csproj"), release);
        Assert.Equal("0.9.0-beta.1", product["Version"]);
        Assert.Equal("0.9.0-beta.1", product["PackageVersion"]);
        Assert.Equal("0.9.0.0", product["FileVersion"]);
        // Binding identity of product assemblies: the major version.
        Assert.Equal("0.0.0.0", product["AssemblyVersion"]);
        Assert.Equal(ReleaseChannels.Prerelease, product["ContextIndexChannel"]);

        // The plugin SDK package carries the release version; its binding identity stays the plugin API version.
        var sdk = await EvaluateAsync(Path.Combine("src", "ContextIndex.Plugins.Sdk", "ContextIndex.Plugins.Sdk.csproj"), release);
        Assert.Equal("0.9.0-beta.1", sdk["PackageVersion"]);
        Assert.Equal($"{PluginSdk.ApiVersion}.0.0.0", sdk["AssemblyVersion"]);
        Assert.Equal("0.9.0.0", sdk["FileVersion"]);

        // UI, API, MCP and CLI show ProductInfo.Current, read from these attributes (InformationalVersion = Version + "+" + commit).
        var build = ProductInfo.Parse("0.9.0-beta.1+0123456789abcdef0123456789abcdef01234567", product["ContextIndexChannel"], "2026-12-01T10:00:00Z", "owner/repo", null);
        Assert.Equal("0.9.0-beta.1", build.Version);
        Assert.Equal(ReleaseChannels.Prerelease, build.Channel);
        Assert.False(build.IsDevelopmentBuild);
        Assert.True(build.Semantic < SemanticVersion.Parse("0.9.0"));
    }

    [Fact]
    public async Task Builds_without_a_release_version_are_development_builds_of_the_planned_version()
    {
        var product = await EvaluateAsync(Path.Combine("src", "ContextIndex.Infrastructure", "ContextIndex.Infrastructure.csproj"));
        var prefix = product["ContextIndexVersionPrefix"];
        Assert.True(SemanticVersion.TryParse(prefix, out var planned) && !planned.IsPrerelease, prefix);
        Assert.Equal(prefix + "-dev", product["Version"]);
        Assert.Equal(prefix + ".0", product["FileVersion"]);
        Assert.Equal(ReleaseChannels.Development, product["ContextIndexChannel"]);

        var build = ProductInfo.Parse(prefix + "-dev+f75f9a4244c85de6953b75d43fb081194889e3ad", product["ContextIndexChannel"], null, null, null);
        Assert.Equal(prefix + "-dev+f75f9a4244c8", build.Version);
        Assert.True(build.IsDevelopmentBuild);
        Assert.True(build.Semantic < planned);
        // This test run is a development build of the same planned version.
        Assert.Equal(prefix, $"{ProductInfo.Current.Semantic.Major}.{ProductInfo.Current.Semantic.Minor}.{ProductInfo.Current.Semantic.Patch}");
    }

    [Theory]
    [InlineData("0.9.0", "stable")]
    [InlineData("1.0.0-rc.1", "prerelease")]
    public async Task Later_release_tags_derive_their_channel(string version, string channel)
    {
        var product = await EvaluateAsync(Path.Combine("src", "ContextIndex.Infrastructure", "ContextIndex.Infrastructure.csproj"), "ContextIndexReleaseVersion=" + version);
        Assert.Equal(version, product["Version"]);
        Assert.Equal(channel, product["ContextIndexChannel"]);
    }
}
