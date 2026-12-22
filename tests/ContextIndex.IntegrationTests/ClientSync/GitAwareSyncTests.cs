// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Connectors;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Git;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.ClientSync.ClientSyncTestHost;
using Routes = ContextIndex.Core.ClientAgents.ClientAgentProtocol.Routes;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// Git-aware sync: a working copy of a company repository uploads only what differs from the server's bare mirror of it, and the privacy
/// boundary holds (only a company project the owner can read, only paths that project indexes, only content whose hash the agent knows).
/// </summary>
public sealed class GitAwareSyncTests
{
    private const string MirrorUrl = "https://git.example.org/acme/shop.git";
    // The agent reports the remote of its checkout; another spelling of the same repository.
    private const string AgentRemote = "git@git.example.org:acme/shop.git";

    private static readonly string Alpha = string.Concat(Enumerable.Repeat("public sealed class Alpha { }\n", 50));
    private const string Beta = "public sealed class Beta { }\n";
    private const string Readme = "# Shop\n\nThe shop.\n";
    private const string Secret = "# Internal\n\nNot indexed by the company project.\n";

    private sealed record Company(string Commit, string MirrorPath);

    /// <summary>A company project "shop" with a remote-mirror folder (excluding <c>internal/**</c>) and its bare mirror where the indexer keeps it.</summary>
    private static async Task<Company> CreateCompanyAsync(ClientSyncTestHost host)
    {
        var work = Path.Combine(host.Root, "company-work");
        Directory.CreateDirectory(work);
        GitFixture.Run(work, "init", "-q", "-b", "main");
        GitFixture.Write(work, "src/Alpha.cs", Alpha);
        GitFixture.Write(work, "src/Beta.cs", Beta);
        GitFixture.Write(work, "docs/readme.md", Readme);
        GitFixture.Write(work, "internal/notes.md", Secret);
        GitFixture.Run(work, "add", "-A");
        GitFixture.Run(work, "commit", "-q", "-m", "initial");
        var commit = GitFixture.Run(work, "rev-parse", "HEAD").Trim();

        var folder = new SourceFolder
        {
            Name = "shop", Kind = SourceKind.Mixed, GitMode = GitMode.RemoteMirror, RemoteUrl = MirrorUrl, GitRef = "main", ExcludePatterns = ["internal/**"],
        };
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IProjectsDb>();
            db.Projects.Add(new Project { Id = "shop", Name = "Shop", IndexingMode = IndexingMode.Manual, Folders = [folder] });
            await db.SaveChangesAsync();
        }
        var mirror = GitRefConnector.MirrorPath(host.Services.GetRequiredService<IDataPaths>().GitMirrorsDirectory, folder.Id, MirrorUrl);
        Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
        GitFixture.Run(host.Root, "clone", "-q", "--mirror", work, mirror);
        return new Company(commit, mirror);
    }

    private static async Task<(HttpClient Agent, Guid SourceId)> AgentWithRepositoryAsync(ClientSyncTestHost host, string ownerUserId)
    {
        var device = await host.AddDeviceAsync(ownerUserId);
        var agent = host.Device(device);
        var created = await agent.PostAsync(Url(Routes.Sources),
            Json(new CreateClientSourceRequest(Guid.NewGuid(), "shop") { GitRemote = AgentRemote }, Types.CreateClientSourceRequest));
        return (agent, (await ReadAsync(created, Types.ClientSourceInfo)).SourceId);
    }

    private static async Task<(Guid Session, ClientManifestResult Result)> ManifestAsync(HttpClient agent, Guid sourceId, IReadOnlyList<string> gitBases,
        params ClientManifestEntry[] entries)
    {
        var session = await ReadAsync(await agent.PostAsync(Url(Routes.Sessions, ("sourceId", sourceId)),
            Json(new OpenClientSyncSessionRequest(0, ClientSyncMode.Full), Types.OpenClientSyncSessionRequest)), Types.ClientSyncSessionInfo);
        var query = string.Concat(gitBases.Select((c, i) => (i == 0 ? "?" : "&") + ClientAgentProtocol.GitBaseParameter + "=" + c));
        var result = await ReadAsync(await agent.PutAsync(Url(Routes.SessionManifest, ("sessionId", session.SessionId)) + query, Ndjson(entries, Types.ClientManifestEntry)),
            Types.ClientManifestResult);
        return (session.SessionId, result);
    }

    private static ClientManifestEntry Entry(string path, string text) => EntryOf(path, Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task Unchanged_files_of_a_readable_company_repository_are_taken_from_its_mirror_and_only_the_rest_is_uploaded()
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        await using var host = new ClientSyncTestHost();
        await host.StartAsync();
        var company = await CreateCompanyAsync(host);
        var alice = await host.CreateUserAsync("alice", Roles.Reader);
        await host.GrantAsync("shop", PrincipalType.User, alice, AccessLevel.Read);
        var (agent, sourceId) = await AgentWithRepositoryAsync(host, alice);
        using var _ = agent;

        // Alpha is checked out with CRLF line endings, Beta changed locally, readme unchanged, the internal notes unchanged but not indexed by the
        // company project. The first base commit is unknown to the mirror; the second is the branch's commit.
        var alphaCrlf = Alpha.Replace("\n", "\r\n", StringComparison.Ordinal);
        var changedBeta = Beta + "// local change\n";
        var (session, result) = await ManifestAsync(agent, sourceId, [new string('a', 40), company.Commit],
            Entry("src/Alpha.cs", alphaCrlf), Entry("src/Beta.cs", changedBeta), Entry("docs/readme.md", Readme), Entry("internal/notes.md", Secret));

        Assert.Equal(2, result.Seeded);
        Assert.Equal(new[] { Entry("src/Beta.cs", changedBeta).Hash, Entry("internal/notes.md", Secret).Hash }.Order(), result.Missing.Order());
        Assert.True(host.Store.Exists(alice, Entry("src/Alpha.cs", alphaCrlf).Hash));

        Assert.True((await agent.PostAsync(Url(Routes.Packs), Pack([Encoding.UTF8.GetBytes(changedBeta), Encoding.UTF8.GetBytes(Secret)]))).IsSuccessStatusCode);
        var commit = await agent.PostAsync(Url(Routes.SessionCommit, ("sessionId", session)), new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.True(commit.IsSuccessStatusCode, await commit.Content.ReadAsStringAsync());
        using var scope = host.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .SingleAsync(a => a.Action == "agent.sync-committed");
        Assert.Contains("taken from the company repository: 2", audit.Details, StringComparison.Ordinal);
        // Seeded contents count in the storage, not as uploaded bytes.
        var usage = await host.WithDbAsync(db => db.ClientStorage.AsNoTracking().SingleAsync(u => u.OwnerUserId == alice));
        Assert.Equal(alphaCrlf.Length + changedBeta.Length + Readme.Length + Secret.Length, usage.RawBytes);
    }

    [Fact]
    public async Task Nothing_is_taken_from_a_company_repository_the_owner_cannot_read_or_without_a_base_commit()
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        await using var host = new ClientSyncTestHost();
        await host.StartAsync();
        var company = await CreateCompanyAsync(host);
        var bob = await host.CreateUserAsync("bob", Roles.Reader);
        var (agent, sourceId) = await AgentWithRepositoryAsync(host, bob);
        using var _ = agent;

        var (session, refused) = await ManifestAsync(agent, sourceId, [company.Commit], Entry("docs/readme.md", Readme));
        Assert.Equal(0, refused.Seeded);
        Assert.Single(refused.Missing);
        Assert.True((await agent.DeleteAsync(Url(Routes.Session, ("sessionId", session)))).IsSuccessStatusCode);

        // Readable now, but the agent names no valid commit: still nothing.
        await host.GrantAsync("shop", PrincipalType.User, bob, AccessLevel.Read);
        var (_, withoutBase) = await ManifestAsync(agent, sourceId, ["not-a-commit"], Entry("docs/readme.md", Readme));
        Assert.Equal(0, withoutBase.Seeded);
        Assert.False(host.Store.Exists(bob, Entry("docs/readme.md", Readme).Hash));
    }
}
