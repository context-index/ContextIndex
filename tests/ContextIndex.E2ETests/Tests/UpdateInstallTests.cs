// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Infrastructure.Updates.Install;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server that can install the newer release of its last check from the application: a fake archive installation in its root folder, the
/// verified archive in the data directory, an environment probe that reports a writable folder, and a process runner that test-starts
/// nothing for real. The browser test goes through Install update → Ready to restart → Restart and install → Restarting; the test host
/// records the stop and keeps running (it is never restarted).
/// </summary>
public sealed class UpdateInstallServerFixture : ServerFixture
{
    public static string NewerVersion => $"{ProductInfo.Current.Semantic.Major}.{ProductInfo.Current.Semantic.Minor + 1}.0";
    private static bool Windows => OperatingSystem.IsWindows();
    private static string Rid => ProductInfo.RuntimeIdentifier;
    private readonly string programs = Path.Combine(Path.GetTempPath(), "ci-e2e-install-" + Guid.NewGuid().ToString("N")[..8]);

    private sealed class Probe(string root) : IInstallEnvironmentProbe
    {
        public Task<InstallEnvironment> ProbeAsync(long? archiveBytes, CancellationToken cancellationToken) => Task.FromResult(new InstallEnvironment
        {
            Deployment = DeploymentKind.Direct, Layout = new InstallationLayout(root, null), Windows = Windows, ParentWritable = true, Account = "contextindex",
            ServiceManager = UpdateServiceManager.None, Provider = DatabaseProvider.Sqlite,
        });
    }

    /// <summary>Test starts answer the new version; the Windows helper reports "ready" at once and does nothing else.</summary>
    private sealed class Runner : IUpdateProcessRunner
    {
        public Task<(int ExitCode, string Output)> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult((0, NewerVersion));

        public int Start(ProcessStartInfo startInfo)
        {
            var arguments = startInfo.ArgumentList;
            var index = arguments.IndexOf("-ParamsFile");
            if (index >= 0)
            {
                var parameters = JsonSerializer.Deserialize<WindowsUpdateHelper.Parameters>(File.ReadAllText(arguments[index + 1]),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                File.WriteAllText(parameters.Ready, "Apply");
            }
            return 1;
        }
    }

