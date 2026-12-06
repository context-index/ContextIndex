// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Git;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Indexing of a project is serialized across processes (web host and command-line tool) by a lock file in
/// <c>&lt;data&gt;/locks</c>, and indexing never changes a plain source folder.
/// </summary>
public sealed class IndexingLeaseAndReadOnlyTests
{
    [Fact]
    public async Task The_command_line_tool_does_not_index_a_project_leased_by_another_process()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await env.CreateProjectAsync("legacy", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        var paths = env.Services.GetRequiredService<IDataPaths>();

        using (var lease = ProjectIndexLease.TryAcquire(paths, "legacy"))
        {
            Assert.NotNull(lease);
            var blocked = await CliRunner.RunAsync(env.DataDirectory, null, "index", "legacy");
            Assert.Equal(1, blocked.ExitCode);
            Assert.Contains("being indexed by another process", blocked.Error, StringComparison.Ordinal);
            Assert.Equal(0, await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.CountAsync(r => r.ProjectId == "legacy")));
        }

        var indexed = await CliRunner.RunAsync(env.DataDirectory, null, "index", "legacy");
        Assert.True(indexed.ExitCode == 0, indexed.Error);
        Assert.Equal(IndexRunStatus.Succeeded,
            await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.Where(r => r.ProjectId == "legacy").Select(r => r.Status).SingleAsync()));
    }

    [Fact]
    public async Task The_web_host_queues_runs_while_another_process_holds_the_lease()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        await factory.CreateIndexedProjectAsync("leased", new Dictionary<string, string> { ["readme.md"] = "# Leased\n" });
        var client = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        using var lease = ProjectIndexLease.TryAcquire(factory.Services.GetRequiredService<IDataPaths>(), "leased");
        Assert.NotNull(lease);

        var response = await client.PostAsync("/api/v1/manage/projects/leased/index", null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var runId = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        await Task.Delay(TimeSpan.FromSeconds(3));
        using var scope = factory.Services.CreateScope();
        var run = await scope.ServiceProvider.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().SingleAsync(r => r.Id == runId);
        Assert.Equal(IndexRunStatus.Queued, run.Status);
    }

    [Fact]
    public async Task Indexing_a_plain_folder_changes_nothing_in_it()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = env.CopyExamples("legacy-docs");
        File.WriteAllText(Path.Combine(docs, ".gitignore"), "drafts/\n");
        var before = GitFixture.Snapshot(docs);
        var attributesBefore = Directory.EnumerateFileSystemEntries(docs, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(p => $"{p}|{File.GetAttributes(p)}|{File.GetLastWriteTimeUtc(p).Ticks}").ToList();
        await env.CreateProjectAsync("plain", ("docs", docs, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("plain")).Status);
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("plain", full: true)).Status);
        Assert.Equal(before, GitFixture.Snapshot(docs));
        Assert.Equal(attributesBefore, Directory.EnumerateFileSystemEntries(docs, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(p => $"{p}|{File.GetAttributes(p)}|{File.GetLastWriteTimeUtc(p).Ticks}").ToList());
    }
}

/// <summary>Security-relevant defaults: an installation that is not configured is local, closed and offline.</summary>
public sealed class SecureDefaultsTests
{
    [Fact]
    public void Options_default_to_the_restrictive_choice()
    {
        var options = new ContextIndexOptions();
        Assert.Equal(DeploymentMode.Local, options.DeploymentMode);
        Assert.False(options.AllowInsecureHttp);
        // Plugin loading is on by default, but nothing is approved: no plugin runs until an administrator approves it.
        Assert.True(options.Plugins.Enabled);
        Assert.Empty(options.Plugins.ApprovedSha256);
        Assert.False(options.RemoteMcp.AllowDynamicClientRegistration);
        Assert.False(options.Oidc.Enabled);
        Assert.Empty(options.Oidc.AdministratorGroups);
        Assert.DoesNotContain("*", options.Git.AllowedRemoteHosts);
        Assert.Null(options.Models.DownloadBaseUrl);
        Assert.False(new EmbeddingProfile().AllowRemoteEndpoint);
        Assert.Equal("onnx", ModelCatalog.CreateDefaultProfile().Provider); // local model, no external API
    }

    [Fact]
    public void Shipped_configuration_approves_no_plugins_and_keeps_local_mode()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(root!, "src", "ContextIndex.Web", "appsettings.json")).Build();
        var options = configuration.GetSection(ContextIndexOptions.SectionName).Get<ContextIndexOptions>()!;
        Assert.Equal(DeploymentMode.Local, options.DeploymentMode);
        Assert.True(options.Plugins.Enabled);
        Assert.Empty(options.Plugins.ApprovedSha256);
        Assert.False(options.Oidc.Enabled);
        Assert.False(options.RemoteMcp.AllowDynamicClientRegistration);
        Assert.False(options.AllowInsecureHttp);
    }

    [Fact]
    public void Catalog_models_are_pinned_to_a_revision_and_checksums()
    {
        Assert.All(ModelCatalog.Models, m =>
        {
            Assert.Matches("^[0-9a-f]{40}$", m.Revision);
            Assert.StartsWith("https://", m.Repository, StringComparison.Ordinal);
            Assert.All(m.Files, f =>
            {
                Assert.Matches("^[0-9a-f]{64}$", f.Sha256);
                Assert.True(f.SizeBytes > 0);
                Assert.DoesNotContain("..", f.RemotePath, StringComparison.Ordinal);
                Assert.Equal(Path.GetFileName(f.LocalName), f.LocalName);
            });
        });
        foreach (var hostile in new[] { "../../evil", @"..\..\evil", "/etc/passwd", @"C:\Windows" })
        {
            var name = ModelCatalog.SafeDirectoryName(hostile);
            Assert.DoesNotContain('/', name);
            Assert.DoesNotContain('\\', name);
            Assert.DoesNotContain(':', name);
            Assert.False(name.StartsWith('.'), name);
        }
    }

    [Theory]
    [InlineData(false)] // turned off by an administrator: approvals are not even read
    [InlineData(true)]  // the default: on, but the file is not approved
    public void Unapproved_or_disabled_plugins_are_not_loaded(bool enabled)
    {
        var directory = TestPaths.NewTempDirectory("ci-noplugins-");
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "some"));
            File.WriteAllBytes(Path.Combine(directory, "some", "Some.Plugin.dll"), [0x4D, 0x5A]);
            var runtime = new Infrastructure.Plugins.PluginRuntime(new PluginOptions { Enabled = enabled }, directory, Path.Combine(directory, "native"),
                Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
            var approvalsRead = false;
            runtime.LoadAtStartup(() => { approvalsRead = true; return []; });
            // Nothing is loaded or contributed either way.
            if (!enabled) Assert.False(approvalsRead);
            Assert.Empty(runtime.Current.Plugins);
            Assert.Empty(runtime.StartupSourceConnectors);
            Assert.Empty(runtime.StartupEmbeddingProviderFactories);
            Assert.DoesNotContain(runtime.Describe(), p => p.State == Infrastructure.Plugins.PluginRuntimeState.Active);
        }
        finally
        {
            TestPaths.TryDeleteDirectory(directory);
        }
    }
}
