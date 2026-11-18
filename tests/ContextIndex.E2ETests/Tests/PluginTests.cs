using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Plugin approval as documented in docs/PLUGINS.md: the sample plugin is copied into the data directory's plugins
/// folder, shown as "not approved" with its SHA-256, approved via configuration and a restart, and revoked again.
/// </summary>
public sealed class PluginTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    [Fact]
    public async Task Unapproved_plugin_is_listed_with_its_hash_and_is_loaded_only_after_approval_and_restart()
    {
        var sample = FindSamplePlugin();
        var target = Path.Combine(Server.DataDirectory, "plugins", "proto");
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(sample)!, "ContextIndex.Samples.ProtoAnalyzer.*"))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        var hash = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(sample)));
        var enabled = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "true" };

        // Present but not approved.
        await Page.GotoAsync("about:blank"); // leave the circuit before the server stops
        await Fixture.RestartAsync(enabled);
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await GotoAsync("/admin/plugins");
        await Expect(Page.GetByText("Enabled for approved assemblies")).ToBeVisibleAsync();
        await Expect(Page.GetByText("0 approved assembly hash(es)")).ToBeVisibleAsync();
        var row = PluginRow;
        await Expect(row).ToContainTextAsync("ContextIndex.Samples.ProtoAnalyzer.dll");
        await Expect(row).ToContainTextAsync("Not approved");
        await Expect(row).ToContainTextAsync(hash);
        await row.GetByRole(AriaRole.Button, new() { Name = "Copy hash" }).ClickAsync();
        await ExpectSnackbarAsync("Copied to the clipboard.");
        Assert.Equal(hash, await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()"));
        // The approval snippet already contains the hash of the unapproved assembly.
        await Expect(Page.Locator(".ci-codeblock").Filter(new() { HasText = "appsettings.json" })).ToContainTextAsync($"\"{hash}\"");
        await Expect(Page.GetByText("Protocol Buffers", new() { Exact = true })).ToHaveCountAsync(0);

        // Approve: add the hash to the configuration and restart (plugins are loaded at startup).
        await Page.GotoAsync("about:blank"); // leave the circuit before the server stops
        await Fixture.RestartAsync(new Dictionary<string, string?>(enabled) { ["ContextIndex:Plugins:ApprovedSha256:0"] = hash });
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/plugins");
        await Expect(Page.GetByText("1 approved assembly hash(es)")).ToBeVisibleAsync();
        await Expect(PluginRow).ToContainTextAsync("Loaded");
        await Expect(PluginRow).ToContainTextAsync("Protocol Buffers (sample plugin)");
        await Expect(PluginRow).ToContainTextAsync("sample-proto");
        await Expect(Registry.Locator("tbody tr").Filter(new() { HasText = "Protocol Buffers" })).ToBeVisibleAsync();

        // Revoke: remove the hash and restart.
        await Page.GotoAsync("about:blank"); // leave the circuit before the server stops
        await Fixture.RestartAsync(enabled);
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/plugins");
        await Expect(PluginRow).ToContainTextAsync("Not approved");
        await Expect(Registry.Locator("tbody tr").Filter(new() { HasText = "Protocol Buffers" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    private ILocator Registry => Page.Locator(".mud-paper").Filter(new() { Has = Page.GetByText(new Regex("^Analyzer registry")) });

    private ILocator PluginRow =>
        Page.Locator(".mud-paper").Filter(new() { Has = Page.GetByText(new Regex("^Plugin assemblies")) }).Locator("tbody tr").First;

    private static string FindSamplePlugin()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var bin = Path.Combine(directory.FullName, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin");
        var dll = Directory.EnumerateFiles(bin, "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        Assert.True(dll is not null, "Build samples/ContextIndex.Samples.ProtoAnalyzer first (it is referenced by this test project).");
        return dll;
    }
}