    private string Root => Path.Combine(programs, $"contextindex-{ProductInfo.Current.Semantic.Core}-{Rid}");

    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Updates:Repository"] = "acme/contextindex" },
        ConfigureServices = s =>
        {
            s.AddSingleton<IInstallEnvironmentProbe>(new Probe(Root));
            s.AddSingleton<IUpdateProcessRunner>(new Runner());
        },
    };

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    protected override async Task SeedAsync(AppServer app)
    {
        Write(Path.Combine(Root, "web", Windows ? "ContextIndex.Web.exe" : "ContextIndex.Web"), "old");
        Write(Path.Combine(Root, "web", "appsettings.json"), "{ }");
        Write(Path.Combine(Root, "cli", Windows ? "contextindex.exe" : "contextindex"), "old");
        Write(Path.Combine(Root, "VERSION"), ProductInfo.Current.Version);

        var assetName = UpdateDownloadService.ArchiveName(NewerVersion, Rid);
        var archive = Path.Combine(app.DataDirectory, "updates", NewerVersion, assetName);
        var top = $"contextindex-{NewerVersion}-{Rid}";
        var files = new Dictionary<string, string>
        {
            [Windows ? "web/ContextIndex.Web.exe" : "web/ContextIndex.Web"] = "new", ["web/appsettings.json"] = "{ }",
            [Windows ? "cli/contextindex.exe" : "cli/contextindex"] = "new", ["VERSION"] = NewerVersion,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
        if (archive.EndsWith(".zip", StringComparison.Ordinal))
        {
            using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
            foreach (var (name, content) in files)
            {
                using var stream = zip.CreateEntry(top + "/" + name).Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }
        else
        {
            await using var file = File.Create(archive);
            await using var gzip = new GZipStream(file, CompressionLevel.Fastest);
            await using var tar = new TarWriter(gzip, TarEntryFormat.Pax);
            foreach (var (name, content) in files)
                await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, top + "/" + name)
                {
                    DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)), Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                });
        }
        var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(archive)));
        await File.WriteAllTextAsync(archive + ".sha256", $"{sha}  {assetName}\n");

        var state = new UpdateCheckState
        {
            CheckedAt = DateTimeOffset.UtcNow.AddMinutes(-5), Success = true, Repository = "acme/contextindex",
            Releases =
            [
                new ReleaseInfo("v" + NewerVersion, NewerVersion, "ContextIndex " + NewerVersion, false, DateTimeOffset.UtcNow.AddDays(-1), null, "## Added\n\n- Faster search",
                [
                    new ReleaseAsset(assetName, new FileInfo(archive).Length, $"https://github.com/acme/contextindex/releases/download/v{NewerVersion}/{assetName}", sha),
                    new ReleaseAsset(UpdateDownloadService.ChecksumsAssetName, 200, $"https://github.com/acme/contextindex/releases/download/v{NewerVersion}/SHA256SUMS.txt", null),
                ]),
            ],
        };
        await app.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Settings.Add(new SettingEntry { Key = "updates.state", Value = JsonSerializer.Serialize(state, new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
            await db.SaveChangesAsync();
        });
        await app.Services.GetRequiredService<UpdateService>().GetStatusAsync(CancellationToken.None);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        try
        {
            if (Directory.Exists(programs)) Directory.Delete(programs, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}

/// <summary>Administration → Updates: installing the newer release from the application, without restarting the test server.</summary>
public sealed class UpdateInstallTests(UpdateInstallServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<UpdateInstallServerFixture>(fixture, playwright), IClassFixture<UpdateInstallServerFixture>
{
    [Fact]
    public async Task An_administrator_prepares_the_release_and_restarts_into_it()
    {
        await GotoAsync("/admin/updates?tab=available");
        var install = Page.Locator("[data-ui-id='admin.updates.upgrade.install']");
        await Expect(install).ToHaveAttributeAsync("data-phase", "idle");
        await Expect(install).ToContainTextAsync("Install from the application");

        await Page.Locator("[data-ui-id='admin.updates.upgrade.install.start']").ClickAsync();
        await Expect(install).ToHaveAttributeAsync("data-phase", "ready-to-restart", new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("update-install-ready")).ToContainTextAsync($"ContextIndex {UpdateInstallServerFixture.NewerVersion} is ready to install.");

        await Page.Locator("[data-ui-id='admin.updates.upgrade.install.restart']").ClickAsync();
        var dialog = Page.GetByRole(Microsoft.Playwright.AriaRole.Dialog);
        await Expect(dialog).ToContainTextAsync($"Restart and install {UpdateInstallServerFixture.NewerVersion}?");
        await dialog.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Restart and install" }).ClickAsync();
        await Expect(install).ToHaveAttributeAsync("data-phase", "restarting");
        await Expect(Page.GetByTestId("update-install-restarting")).ToContainTextAsync("This page reconnects when the server is back.");

        // The test host only recorded the stop; the installation waits for the switch that Program does after the stop. The page shows
        // "restarting" as soon as the phase changes; the service asks the host to stop only after it started the Windows helper and wrote
        // the audit event, so wait for the request instead of reading it at once.
        var host = Fixture.Server.Services.GetRequiredService<ContextIndex.Web.InAppUpdateHost>();
        var updates = Fixture.Server.Services.GetRequiredService<InAppUpdateService>();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!(host.Requested && updates.ExitPending) && DateTime.UtcNow < deadline) await Task.Delay(100);
        Assert.True(host.Requested, "The installation did not ask the host to stop within 30 seconds.");
        Assert.True(updates.ExitPending);
        await AssertHealthyAsync();
    }
}
