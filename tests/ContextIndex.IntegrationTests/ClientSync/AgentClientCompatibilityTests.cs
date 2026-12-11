// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
#if CONTEXTINDEX_AGENT_CORE
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Agent;
using ContextIndex.Agent.Protocol;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using static ContextIndex.IntegrationTests.ClientSync.ClientSyncTestHost;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The agent's own protocol client (<see cref="AgentApiClient"/>, ContextIndex.Agent.Core) against the real server: enrollment, handshake, a
/// full sync with a pack and a resumable upload, a delta, the refusal codes the agent acts on (generation conflict, missing content,
/// takeover) and the takeover by a second device. Compiled when the agent engine is part of the solution.
/// </summary>
public sealed class AgentClientCompatibilityTests
{
    [Fact]
    public async Task The_agent_protocol_client_syncs_against_the_server()
    {
        await using var host = new ClientSyncTestHost();
        await host.StartAsync();
        AgentHttp.HandlerFactory = () => host.Server.CreateHandler();
        var server = new Uri(ServerAddress);
        var alice = await host.CreateUserAsync("alice", Roles.Reader);

        using var laptop = new AgentApiClient(server, null, new AgentSettings());
        var enrolled = await laptop.EnrollAsync(new AgentEnrollRequest(await host.CodeAsync(alice), "Laptop", "win-x64", AgentVersion.Current));
        laptop.Token = enrolled.Token;
        var hello = await laptop.HelloAsync(new AgentHelloRequest(AgentVersion.Current, "win-x64", null, "Laptop"));
        Assert.Equal(enrolled.DeviceId, hello.DeviceId);
        // The folder is registered by the agent's own client (POST /sources with its device token), as `contextindex-agent add` does.
        var created = await laptop.CreateSourceAsync(new CreateClientSourceRequest(Guid.NewGuid(), "app"));
        Assert.StartsWith(PersonalProjectIds.Prefix, created.ProjectId, StringComparison.Ordinal);
        var source = created.SourceId;

        // A full sync: a small file in a pack, a large one in parts.
        var small = Encoding.UTF8.GetBytes("public sealed class Alpha { }\n");
        var large = RandomNumberGenerator.GetBytes((int)ClientAgentProtocol.Defaults.PartBytes + 4096);
        var session = await laptop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(0, ClientSyncMode.Full));
        var manifest = await laptop.PutManifestAsync(session.SessionId, [EntryOf("data/large.bin", large), EntryOf("src/alpha.cs", small)]);
        Assert.Equal(2, manifest.MissingCount);
        var early = await Assert.ThrowsAsync<AgentApiException>(() => laptop.CommitAsync(session.SessionId));
        Assert.Equal((HttpStatusCode.Conflict, ClientAgentErrorCodes.MissingBlobs), (early.Status, early.Code));
        Assert.Equal(2, early.Missing.Count);
        Assert.Equal([HashOf(small)], (await laptop.UploadPackAsync(Frames([small]))).Stored);
        var upload = await laptop.StartUploadAsync(new StartClientUploadRequest(HashOf(large), large.Length));
        await laptop.PutPartAsync(upload.UploadId, 0, large.AsMemory(0, (int)upload.PartBytes));
        Assert.Equal([0], (await laptop.GetUploadAsync(upload.UploadId)).ReceivedParts);
        await laptop.PutPartAsync(upload.UploadId, 1, large.AsMemory((int)upload.PartBytes));
        await laptop.CompleteUploadAsync(upload.UploadId);
        Assert.Equal(1, (await laptop.CommitAsync(session.SessionId)).Generation);

        // A delta with a rename; a stale base generation is the conflict code the agent recovers from.
        var stale = await Assert.ThrowsAsync<AgentApiException>(() => laptop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(0, ClientSyncMode.Delta)));
        Assert.Equal(ClientAgentErrorCodes.GenerationConflict, stale.Code);
        var delta = await laptop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(1, ClientSyncMode.Delta));
        var changes = await laptop.PutChangesAsync(delta.SessionId, [new ClientChangeEntry(ClientChangeOperation.Rename, "src/beta.cs") { From = "src/alpha.cs" }]);
        Assert.Empty(changes.Missing);
        var second = await laptop.CommitAsync(delta.SessionId);
        Assert.Equal((2L, 1), (second.Generation, second.Renamed));
        Assert.Equal(2, (await laptop.GetSourceStatusAsync(source)).Generation);

        // A second device takes the folder over; the first one gets the code that makes it stop syncing the folder.
        using var desktop = new AgentApiClient(server, null, new AgentSettings());
        desktop.Token = (await desktop.EnrollAsync(new AgentEnrollRequest(await host.CodeAsync(alice), "Desktop", "linux-x64", AgentVersion.Current))).Token;
        var refused = await Assert.ThrowsAsync<AgentApiException>(() => desktop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(2, ClientSyncMode.Delta)));
        Assert.Equal(ClientAgentErrorCodes.SourceTakenOver, refused.Code);
        Assert.NotEqual(enrolled.DeviceId, (await desktop.TakeoverAsync(source)).ActiveDeviceId);
        var takenOver = await Assert.ThrowsAsync<AgentApiException>(() => laptop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(2, ClientSyncMode.Delta)));
        Assert.Equal((HttpStatusCode.Conflict, ClientAgentErrorCodes.SourceTakenOver), (takenOver.Status, takenOver.Code));
        var resumed = await desktop.OpenSessionAsync(source, new OpenClientSyncSessionRequest(2, ClientSyncMode.Delta));
        await desktop.AbortSessionAsync(resumed.SessionId);
    }
}
#endif
