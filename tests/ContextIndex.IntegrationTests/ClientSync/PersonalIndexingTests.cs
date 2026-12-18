// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.ClientSync.ClientSyncTestHost;
using ClientSourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;
using Routes = ContextIndex.Core.ClientAgents.ClientAgentProtocol.Routes;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// Personal projects in the indexing pipeline, end to end on the real endpoints, on SQLite and PostgreSQL (the personal project's knowledge
/// database is a dedicated SQLite file on both, owner decision Q12): an agent enrolls, adds a folder, syncs it and commits; the commit queues an
/// index run (trigger <c>client-sync</c>) that reads the folder from the content store; the owner finds a snippet through
/// <c>/api/v1/search</c> and the MCP search tool, another user, an "all projects" reader and an administrator do not; a changed file is the only
/// file indexed again, a renamed file moves, a deleted file leaves the index; removing a folder keeps or deletes its server copy.
/// </summary>
public sealed class PersonalIndexingTests
{
    private const string QueryWord = "quokkaledger";
    private const string Marker = "tangerinevault";
    private const string OtherMarker = "cobaltharbor";

    private static readonly byte[] Alpha = Encoding.UTF8.GetBytes(
        "namespace Notes;\n\n/// <summary>The " + QueryWord + " keeps the " + Marker + " of the team.</summary>\npublic sealed class Alpha\n{\n    public int Value { get; set; }\n}\n");
    private static readonly byte[] Beta = "namespace Notes;\n\npublic sealed class Beta\n{\n    public string Name { get; set; } = \"\";\n}\n"u8.ToArray();
    private static readonly byte[] Readme = "# Notes\n\nPersonal notes about the application and its build.\n"u8.ToArray();

