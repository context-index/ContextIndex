// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.ClientSync;

namespace ContextIndex.UnitTests.ClientSync;

/// <summary>The per-user content store of the client agent on the file system.</summary>
public sealed class ClientBlobStoreTests : IDisposable
{
    private sealed record Paths(string DataDirectory) : IDataPaths
    {
        public string ModelsDirectory => DataDirectory;
        public string GitMirrorsDirectory => DataDirectory;
        public string PluginsDirectory => DataDirectory;
        public string KeysDirectory => DataDirectory;
        public string ReportsDirectory => DataDirectory;
    }

    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-blobstore-" + Guid.NewGuid().ToString("N")[..10]);
    private readonly ClientBlobStore store;

    public ClientBlobStoreTests() => store = new ClientBlobStore(new ClientSyncStoreOptions { MinimumFreeSpaceMb = 0 }, new Paths(root));

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string HashOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string ReadAll(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task Content_is_stored_under_its_verified_hash_compressed_when_that_pays_and_only_once()
    {
        var text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("public sealed class Example { }\n", 400)));
        var random = RandomNumberGenerator.GetBytes(4096);
        var compressible = await store.WriteAsync("alice", HashOf(text), text, CancellationToken.None);
        var incompressible = await store.WriteAsync("alice", HashOf(random), random, CancellationToken.None);
        Assert.NotNull(compressible);
        Assert.True(compressible.Created);
        Assert.True(compressible.StoredBytes < text.Length / 5);
        Assert.True(store.Find("alice", HashOf(text))!.Compressed);
        Assert.False(store.Find("alice", HashOf(random))!.Compressed);
        Assert.Equal(random.Length, incompressible!.StoredBytes);
        Assert.Equal(text.Length, ClientBlobStore.RawLength(store.Find("alice", HashOf(text))!));
        await using (var stream = store.OpenRead("alice", HashOf(text))!) Assert.Equal(Encoding.UTF8.GetString(text), ReadAll(stream));

        var again = await store.WriteAsync("alice", HashOf(text), text, CancellationToken.None);
        Assert.False(again!.Created);
        Assert.Null(await store.WriteAsync("alice", HashOf(random), text, CancellationToken.None));
        Assert.Equal(2, store.EnumerateBlobs("alice").Count());
    }

    [Fact]
    public async Task Each_user_has_an_own_area_named_by_a_keyed_hash_and_nobody_sees_another_users_content()
    {
        var content = "shared snippet"u8.ToArray();
        await store.WriteAsync("alice", HashOf(content), content, CancellationToken.None);
        Assert.True(store.Exists("alice", HashOf(content)));
        Assert.False(store.Exists("bob", HashOf(content)));
        Assert.Null(store.OpenRead("bob", HashOf(content)));
        Assert.NotEqual(store.OwnerKey("alice"), store.OwnerKey("bob"));
        Assert.Equal(16, store.OwnerKey("alice").Length);
        Assert.DoesNotContain("alice", store.UserDirectory("alice"), StringComparison.Ordinal);
        // The key is stable for the store and differs between stores (installations).
        Assert.Equal(store.OwnerKey("alice"), new ClientBlobStore(new ClientSyncStoreOptions(), new Paths(root)).OwnerKey("alice"));
        var other = Path.Combine(root, "other");
        Assert.NotEqual(store.OwnerKey("alice"), new ClientBlobStore(new ClientSyncStoreOptions(), new Paths(other)).OwnerKey("alice"));
    }

    [Fact]
    public void A_generation_is_written_once_and_read_back_sorted()
    {
        var source = Guid.NewGuid();
        ClientManifestEntry[] entries = [new("a.cs", new string('a', 64), 1, 5), new("b/c.md", new string('b', 64), 2, 6)];
        Assert.True(store.TryWriteManifest("alice", source, 1, entries, out var hash));
        Assert.Equal(64, hash.Length);
        Assert.False(store.TryWriteManifest("alice", source, 1, entries, out _));
        Assert.Equal(entries, store.ReadManifest("alice", source, 1));
        Assert.Empty(store.ReadManifest("alice", source, 0)!);
        Assert.Null(store.ReadManifest("alice", source, 2));
        Assert.Null(store.ReadManifest("bob", source, 1));
        Assert.Equal([1L], store.ListManifests("alice", source).Select(m => m.Generation));
    }

    [Fact]
    public async Task A_large_upload_is_stored_part_by_part_resumed_and_verified_as_a_whole()
    {
        var content = RandomNumberGenerator.GetBytes(2500);
        var upload = new ClientUploadState(Guid.NewGuid(), Guid.NewGuid(), HashOf(content), content.Length, 1000, DateTimeOffset.UtcNow);
        Assert.Equal(3, upload.PartCount);
        Assert.Equal(500, upload.PartLength(2));
        store.CreateUpload("alice", upload);
        Assert.Null(store.FindUpload("bob", upload.UploadId));
        Assert.True(await store.WritePartAsync("alice", upload, 2, new MemoryStream(content[2000..]), CancellationToken.None));
        Assert.False(await store.WritePartAsync("alice", upload, 0, new MemoryStream(content[..999]), CancellationToken.None));
        Assert.False(await store.WritePartAsync("alice", upload, 0, new MemoryStream(content[..1001]), CancellationToken.None));
        Assert.Equal([2], store.ReceivedParts("alice", upload));
        Assert.True(await store.WritePartAsync("alice", upload, 0, new MemoryStream(content[..1000]), CancellationToken.None));
        Assert.True(await store.WritePartAsync("alice", upload, 1, new MemoryStream(content[1000..2000]), CancellationToken.None));
        Assert.Equal([0, 1, 2], store.ReceivedParts("alice", upload));

        var assembled = await store.AssembleAsync("alice", upload, CancellationToken.None);
        var write = await store.WriteFileAsync("alice", upload.Hash, assembled, CancellationToken.None);
        Assert.True(write!.Created);
        Assert.Equal(content.Length, write.RawBytes);
        await using var stream = store.OpenRead("alice", upload.Hash)!;
        var read = new MemoryStream();
        await stream.CopyToAsync(read);
        Assert.Equal(content, read.ToArray());
    }

    [Fact]
    public async Task An_upload_whose_content_does_not_match_its_hash_is_not_stored()
    {
        var content = RandomNumberGenerator.GetBytes(100);
        var upload = new ClientUploadState(Guid.NewGuid(), Guid.NewGuid(), new string('c', 64), content.Length, 1000, DateTimeOffset.UtcNow);
        store.CreateUpload("alice", upload);
        Assert.True(await store.WritePartAsync("alice", upload, 0, new MemoryStream(content), CancellationToken.None));
        var assembled = await store.AssembleAsync("alice", upload, CancellationToken.None);
        Assert.Null(await store.WriteFileAsync("alice", upload.Hash, assembled, CancellationToken.None));
        Assert.False(store.Exists("alice", upload.Hash));
    }

    [Fact]
    public void Writes_that_would_go_below_the_free_space_are_refused_with_507()
    {
        var strict = new ClientBlobStore(new ClientSyncStoreOptions { MinimumFreeSpaceMb = int.MaxValue }, new Paths(root));
        var ex = Assert.Throws<ClientSyncException>(() => strict.EnsureFreeSpace(1));
        Assert.Equal((507, ClientAgentErrorCodes.InsufficientStorage), (ex.Status, ex.Code));
        Assert.True(strict.IsLowOnSpace());
        Assert.False(store.IsLowOnSpace());
    }
}
