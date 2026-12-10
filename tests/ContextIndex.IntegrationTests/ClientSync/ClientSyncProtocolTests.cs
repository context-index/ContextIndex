// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.ClientSync.ClientSyncTestHost;
using Routes = ContextIndex.Core.ClientAgents.ClientAgentProtocol.Routes;
using SourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The sync protocol of the client agent end to end against the real endpoints (<c>/api/agent/v1</c>), on SQLite and PostgreSQL: first and
/// change syncs, resume after an interruption, duplicate packs, forged hashes and decompression bombs, quotas, the isolation of users (no
/// access to another user's sessions, uploads or folders, no cross-user hash lookup), concurrent sessions, generation conflicts, the takeover
/// by a second device, the cleanup with generation pinning and self-healing, and the deletion of a personal project.
/// </summary>
public sealed class ClientSyncProtocolTests
{
    private static readonly byte[] FileA = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("public sealed class Alpha { public int Value { get; set; } }\n", 200)));
    private static readonly byte[] FileB = "public sealed class Beta { }\n"u8.ToArray();
    private static readonly byte[] Readme = "# Readme\n\nThe app.\n"u8.ToArray();

    /// <summary>A host on the database of the test (a fresh PostgreSQL database when <paramref name="postgres"/>).</summary>
    private static async Task<(ClientSyncTestHost Host, PostgresTestDatabase? Database)> CreateAsync(bool postgres, ClientAgentPolicy? policy = null)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
            database = new PostgresTestDatabase();
            await database.InitializeAsync();
        }
        var host = new ClientSyncTestHost(database?.ConnectionString);
        await host.StartAsync(policy);
        host.Services.GetRequiredService<FeatureUsageCounters>().Enabled = true;
        return (host, database);
    }

    private static async Task DisposeAsync(ClientSyncTestHost host, PostgresTestDatabase? database)
    {
        await host.DisposeAsync();
        if (database is not null) await database.DisposeAsync();
    }

    private static async Task<ClientSyncSessionInfo> OpenAsync(HttpClient client, Guid sourceId, long generation, ClientSyncMode mode) =>
        await ReadAsync(await OpenRawAsync(client, sourceId, generation, mode), Types.ClientSyncSessionInfo);

    private static Task<HttpResponseMessage> OpenRawAsync(HttpClient client, Guid sourceId, long generation, ClientSyncMode mode) =>
        client.PostAsync(Url(Routes.Sessions, ("sourceId", sourceId)), Json(new OpenClientSyncSessionRequest(generation, mode), Types.OpenClientSyncSessionRequest));

    private static Task<HttpResponseMessage> ManifestRawAsync(HttpClient client, Guid sessionId, IEnumerable<ClientManifestEntry> entries) =>
        client.PutAsync(Url(Routes.SessionManifest, ("sessionId", sessionId)), Ndjson(entries, Types.ClientManifestEntry));

    private static async Task<ClientManifestResult> ManifestAsync(HttpClient client, Guid sessionId, IEnumerable<ClientManifestEntry> entries) =>
        await ReadAsync(await ManifestRawAsync(client, sessionId, entries), Types.ClientManifestResult);

    private static async Task<ClientManifestResult> ChangesAsync(HttpClient client, Guid sessionId, IEnumerable<ClientChangeEntry> changes) =>
        await ReadAsync(await client.PutAsync(Url(Routes.SessionChanges, ("sessionId", sessionId)), Ndjson(changes, Types.ClientChangeEntry)), Types.ClientManifestResult);

    private static async Task<ClientPackResult> PackAsync(HttpClient client, params byte[][] contents) =>
        await ReadAsync(await client.PostAsync(Url(Routes.Packs), Pack(contents)), Types.ClientPackResult);

    private static Task<HttpResponseMessage> CommitRawAsync(HttpClient client, Guid sessionId) =>
        client.PostAsync(Url(Routes.SessionCommit, ("sessionId", sessionId)), new StringContent("{}", Encoding.UTF8, "application/json"));

    private static async Task<ClientCommitResult> CommitAsync(HttpClient client, Guid sessionId) =>
        await ReadAsync(await CommitRawAsync(client, sessionId), Types.ClientCommitResult);

    /// <summary>A full sync of <paramref name="files"/> (path → content) at <paramref name="generation"/>.</summary>
    private static async Task<ClientCommitResult> FullSyncAsync(HttpClient client, Guid sourceId, long generation, params (string Path, byte[] Content)[] files)
    {
        var session = await OpenAsync(client, sourceId, generation, ClientSyncMode.Full);
        var result = await ManifestAsync(client, session.SessionId, files.Select(f => EntryOf(f.Path, f.Content)).OrderBy(e => e.Path, StringComparer.Ordinal));
        var wanted = result.Missing.ToHashSet(StringComparer.Ordinal);
        var upload = files.Select(f => f.Content).Where(c => wanted.Remove(HashOf(c))).ToArray();
        if (upload.Length > 0) Assert.Empty((await PackAsync(client, upload)).Invalid);
        return await CommitAsync(client, session.SessionId);
    }

    private static async Task<(int Status, string? Code)> CodeAsync(HttpResponseMessage response)
    {
        var (status, code, _) = await ProblemAsync(response);
        return (status, code);
    }

    private static async Task<List<AuditEvent>> AuditAsync(ClientSyncTestHost host, string action)
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync();
    }

    private static long Meter(ClientSyncTestHost host, string name) =>
        host.Services.GetRequiredService<FeatureUsageCounters>().Snapshot().GetValueOrDefault(FeatureUsageKeys.Key(FeatureUsageKeys.Feature, name));

    private static Task<ClientSource> SourceAsync(ClientSyncTestHost host, Guid sourceId) =>
        host.WithDbAsync(db => db.ClientSources.AsNoTracking().FirstAsync(s => s.FolderId == sourceId));

    private static Task<ClientStorageUsage> StorageAsync(ClientSyncTestHost host, string owner) =>
        host.WithDbAsync(db => db.ClientStorage.AsNoTracking().FirstAsync(s => s.OwnerUserId == owner));

    // ---- First sync and change sync -------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_first_sync_uploads_only_missing_content_and_a_change_sync_only_the_changes(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.AddDeviceAsync(alice);
            var (_, source) = await host.AddSourceAsync(alice, device);
            var client = host.Device(device);

            var session = await OpenAsync(client, source, 0, ClientSyncMode.Full);
            Assert.Equal((source, 0L, ClientSyncMode.Full), (session.SourceId, session.BaseGeneration, session.Mode));
            var manifest = await ManifestAsync(client, session.SessionId,
            [
                EntryOf("docs/readme.md", Readme), EntryOf("src/a.cs", FileA), EntryOf("src/b.cs", FileB), EntryOf("src/copy-of-a.cs", FileA),
                EntryOf("config/.env", "SECRET=1"u8.ToArray()), EntryOf("bad/../escape.cs", FileB),
            ]);
            Assert.Equal([HashOf(Readme), HashOf(FileA), HashOf(FileB)], manifest.Missing);
            Assert.Equal((3, (long)(Readme.Length + FileA.Length + FileB.Length)), (manifest.MissingCount, manifest.MissingBytes));
            Assert.Null(manifest.NextPage);
            Assert.Equal([("config/.env", ClientRejectionReasons.Excluded), ("bad/../escape.cs", ClientRejectionReasons.InvalidPath)],
                manifest.Rejected.Select(r => (r.Path, r.Reason)));

            // A commit before the upload names what is still missing.
            var early = await ProblemAsync(await CommitRawAsync(client, session.SessionId));
            Assert.Equal((409, ClientAgentErrorCodes.MissingBlobs), (early.Status, early.Code));
            Assert.Equal(3, early.Problem!["missing"]!.AsArray().Count);

            var pack = await PackAsync(client, Readme, FileA, FileB);
            Assert.Equal(3, pack.Stored.Count);
            Assert.Empty(pack.Invalid);
            var first = await CommitAsync(client, session.SessionId);
            Assert.Equal((1L, 4, 0, 0, 0), (first.Generation, first.Added, first.Changed, first.Deleted, first.Renamed));
            Assert.Equal(Readme.Length + FileA.Length + FileB.Length, first.UploadedBytes);

            var row = await SourceAsync(host, source);
            Assert.Equal((1L, 4L, SourceStates.Active), (row.Generation, row.FileCount, row.State));
            Assert.Equal(64, row.ManifestHash!.Length);
            Assert.Equal(["docs/readme.md", "src/a.cs", "src/b.cs", "src/copy-of-a.cs"], host.Store.ReadManifest(alice, source, 1)!.Select(e => e.Path));
            var storage = await StorageAsync(host, alice);
            Assert.Equal((3L, (long)(Readme.Length + FileA.Length + FileB.Length), 0L), (storage.BlobCount, storage.RawBytes, storage.ReservedBytes));
            Assert.True(storage.StoredBytes < storage.RawBytes, "Compressible content is stored compressed.");
            var status = await ReadAsync(await client.GetAsync(Url(Routes.SourceStatus, ("sourceId", source))), Types.ClientSourceStatus);
            Assert.Equal((1L, SourceStates.Active), (status.Generation, status.State));

            // The change sync: b changed, a renamed, the readme deleted, a new file; only the new content is missing.
            var changedB = "public sealed class Beta { public string Name { get; set; } = \"\"; }\n"u8.ToArray();
            var newFile = "public static class Gamma { }\n"u8.ToArray();
            var delta = await OpenAsync(client, source, 1, ClientSyncMode.Delta);
            var changes = await ChangesAsync(client, delta.SessionId,
            [
                new ClientChangeEntry(ClientChangeOperation.Upsert, "src/b.cs") { Hash = HashOf(changedB), Size = changedB.Length, Modified = 1 },
                new ClientChangeEntry(ClientChangeOperation.Rename, "src/renamed.cs") { From = "src/a.cs" },
                new ClientChangeEntry(ClientChangeOperation.Delete, "docs/readme.md"),
                new ClientChangeEntry(ClientChangeOperation.Upsert, "src/gamma.cs") { Hash = HashOf(newFile), Size = newFile.Length },
            ]);
            Assert.Equal(new[] { HashOf(changedB), HashOf(newFile) }.Order(StringComparer.Ordinal), changes.Missing.Order(StringComparer.Ordinal));
            Assert.Empty(changes.Rejected);
            await PackAsync(client, changedB, newFile);
            var second = await CommitAsync(client, delta.SessionId);
            Assert.Equal((2L, 1, 1, 1, 1), (second.Generation, second.Added, second.Changed, second.Deleted, second.Renamed));
            Assert.Equal(changedB.Length + newFile.Length, second.UploadedBytes);
            Assert.Equal(["src/b.cs", "src/copy-of-a.cs", "src/gamma.cs", "src/renamed.cs"], host.Store.ReadManifest(alice, source, 2)!.Select(e => e.Path));

            // Audited per session with totals, never paths; counted.
            var committed = await AuditAsync(host, "agent.sync-committed");
            Assert.Equal(2, committed.Count(a => a.Success && a.Target == source.ToString("D")));
            Assert.All(committed, a => Assert.DoesNotContain("src/", a.Details ?? "", StringComparison.Ordinal));
            Assert.Contains("generation: 2", committed.Last().Details, StringComparison.Ordinal);
            Assert.Equal(2, (await AuditAsync(host, "agent.sync-started")).Count);
            Assert.Equal((1L, 1L), (Meter(host, ClientSyncUsage.SyncFull), Meter(host, ClientSyncUsage.SyncDelta)));
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    // ---- Interruptions and hostile bodies ---------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_large_upload_resumes_after_an_interruption_and_duplicate_forged_and_bomb_packs_are_handled(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.AddDeviceAsync(alice);
            var (_, source) = await host.AddSourceAsync(alice, device);
            var client = host.Device(device);
            var big = RandomNumberGenerator.GetBytes((int)ClientAgentProtocol.Defaults.PartBytes + 1000);
            var session = await OpenAsync(client, source, 0, ClientSyncMode.Full);
            var manifest = await ManifestAsync(client, session.SessionId, [EntryOf("data/big.bin", big), EntryOf("src/b.cs", FileB)]);
            Assert.Equal(2, manifest.MissingCount);

            var upload = await ReadAsync(await client.PostAsync(Url(Routes.Uploads), Json(new StartClientUploadRequest(HashOf(big), big.Length), Types.StartClientUploadRequest)),
                Types.ClientUploadInfo);
            Assert.Equal(ClientAgentProtocol.Defaults.PartBytes, upload.PartBytes);
            Assert.Empty(upload.ReceivedParts);
            var part0 = new ByteArrayContent(big[..(int)upload.PartBytes]);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(Url(Routes.UploadPart, ("uploadId", upload.UploadId), ("partNumber", 0)), part0)).StatusCode);

            // The connection drops; a new client resumes: the server knows part 0, and starting again finds the same upload.
            client.Dispose();
            client = host.Device(device);
            var resumed = await ReadAsync(await client.GetAsync(Url(Routes.Upload, ("uploadId", upload.UploadId))), Types.ClientUploadInfo);
            Assert.Equal([0], resumed.ReceivedParts);
            var again = await ReadAsync(await client.PostAsync(Url(Routes.Uploads), Json(new StartClientUploadRequest(HashOf(big), big.Length), Types.StartClientUploadRequest)),
                Types.ClientUploadInfo);
            Assert.Equal(upload.UploadId, again.UploadId);
            var incomplete = await ProblemAsync(await client.PostAsync(Url(Routes.UploadComplete, ("uploadId", upload.UploadId)), new StringContent("{}")));
            Assert.Equal(409, incomplete.Status);
            var wrongLength = await client.PutAsync(Url(Routes.UploadPart, ("uploadId", upload.UploadId), ("partNumber", 1)), new ByteArrayContent(new byte[10]));
            Assert.Equal(HttpStatusCode.BadRequest, wrongLength.StatusCode);
            var outOfRange = await client.PutAsync(Url(Routes.UploadPart, ("uploadId", upload.UploadId), ("partNumber", 2)), new ByteArrayContent(new byte[10]));
            Assert.Equal(HttpStatusCode.BadRequest, outOfRange.StatusCode);
            var part1 = new ByteArrayContent(big[(int)upload.PartBytes..]);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(Url(Routes.UploadPart, ("uploadId", upload.UploadId), ("partNumber", 1)), part1)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(Url(Routes.UploadComplete, ("uploadId", upload.UploadId)), new StringContent("{}"))).StatusCode);
            Assert.True(host.Store.Exists(alice, HashOf(big)));
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url(Routes.Upload, ("uploadId", upload.UploadId)))).StatusCode);

            // The same pack twice stores once; a frame whose content does not match its hash is refused; a bomb is stopped at the cap.
            Assert.Equal([HashOf(FileB)], (await PackAsync(client, FileB)).Stored);
            Assert.Equal([HashOf(FileB)], (await PackAsync(client, FileB)).Stored);
            var forged = await ReadAsync(await client.PostAsync(Url(Routes.Packs), Pack([Readme], new Dictionary<int, string> { [0] = HashOf(FileA) })), Types.ClientPackResult);
            Assert.Equal([HashOf(FileA)], forged.Invalid);
            Assert.False(host.Store.Exists(alice, HashOf(FileA)));
            var bomb = new byte[ClientAgentProtocol.Defaults.MaxPackBytes + 4 * 1024 * 1024];
            var bombed = await ProblemAsync(await client.PostAsync(Url(Routes.Packs), CompressedPack(bomb)));
            Assert.Equal((413, ClientAgentErrorCodes.TooLarge), (bombed.Status, bombed.Code));
            var oversized = new ByteArrayContent(new byte[ClientAgentProtocol.Defaults.MaxPackBytes + 2 * 1024 * 1024]);
            oversized.Headers.ContentType = new MediaTypeHeaderValue(ClientAgentProtocol.PackContentType);
            Assert.Equal(413, (await ProblemAsync(await client.PostAsync(Url(Routes.Packs), oversized))).Status);

            var commit = await CommitAsync(client, session.SessionId);
            Assert.Equal(1, commit.Generation);
            Assert.Equal(big.Length + FileB.Length, commit.UploadedBytes);
            Assert.Equal(2, (await StorageAsync(host, alice)).BlobCount);
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    // ---- Quotas ---------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sync_beyond_the_quota_is_refused_audited_and_counted(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres, new ClientAgentPolicy { Enabled = true, QuotaBytesPerUser = 2 * ClientAgentPolicy.MiB, MaxFileBytes = ClientAgentPolicy.MiB });
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.AddDeviceAsync(alice);
            var (_, source) = await host.AddSourceAsync(alice, device);
            var client = host.Device(device);
            byte[][] tooMuch = [.. Enumerable.Range(0, 3).Select(_ => RandomNumberGenerator.GetBytes(900 * 1024))];

            var session = await OpenAsync(client, source, 0, ClientSyncMode.Full);
            var refused = await ProblemAsync(await ManifestRawAsync(client, session.SessionId, tooMuch.Select((c, i) => EntryOf($"data/part{i}.bin", c))));
            Assert.Equal((507, ClientAgentErrorCodes.QuotaExceeded), (refused.Status, refused.Code));
            Assert.Equal(SourceStates.QuotaExceeded, (await SourceAsync(host, source)).State);
            Assert.Equal(ClientSyncSessionStates.Aborted, (await host.WithDbAsync(db => db.ClientSyncSessions.AsNoTracking().FirstAsync(s => s.Id == session.SessionId))).State);
            Assert.Contains(await AuditAsync(host, "agent.sync-rejected"), a => !a.Success && a.Details!.Contains(ClientAgentErrorCodes.QuotaExceeded, StringComparison.Ordinal));
            Assert.Equal(1, Meter(host, ClientSyncUsage.SyncRejectedQuota));

            // Within the quota the folder syncs again (and becomes active); a pack beyond the quota is refused.
            Assert.Equal(1, (await FullSyncAsync(client, source, 0, ("src/b.cs", FileB))).Generation);
            Assert.Equal(SourceStates.Active, (await SourceAsync(host, source)).State);
            var next = await OpenAsync(client, source, 1, ClientSyncMode.Full);
            var packRefused = await ProblemAsync(await client.PostAsync(Url(Routes.Packs), Pack(tooMuch)));
            Assert.Equal((507, ClientAgentErrorCodes.QuotaExceeded), (packRefused.Status, packRefused.Code));
            Assert.Equal(0, (await StorageAsync(host, alice)).ReservedBytes);
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(Url(Routes.Session, ("sessionId", next.SessionId)))).StatusCode);
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    // ---- Isolation ------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_folder_of_an_existing_personal_project_names_it_by_its_stored_id_and_only_for_its_owner(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var bob = await host.CreateUserAsync("bob", Roles.Reader);
            var aliceDevice = await host.AddDeviceAsync(alice);
            var bobDevice = await host.AddDeviceAsync(bob);
            var (projectId, _) = await host.AddSourceAsync(alice, aliceDevice, "app");

            // Another spelling of the id (case, surrounding blanks) reaches the stored project; the folder, its audit entry and the answer carry
            // the stored id.
            var (sameProject, second) = await host.AddSourceAsync(alice, aliceDevice, "docs", existingProjectId: "  " + projectId.ToUpperInvariant() + " ");
            Assert.Equal(projectId, sameProject);
            Assert.Equal(projectId, (await SourceAsync(host, second)).ProjectId);
            Assert.Contains(await AuditAsync(host, ClientSourceAuditActions.SourceAdded),
                a => a.Details is { } details && details.StartsWith("project: " + projectId + ";", StringComparison.Ordinal) && details.Contains("existing", StringComparison.Ordinal));

            // Another user's project and an id with a line break do not exist for the caller (404, no existence oracle, nothing stored).
            using var bobClient = host.Device(bobDevice);
            foreach (var existing in new[] { projectId, projectId + "\r\nforged log line" })
            {
                var response = await bobClient.PostAsync(Url(Routes.Sources),
                    Json(new CreateClientSourceRequest(Guid.NewGuid(), "app") { ExistingProjectId = existing }, Types.CreateClientSourceRequest));
                Assert.Equal(404, (await ProblemAsync(response)).Status);
            }
            Assert.Equal(2, await host.WithDbAsync(db => db.ClientSources.AsNoTracking().CountAsync(s => s.ProjectId == projectId)));
            Assert.Equal(0, await host.WithDbAsync(db => db.ClientSources.AsNoTracking().CountAsync(s => s.OwnerUserId == bob)));
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_user_can_neither_read_nor_write_someone_elses_area_nor_learn_which_content_it_holds(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var bob = await host.CreateUserAsync("bob", Roles.Reader);
            var aliceDevice = await host.AddDeviceAsync(alice);
            var bobDevice = await host.AddDeviceAsync(bob);
            var (_, aliceSource) = await host.AddSourceAsync(alice, aliceDevice);
            var (_, bobSource) = await host.AddSourceAsync(bob, bobDevice);
            var aliceClient = host.Device(aliceDevice);
            var bobClient = host.Device(bobDevice);
            await FullSyncAsync(aliceClient, aliceSource, 0, ("src/a.cs", FileA));
            var aliceSession = await OpenAsync(aliceClient, aliceSource, 1, ClientSyncMode.Full);
            var aliceUpload = await ReadAsync(await aliceClient.PostAsync(Url(Routes.Uploads), Json(new StartClientUploadRequest(HashOf(Readme), Readme.Length),
                Types.StartClientUploadRequest)), Types.ClientUploadInfo);

            // Alice's folder, session and upload do not exist for Bob's device.
            Assert.Equal(404, (await ProblemAsync(await OpenRawAsync(bobClient, aliceSource, 1, ClientSyncMode.Full))).Status);
            Assert.Equal(404, (await ProblemAsync(await ManifestRawAsync(bobClient, aliceSession.SessionId, [EntryOf("x.cs", FileB)]))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.GetAsync(Url(Routes.SessionMissing, ("sessionId", aliceSession.SessionId)) + "?page=0"))).Status);
            Assert.Equal(404, (await ProblemAsync(await CommitRawAsync(bobClient, aliceSession.SessionId))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.DeleteAsync(Url(Routes.Session, ("sessionId", aliceSession.SessionId))))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.GetAsync(Url(Routes.Upload, ("uploadId", aliceUpload.UploadId))))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.PutAsync(Url(Routes.UploadPart, ("uploadId", aliceUpload.UploadId), ("partNumber", 0)),
                new ByteArrayContent(Readme)))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.PostAsync(Url(Routes.SourceTakeover, ("sourceId", aliceSource)), new StringContent("{}")))).Status);
            Assert.Equal(404, (await ProblemAsync(await bobClient.GetAsync(Url(Routes.SourceStatus, ("sourceId", aliceSource))))).Status);

            // No cross-user hash lookup: Alice's content is "missing" for Bob, and Bob's commit needs Bob's own upload.
            var bobSession = await OpenAsync(bobClient, bobSource, 0, ClientSyncMode.Full);
            var bobManifest = await ManifestAsync(bobClient, bobSession.SessionId, [EntryOf("src/a.cs", FileA)]);
            Assert.Equal([HashOf(FileA)], bobManifest.Missing);
            Assert.Equal(409, (await ProblemAsync(await CommitRawAsync(bobClient, bobSession.SessionId))).Status);
            await PackAsync(bobClient, FileA);
            Assert.Equal(1, (await CommitAsync(bobClient, bobSession.SessionId)).Generation);
            Assert.NotEqual(host.Store.UserDirectory(alice), host.Store.UserDirectory(bob));
            Assert.Equal((1L, 1L), ((await StorageAsync(host, alice)).BlobCount, (await StorageAsync(host, bob)).BlobCount));
            // Alice's session is untouched by all of it.
            Assert.Equal(ClientSyncSessionStates.Open, (await host.WithDbAsync(db => db.ClientSyncSessions.AsNoTracking().FirstAsync(s => s.Id == aliceSession.SessionId))).State);

            // Other credentials never reach the protocol; a revoked device and a switched-off policy are refused with their codes.
            var key = await host.CreateScopedKeyAsync(await host.EnsureAdminAsync(), [ApiKeyScopes.Admin, ApiKeyScopes.Write]);
            var keyClient = host.CreateKeyClient(key);
            Assert.False((await keyClient.GetAsync(Url(Routes.SourceStatus, ("sourceId", aliceSource)))).IsSuccessStatusCode);
            Assert.False((await OpenRawAsync(keyClient, aliceSource, 1, ClientSyncMode.Full)).IsSuccessStatusCode);
            await host.WithDbAsync(db => db.AgentDevices.Where(d => d.Id == bobDevice).ExecuteUpdateAsync(u => u.SetProperty(d => d.RevokedAt, DateTimeOffset.UtcNow)));
            var revoked = await ProblemAsync(await bobClient.GetAsync(Url(Routes.SourceStatus, ("sourceId", bobSource))));
            Assert.Equal((401, ClientAgentErrorCodes.DeviceRevoked), (revoked.Status, revoked.Code));
            await host.SetPolicyAsync(new ClientAgentPolicy { Enabled = false });
            var off = await ProblemAsync(await OpenRawAsync(aliceClient, aliceSource, 1, ClientSyncMode.Full));
            Assert.Equal((403, ClientAgentErrorCodes.PolicyDisabled), (off.Status, off.Code));
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    // ---- Concurrency and takeover ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_session_per_folder_generation_conflicts_and_the_takeover_by_a_second_device(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var laptop = await host.AddDeviceAsync(alice, "Laptop");
            var desktop = await host.AddDeviceAsync(alice, "Desktop");
            var (_, source) = await host.AddSourceAsync(alice, laptop);
            var laptopClient = host.Device(laptop);
            var desktopClient = host.Device(desktop);

            var first = await OpenAsync(laptopClient, source, 0, ClientSyncMode.Full);
            Assert.Equal((409, ClientAgentErrorCodes.SessionOpen), (await CodeAsync(await OpenRawAsync(laptopClient, source, 0, ClientSyncMode.Full))));
            Assert.Equal((409, ClientAgentErrorCodes.SourceTakenOver), (await CodeAsync(await OpenRawAsync(desktopClient, source, 0, ClientSyncMode.Full))));

            // The desktop takes the folder over: the laptop's session ends and the laptop is told so.
            var takenOver = await ReadAsync(await desktopClient.PostAsync(Url(Routes.SourceTakeover, ("sourceId", source)), new StringContent("{}")), Types.ClientSourceInfo);
            Assert.Equal(desktop, takenOver.ActiveDeviceId);
            Assert.Equal((409, ClientAgentErrorCodes.SourceTakenOver), (await CodeAsync(await ManifestRawAsync(laptopClient, first.SessionId, [EntryOf("a.cs", FileA)]))));
            Assert.Equal((409, ClientAgentErrorCodes.SourceTakenOver), (await CodeAsync(await OpenRawAsync(laptopClient, source, 0, ClientSyncMode.Full))));
            Assert.Equal(ClientSyncSessionStates.Aborted, (await host.WithDbAsync(db => db.ClientSyncSessions.AsNoTracking().FirstAsync(s => s.Id == first.SessionId))).State);
            var audit = Assert.Single(await AuditAsync(host, "agent.source-taken-over"));
            Assert.Contains(desktop.ToString(), audit.Details, StringComparison.Ordinal);
            Assert.Equal(1, Meter(host, ClientSyncUsage.SourceTakenOver));

            // An old base generation is a conflict; the right one syncs.
            Assert.Equal((409, ClientAgentErrorCodes.GenerationConflict), (await CodeAsync(await OpenRawAsync(desktopClient, source, 5, ClientSyncMode.Delta))));
            Assert.Equal(1, (await FullSyncAsync(desktopClient, source, 0, ("src/a.cs", FileA))).Generation);

            // Another commit comes first (simulated): the session's commit is a conflict and the session ends.
            var delta = await OpenAsync(desktopClient, source, 1, ClientSyncMode.Delta);
            await ChangesAsync(desktopClient, delta.SessionId, [new ClientChangeEntry(ClientChangeOperation.Delete, "src/a.cs")]);
            await host.WithDbAsync(db => db.ClientSources.Where(s => s.FolderId == source).ExecuteUpdateAsync(u => u.SetProperty(s => s.Generation, 2L)));
            Assert.Equal((409, ClientAgentErrorCodes.GenerationConflict), (await CodeAsync(await CommitRawAsync(desktopClient, delta.SessionId))));
            Assert.Equal(ClientSyncSessionStates.Aborted, (await host.WithDbAsync(db => db.ClientSyncSessions.AsNoTracking().FirstAsync(s => s.Id == delta.SessionId))).State);
            Assert.Equal(2, Meter(host, ClientSyncUsage.SyncConflict));

            // An abort is audited and frees the folder for the next session.
            var aborted = await OpenAsync(desktopClient, source, 2, ClientSyncMode.Full);
            Assert.Equal(HttpStatusCode.NoContent, (await desktopClient.DeleteAsync(Url(Routes.Session, ("sessionId", aborted.SessionId)))).StatusCode);
            Assert.Contains(await AuditAsync(host, "agent.sync-aborted"), a => a.Details!.Contains(aborted.SessionId.ToString(), StringComparison.Ordinal));
            await OpenAsync(desktopClient, source, 2, ClientSyncMode.Full);
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    // ---- Cleanup, self-healing and deletion -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_cleanup_keeps_referenced_and_pinned_content_heals_a_lost_store_and_project_deletion_removes_everything(bool postgres)
    {
        var (host, database) = await CreateAsync(postgres);
        try
        {
            var alice = await host.CreateUserAsync("alice", Roles.Reader);
            var device = await host.AddDeviceAsync(alice);
            var (projectId, source) = await host.AddSourceAsync(alice, device);
            var client = host.Device(device);
            await FullSyncAsync(client, source, 0, ("src/a.cs", FileA), ("src/b.cs", FileB));
            await FullSyncAsync(client, source, 1, ("src/a.cs", FileA));
            // Content uploaded in a session that was aborted, and an expired session with a reservation.
            var orphan = await OpenAsync(client, source, 2, ClientSyncMode.Full);
            await ManifestAsync(client, orphan.SessionId, [EntryOf("docs/readme.md", Readme)]);
            await PackAsync(client, Readme);
            await host.WithDbAsync(db => db.ClientSyncSessions.Where(s => s.Id == orphan.SessionId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1))));
            Assert.True((await StorageAsync(host, alice)).ReservedBytes > 0);
            Age(host.Store.UserDirectory(alice));

            // Generation 1 is pinned (an index run reads it): b survives.
            host.Pins.Pinned.Add((source, 1));
            var pinned = await RunCleanupAsync(host);
            Assert.Equal(1, pinned.SessionsExpired);
            Assert.True(host.Store.Exists(alice, HashOf(FileB)));
            Assert.False(host.Store.Exists(alice, HashOf(Readme)));
            Assert.NotNull(host.Store.ReadManifest(alice, source, 1));
            Assert.Equal(0, (await StorageAsync(host, alice)).ReservedBytes);

            host.Pins.Pinned.Clear();
            var collected = await RunCleanupAsync(host);
            Assert.Equal((1, 1), (collected.BlobsRemoved, collected.ManifestsRemoved));
            Assert.False(host.Store.Exists(alice, HashOf(FileB)));
            Assert.True(host.Store.Exists(alice, HashOf(FileA)));
            Assert.Null(host.Store.ReadManifest(alice, source, 1));
            var storage = await StorageAsync(host, alice);
            Assert.Equal((1L, (long)FileA.Length), (storage.BlobCount, storage.RawBytes));
            Assert.Contains(await AuditAsync(host, "agent.blobs-collected"), a => a.Actor == AuditActor.System.Actor);

            // The store loses content (a restore without it): the folder needs a full sync, which uploads it again.
            foreach (var file in Directory.EnumerateFiles(Path.Combine(host.Store.UserDirectory(alice), "blobs"), "*", SearchOption.AllDirectories)) File.Delete(file);
            Assert.Equal(1, (await RunCleanupAsync(host)).FoldersNeedingResync);
            Assert.Equal(SourceStates.ResyncRequired, (await SourceAsync(host, source)).State);
            Assert.Equal((409, ClientAgentErrorCodes.GenerationConflict), (await CodeAsync(await OpenRawAsync(client, source, 2, ClientSyncMode.Delta))));
            var heal = await OpenAsync(client, source, 2, ClientSyncMode.Full);
            Assert.Equal([HashOf(FileA)], (await ManifestAsync(client, heal.SessionId, [EntryOf("src/a.cs", FileA)])).Missing);
            await PackAsync(client, FileA);
            await CommitAsync(client, heal.SessionId);
            Assert.Equal(SourceStates.Active, (await SourceAsync(host, source)).State);

            // Deleting the personal project removes its folders' manifests and content.
            using (var scope = host.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<ProjectService>().DeleteAsync(WebTestFactory.Admin, projectId);
            Assert.Empty(host.Store.ListManifestSources(alice));
            Assert.Empty(host.Store.EnumerateBlobs(alice));
            Assert.False(await host.WithDbAsync(db => db.PersonalProjects.AnyAsync(p => p.ProjectId == projectId)));
            Assert.False(await host.WithDbAsync(db => db.ClientSources.AnyAsync(s => s.FolderId == source)));
        }
        finally
        {
            await DisposeAsync(host, database);
        }
    }

    private static async Task<ClientSyncCleanup> RunCleanupAsync(ClientSyncTestHost host)
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ClientSyncMaintenance>().RunAsync(CancellationToken.None);
    }

    /// <summary>Moves the write time of every file of the area three days back (past the cleanup's grace period).</summary>
    private static void Age(string directory)
    {
        var old = DateTime.UtcNow.AddDays(-3);
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, old);
    }
}