    private static async Task<(ClientSyncTestHost Host, PostgresTestDatabase? Database)> CreateAsync(bool postgres)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
            database = new PostgresTestDatabase();
            await database.InitializeAsync();
        }
        var host = new ClientSyncTestHost(database?.ConnectionString);
        // No debounce in tests: a commit queues its run at once.
        await host.StartAsync(new ClientAgentPolicy { Enabled = true, PersonalIndexing = new ClientAgentPersonalIndexing { DebounceSeconds = 0 } });
        host.Services.GetRequiredService<FeatureUsageCounters>().Enabled = true;
        return (host, database);
    }

    private static async Task DisposeAsync(ClientSyncTestHost host, PostgresTestDatabase? database)
    {
        await host.DisposeAsync();
        if (database is not null) await database.DisposeAsync();
    }

    // ---- The protocol --------------------------------------------------------------------------------------------------------------------

    private static async Task<ClientSyncSessionInfo> OpenAsync(HttpClient client, Guid sourceId, long generation, ClientSyncMode mode) =>
        await ReadAsync(await client.PostAsync(Url(Routes.Sessions, ("sourceId", sourceId)),
            Json(new OpenClientSyncSessionRequest(generation, mode), Types.OpenClientSyncSessionRequest)), Types.ClientSyncSessionInfo);

    private static async Task UploadAsync(HttpClient client, IReadOnlyList<string> missing, params byte[][] contents)
    {
        var wanted = missing.ToHashSet(StringComparer.Ordinal);
        var upload = contents.Where(c => wanted.Remove(HashOf(c))).ToArray();
        if (upload.Length == 0) return;
        var stored = await ReadAsync(await client.PostAsync(Url(Routes.Packs), Pack(upload)), Types.ClientPackResult);
        Assert.Empty(stored.Invalid);
    }

    private static async Task<ClientCommitResult> CommitAsync(HttpClient client, Guid sessionId) =>
        await ReadAsync(await client.PostAsync(Url(Routes.SessionCommit, ("sessionId", sessionId)), new StringContent("{}", Encoding.UTF8, "application/json")),
            Types.ClientCommitResult);

    /// <summary>A full sync of <paramref name="files"/> at <paramref name="generation"/>.</summary>
    private static async Task<ClientCommitResult> FullSyncAsync(HttpClient client, Guid sourceId, long generation, params (string Path, byte[] Content)[] files)
    {
        var session = await OpenAsync(client, sourceId, generation, ClientSyncMode.Full);
        var result = await ReadAsync(await client.PutAsync(Url(Routes.SessionManifest, ("sessionId", session.SessionId)),
            Ndjson(files.Select(f => EntryOf(f.Path, f.Content)).OrderBy(e => e.Path, StringComparer.Ordinal), Types.ClientManifestEntry)), Types.ClientManifestResult);
        Assert.Empty(result.Rejected);
        await UploadAsync(client, result.Missing, files.Select(f => f.Content).ToArray());
        return await CommitAsync(client, session.SessionId);
    }

    /// <summary>A delta sync with <paramref name="changes"/>; <paramref name="contents"/> are uploaded when the server lacks them.</summary>
    private static async Task<ClientCommitResult> DeltaSyncAsync(HttpClient client, Guid sourceId, long generation, IEnumerable<ClientChangeEntry> changes,
        params byte[][] contents)
    {
        var session = await OpenAsync(client, sourceId, generation, ClientSyncMode.Delta);
        var result = await ReadAsync(await client.PutAsync(Url(Routes.SessionChanges, ("sessionId", session.SessionId)), Ndjson(changes, Types.ClientChangeEntry)),
            Types.ClientManifestResult);
        Assert.Empty(result.Rejected);
        await UploadAsync(client, result.Missing, contents);
        return await CommitAsync(client, session.SessionId);
    }

    private static ClientChangeEntry Upsert(string path, byte[] content) =>
        new(ClientChangeOperation.Upsert, path) { Hash = HashOf(content), Size = content.Length, Modified = 1_700_000_100_000 };

    // ---- Indexing ------------------------------------------------------------------------------------------------------------------------

    /// <summary>Waits until the project has <paramref name="count"/> finished client-sync runs, waits until the server handled the end of the last one, and returns it.</summary>
    private static async Task<IndexRun> WaitForRunAsync(ClientSyncTestHost host, string projectId, int count)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(3);
        while (true)
        {
            using (var scope = host.Services.CreateScope())
            {
                var runs = await scope.ServiceProvider.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking()
                    .Where(r => r.ProjectId == projectId && r.Trigger == IndexTrigger.ClientSync).ToListAsync();
                var finished = runs.Where(r => r.Status is not (IndexRunStatus.Queued or IndexRunStatus.Running)).OrderBy(r => r.QueuedAt).ToList();
                if (finished.Count >= count)
                {
                    var run = finished[count - 1];
                    Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{run.Status}: {run.Error} {run.Summary}");
                    Assert.Equal(PersonalIndexing.RequestedBy, run.RequestedBy);
                    // The final status is saved before the end of the run is handled (pins released, counters): wait for that, not for a delay.
                    await host.RunEndHandledAsync(run.Id);
                    return run;
                }
            }
            Assert.True(DateTimeOffset.UtcNow < deadline, $"The client-sync run {count} of {projectId} did not finish in time.");
            await Task.Delay(200);
        }
    }

    private static async Task<string> SearchAsync(HttpClient client, string word = QueryWord)
    {
        var response = await client.GetAsync("/api/v1/search?mode=keyword&q=" + word);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return body;
    }

    private static async Task<string> McpSearchAsync(HttpClient client, string word = QueryWord) =>
        (await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = word, mode = "keyword" })).GetRawText();

    // ---- Tests ---------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_synced_folder_is_indexed_found_only_by_its_owner_and_changes_are_indexed_incrementally(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var adminId = await host.EnsureAdminAsync();
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var bob = await host.CreateUserAsync("bob", Roles.Reader);
            var starReader = await host.CreateUserAsync("star", Roles.Reader);
            await host.GrantAsync(ProjectPermission.AllProjects, PrincipalType.User, starReader, AccessLevel.Read);

            // Enroll (P1-04 endpoint) and add the folder (a new personal project with a random id and its own SQLite database).
            var device = await host.EnrollOverHttpAsync(alice);
            using var agent = host.Device(device);
            var created = await agent.PostAsync(Url(Routes.Sources), Json(new CreateClientSourceRequest(Guid.NewGuid(), "notes-app"), Types.CreateClientSourceRequest));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var source = await ReadAsync(created, Types.ClientSourceInfo);
            Assert.True(PersonalProjectIds.IsWellFormed(source.ProjectId), source.ProjectId);
            Assert.Null(source.Kind);
            using (var scope = host.Services.CreateScope())
            {
                var project = await scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AsNoTracking().Include(p => p.Folders)
                    .FirstAsync(p => p.Id == source.ProjectId);
                Assert.Equal(IndexingMode.Manual, project.IndexingMode);
                Assert.Equal(50, project.CpuLimitPercent);
                var folder = Assert.Single(project.Folders);
                Assert.Equal((GitMode.ClientSync, "", false, "notes-app"), (folder.GitMode, folder.Path, folder.RespectGitIgnore, folder.Name));
                // Its own SQLite knowledge database (also on PostgreSQL installations).
                var createdEntry = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                    .FirstAsync(a => a.Action == "project.created" && a.Target == source.ProjectId);
                Assert.Contains("knowledge database: sqlite", createdEntry.Details ?? "", StringComparison.OrdinalIgnoreCase);
            }
            // Adding the same local folder again returns the same synced folder.
            var again = await agent.PostAsync(Url(Routes.Sources), Json(new CreateClientSourceRequest(source.RootId, "notes-app"), Types.CreateClientSourceRequest));
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            Assert.Equal(source.SourceId, (await ReadAsync(again, Types.ClientSourceInfo)).SourceId);

            // First sync and commit: the commit queues the run, which reads the folder from the content store.
            await FullSyncAsync(agent, source.SourceId, 0, ("src/Alpha.cs", Alpha), ("src/Beta.cs", Beta), ("docs/readme.md", Readme));
            var first = await WaitForRunAsync(host, source.ProjectId, 1);
            Assert.Equal((3, 0, 0), (first.FilesAdded, first.FilesChanged, first.FilesUnchanged));
            var listed = await ReadAsync(await agent.GetAsync(Url(Routes.Sources)), Types.IReadOnlyListClientSourceInfo);
            Assert.Equal(SourceKind.Mixed, Assert.Single(listed).Kind);
            var status = await ReadAsync(await agent.GetAsync(Url(Routes.SourceStatus, ("sourceId", source.SourceId))), Types.ClientSourceStatus);
            Assert.Equal((1L, "succeeded", 3), (status.Generation, status.RunState, status.FilesIndexed));

            // The owner finds the snippet through the API and the MCP search tool.
            var owner = host.KeyClient(await host.CreateKeyAsync(alice));
            Assert.Contains(Marker, await SearchAsync(owner), StringComparison.Ordinal);
            Assert.Contains(Marker, await McpSearchAsync(owner), StringComparison.Ordinal);
            // Nobody else does: another user, an "all projects" reader, an administrator (read and admin keys).
            var others = new (string Who, HttpClient Client)[]
            {
                ("other user", host.KeyClient(await host.CreateKeyAsync(bob))),
                ("all-projects reader", host.KeyClient(await host.CreateKeyAsync(starReader))),
                ("administrator", host.KeyClient(await host.CreateKeyAsync(adminId))),
                ("administrator (admin key)", host.KeyClient(await host.CreateScopedKeyAsync(adminId, [ApiKeyScopes.Admin]))),
            };
            foreach (var (who, client) in others)
            {
                Assert.False((await SearchAsync(client)).Contains(Marker, StringComparison.Ordinal), who + " found the personal content through the API");
                Assert.False((await McpSearchAsync(client)).Contains(Marker, StringComparison.Ordinal), who + " found the personal content through MCP");
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/search?mode=keyword&q={QueryWord}&project={source.ProjectId}")).StatusCode);
            }

            // A changed file: only it is indexed again.
            var beta2 = Encoding.UTF8.GetBytes("namespace Notes;\n\npublic sealed class Beta\n{\n    public string Name { get; set; } = \"" + OtherMarker + "\";\n}\n");
            await DeltaSyncAsync(agent, source.SourceId, 1, [Upsert("src/Beta.cs", beta2)], beta2);
            var changed = await WaitForRunAsync(host, source.ProjectId, 2);
            Assert.Equal((0, 1, 2, 0, 0), (changed.FilesAdded, changed.FilesChanged, changed.FilesUnchanged, changed.FilesRenamed, changed.FilesDeleted));
            Assert.Contains(OtherMarker, await SearchAsync(owner, OtherMarker), StringComparison.Ordinal);

            // A renamed file moves without being parsed as new content.
            await DeltaSyncAsync(agent, source.SourceId, 2, [new ClientChangeEntry(ClientChangeOperation.Rename, "docs/guide.md") { From = "docs/readme.md" }]);
            var renamed = await WaitForRunAsync(host, source.ProjectId, 3);
            Assert.Equal((0, 0, 1, 0), (renamed.FilesAdded, renamed.FilesChanged, renamed.FilesRenamed, renamed.FilesDeleted));

            // A deleted file leaves the index.
            await DeltaSyncAsync(agent, source.SourceId, 3, [new ClientChangeEntry(ClientChangeOperation.Delete, "src/Alpha.cs")]);
            var deleted = await WaitForRunAsync(host, source.ProjectId, 4);
            Assert.Equal((0, 0, 1, 2), (deleted.FilesAdded, deleted.FilesChanged, deleted.FilesDeleted, deleted.FilesUnchanged));
            Assert.DoesNotContain(Marker, await SearchAsync(owner), StringComparison.Ordinal);
            Assert.DoesNotContain(Marker, await McpSearchAsync(owner), StringComparison.Ordinal);

            // The runs pinned their generations only while they ran.
            Assert.Empty(await host.Services.GetRequiredService<ClientSyncGenerationPins>().PinnedAsync(CancellationToken.None));
            var counters = host.Services.GetRequiredService<FeatureUsageCounters>().Snapshot();
            Assert.Equal(1, counters.GetValueOrDefault(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, ClientSourceUsage.Added)));
            using (var scope = host.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking();
                var added = await audit.Where(a => a.Action == ClientSourceAuditActions.SourceAdded).ToListAsync();
                // The service's entry of the new folder (the repeated request is recorded by the endpoint), never with the folder's name.
                var entry = Assert.Single(added, a => a.Details?.Contains("new personal project", StringComparison.Ordinal) == true);
                Assert.Equal("agent", entry.Channel);
                Assert.All(added, a => Assert.DoesNotContain("notes-app", a.Details ?? "", StringComparison.Ordinal));
            }
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_a_folder_keeps_its_server_copy_unless_the_agent_deletes_it_with_its_index_and_content(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.EnrollOverHttpAsync(alice);
            using var agent = host.Device(device);
            var rootA = Guid.NewGuid();
            var (projectId, sourceA) = await host.AddSourceAsync(alice, device, "app", rootId: rootA);
            await FullSyncAsync(agent, sourceA, 0, ("src/Alpha.cs", Alpha));
            await WaitForRunAsync(host, projectId, 1);
            // A second folder of the same personal project.
            var (sameProject, sourceB) = await host.AddSourceAsync(alice, device, "app", existingProjectId: projectId);
            Assert.Equal(projectId, sameProject);
            var other = Encoding.UTF8.GetBytes("# Other\n\nThe " + QueryWord + " also mentions the " + OtherMarker + ".\n");
            await FullSyncAsync(agent, sourceB, 0, ("notes.md", other));
            await WaitForRunAsync(host, projectId, 2);
            var owner = host.KeyClient(await host.CreateKeyAsync(alice));
            var found = await SearchAsync(owner);
            Assert.Contains(Marker, found, StringComparison.Ordinal);
            Assert.Contains(OtherMarker, found, StringComparison.Ordinal);
            using (var scope = host.Services.CreateScope())
                Assert.Equal(new[] { "app", "app-2" }, await scope.ServiceProvider.GetRequiredService<IProjectsDb>().SourceFolders.AsNoTracking()
                    .Where(f => f.ProjectId == projectId).OrderBy(f => f.Name).Select(f => f.Name).ToListAsync());

            // Another user's device cannot remove it (404, no existence oracle).
            var bob = await host.CreateUserAsync("bob", Roles.Reader);
            using (var stranger = host.Device(await host.AddDeviceAsync(bob)))
                Assert.Equal(404, (await ProblemAsync(await stranger.DeleteAsync(Url(Routes.Source, ("sourceId", sourceB)) + "?deleteProject=true"))).Status);

            // Removing folder B with its server copy: its index, manifests and content go; folder A stays.
            Assert.Equal(HttpStatusCode.NoContent, (await agent.DeleteAsync(Url(Routes.Source, ("sourceId", sourceB)) + "?deleteProject=true")).StatusCode);
            found = await SearchAsync(owner);
            Assert.Contains(Marker, found, StringComparison.Ordinal);
            Assert.DoesNotContain(OtherMarker, found, StringComparison.Ordinal);
            Assert.Empty(host.Store.ListManifests(alice, sourceB));
            Assert.False(host.Store.Exists(alice, HashOf(other)));
            Assert.True(host.Store.Exists(alice, HashOf(Alpha)));
            Assert.False(await host.WithDbAsync(db => db.ClientSources.AnyAsync(s => s.FolderId == sourceB)));

            // Removing folder A without the flag keeps the server copy (still searchable); adding it again syncs it again.
            Assert.Equal(HttpStatusCode.NoContent, (await agent.DeleteAsync(Url(Routes.Source, ("sourceId", sourceA)))).StatusCode);
            Assert.Equal(ClientSourceStates.Paused, await host.WithDbAsync(db => db.ClientSources.Where(s => s.FolderId == sourceA).Select(s => s.State).FirstAsync()));
            Assert.Contains(Marker, await SearchAsync(owner), StringComparison.Ordinal);
            Assert.Equal(409, (await ProblemAsync(await agent.PostAsync(Url(Routes.Sessions, ("sourceId", sourceA)),
                Json(new OpenClientSyncSessionRequest(1, ClientSyncMode.Delta), Types.OpenClientSyncSessionRequest)))).Status);
            var readded = await agent.PostAsync(Url(Routes.Sources), Json(new CreateClientSourceRequest(rootA, "app"), Types.CreateClientSourceRequest));
            Assert.Equal(HttpStatusCode.OK, readded.StatusCode);
            Assert.Equal((sourceA, ClientSourceStates.Active), ((await ReadAsync(readded, Types.ClientSourceInfo)).SourceId, (await ReadAsync(readded, Types.ClientSourceInfo)).State));

            // Removing the last folder with its server copy deletes the personal project: index, knowledge database and content.
            Assert.Equal(HttpStatusCode.NoContent, (await agent.DeleteAsync(Url(Routes.Source, ("sourceId", sourceA)) + "?deleteProject=true")).StatusCode);
            using (var scope = host.Services.CreateScope())
            {
                var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
                var deletion = await projects.WaitForDeletionAsync(projectId, TimeSpan.FromMinutes(2));
                Assert.Equal(ProjectDeletionStates.Completed, deletion.State);
                Assert.False(await scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AnyAsync(p => p.Id == projectId));
            }
            Assert.DoesNotContain(Marker, await SearchAsync(owner), StringComparison.Ordinal);
            Assert.False(await host.WithDbAsync(db => db.PersonalProjects.AnyAsync(p => p.ProjectId == projectId)));
            Assert.False(await host.WithDbAsync(db => db.ClientSources.AnyAsync(s => s.ProjectId == projectId)));
            Assert.Empty(host.Store.ListManifestSources(alice));
            Assert.Empty(host.Store.EnumerateBlobs(alice));
            using (var scope = host.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking();
                Assert.Equal(3, await audit.CountAsync(a => a.Action == ClientSourceAuditActions.SourceRemoved && a.Success));
                Assert.True(await audit.AnyAsync(a => a.Action == "project.deleted" && a.Target == projectId && a.Success));
            }
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    [Fact]
    public async Task Personal_projects_run_in_their_own_lane_and_the_folder_guards_hold()
    {
        var (host, database) = await CreateAsync(postgres: false);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.AddDeviceAsync(alice);
            var (projectId, sourceId) = await host.AddSourceAsync(alice, device);
            await host.CreateIndexedProjectAsync("company", new Dictionary<string, string> { ["guide.md"] = "# Guide\n" });

            // The lane: personal projects (the policy's limit), company projects none.
            var lanes = host.Services.GetServices<IIndexingLanes>().ToList();
            Assert.Equal(new IndexingLane(PersonalIndexing.LaneName, 1), await IndexingLaneSlots.LaneOfAsync(host.Services, projectId, CancellationToken.None));
            Assert.Null(await IndexingLaneSlots.LaneOfAsync(host.Services, "company", CancellationToken.None));
            Assert.Single(lanes);
            var slots = new IndexingLaneSlots();
            var lane = new IndexingLane(PersonalIndexing.LaneName, 1);
            Guid first = Guid.NewGuid(), second = Guid.NewGuid();
            Assert.True(slots.TryEnter(lane, first));
            Assert.False(slots.TryEnter(lane, second));
            Assert.True(slots.TryEnter(new IndexingLane("other", 1), second));
            slots.Exit(lane.Name, first);
            Assert.True(slots.TryEnter(lane, second));

            // A policy change brings the personal projects' CPU limit in line; company projects keep theirs.
            await host.SetPolicyAsync(new ClientAgentPolicy { Enabled = true, PersonalIndexing = new ClientAgentPersonalIndexing { CpuLimitPercent = 30, MaxConcurrentRuns = 2 } });
            using (var scope = host.Services.CreateScope())
            {
                var projects = scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.AsNoTracking();
                Assert.Equal(30, await projects.Where(p => p.Id == projectId).Select(p => p.CpuLimitPercent).FirstAsync());
                Assert.Null(await projects.Where(p => p.Id == "company").Select(p => p.CpuLimitPercent).FirstAsync());
            }
            Assert.Equal(2, (await IndexingLaneSlots.LaneOfAsync(host.Services, projectId, CancellationToken.None))!.MaxConcurrentRuns);

            // Synced folders have no server path, are added by the client agent only, and never read a server path.
            var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = Core.Settings.DeploymentMode.Central });
            Assert.Null(policy.CheckFolder(new SourceFolder { Name = "app", GitMode = GitMode.ClientSync }));
            Assert.NotNull(policy.CheckFolder(new SourceFolder { Name = "app", GitMode = GitMode.ClientSync, Path = host.Root }));
            var withPath = Assert.Throws<ValidationException>(() => ProjectValidation.ValidateFolder(new SourceFolder { Name = "app", GitMode = GitMode.ClientSync, Path = host.Root }));
            Assert.Contains("Path", withPath.Errors.Keys.Single(), StringComparison.Ordinal);
            ProjectValidation.ValidateProject(new Project
            {
                Id = "u-abcdefghjk", Name = "two",
                Folders = [new SourceFolder { Name = "a", GitMode = GitMode.ClientSync }, new SourceFolder { Name = "b", GitMode = GitMode.ClientSync }],
            });
            using (var scope = host.Services.CreateScope())
            {
                var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
                var company = await projects.GetAsync(WebTestFactory.Admin, "company");
                company!.Folders.Add(new SourceFolder { Name = "synced", GitMode = GitMode.ClientSync, Kind = SourceKind.Code });
                await Assert.ThrowsAsync<ValidationException>(() => projects.UpdateAsync(WebTestFactory.Admin, company));
            }
            // The connector reads a synced folder only inside its own personal project.
            var connector = host.Services.GetServices<Core.Plugins.ISourceConnector>().OfType<ClientSyncConnector>().Single();
            await Assert.ThrowsAsync<InvalidOperationException>(() => connector.ScanAsync(
                new SourceFolder { Id = sourceId, ProjectId = "company", Name = "app", GitMode = GitMode.ClientSync },
                new Core.Plugins.SourceScanOptions { IsIncluded = _ => true, WorkDirectory = host.Root }, CancellationToken.None));
            var empty = await connector.ScanAsync(new SourceFolder { Id = sourceId, ProjectId = projectId, Name = "app", GitMode = GitMode.ClientSync },
                new Core.Plugins.SourceScanOptions { IsIncluded = _ => true, WorkDirectory = host.Root }, CancellationToken.None);
            Assert.Empty(empty.Entries);

            // Pins live while a run reads a generation and end with it.
            var pins = host.Services.GetRequiredService<ClientSyncGenerationPins>();
            pins.Pin(projectId, sourceId, 3);
            Assert.Contains((sourceId, 3L), await pins.PinnedAsync(CancellationToken.None));
            await pins.HandleAsync(new IndexRunCompleted(new IndexRun { ProjectId = projectId }), CancellationToken.None);
            Assert.Empty(await pins.PinnedAsync(CancellationToken.None));
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }
}
