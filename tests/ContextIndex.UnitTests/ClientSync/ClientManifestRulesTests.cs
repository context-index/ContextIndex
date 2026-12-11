// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Modules.ClientSync;

namespace ContextIndex.UnitTests.ClientSync;

/// <summary>Validation of manifest entries and the merge of full manifests and delta changes with the base generation.</summary>
public sealed class ClientManifestRulesTests
{
    private static readonly ClientManifestLimits Limits = new(1000, 5, p => p.EndsWith(".env", StringComparison.Ordinal) || p.StartsWith("node_modules/", StringComparison.Ordinal));

    private static string Hash(char c) => new(c, 64);

    private static ClientManifestEntry Entry(string path, char hash = 'a', long size = 10) => new(path, Hash(hash), size, 0);

    [Fact]
    public void A_full_manifest_refuses_invalid_entries_with_their_reason_and_keeps_the_first_of_conflicting_paths()
    {
        var nfd = "cafe\u0301.md";
        var nfc = "caf\u00e9.md";
        var merge = ClientManifestRules.MergeFull([],
        [
            Entry("src/b.cs"), Entry("src/a.cs", 'b'), Entry("/etc/passwd"), Entry("../up.cs"), Entry("C:/x.cs"), Entry("a\\b.cs"), Entry(nfc), Entry(nfd),
            Entry("only-nfd-e\u0301.md"), new ClientManifestEntry("bad-hash.cs", "ABC", 1, 0), Entry("big.bin", size: 1001), Entry("negative.cs", size: -1),
            Entry("app/.env"), Entry("node_modules/x/index.js"), Entry("src/b.cs"), Entry("SRC/B.cs"), Entry("README.md"),
        ], Limits);

        var reasons = merge.Rejected.ToDictionary(r => r.Path, r => r.Reason);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["/etc/passwd"]);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["../up.cs"]);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["C:/x.cs"]);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["a\\b.cs"]);
        Assert.Equal(ClientRejectionReasons.UnicodeConflict, reasons[nfd]);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["only-nfd-e\u0301.md"]);
        Assert.Equal(ClientRejectionReasons.InvalidHash, reasons["bad-hash.cs"]);
        Assert.Equal(ClientRejectionReasons.InvalidHash, reasons["negative.cs"]);
        Assert.Equal(ClientRejectionReasons.TooLarge, reasons["big.bin"]);
        Assert.Equal(ClientRejectionReasons.Excluded, reasons["app/.env"]);
        Assert.Equal(ClientRejectionReasons.Excluded, reasons["node_modules/x/index.js"]);
        Assert.Contains(merge.Rejected, r => r is { Path: "src/b.cs", Reason: ClientRejectionReasons.Duplicate });
        Assert.Equal(ClientRejectionReasons.CaseConflict, reasons["SRC/B.cs"]);
        // Sorted by path (ordinal); the file limit (5) is not reached by the four accepted entries.
        Assert.Equal(["README.md", nfc, "src/a.cs", "src/b.cs"], merge.Entries.Select(e => e.Path));
        Assert.Equal((4, 0, 0, 0), (merge.Added, merge.Changed, merge.Deleted, merge.Renamed));
    }

    [Fact]
    public void Entries_beyond_the_file_limit_are_refused_with_limit()
    {
        var merge = ClientManifestRules.MergeFull([], Enumerable.Range(0, 7).Select(i => Entry($"f{i}.cs", "abcdef0"[i])).ToList(), Limits);
        Assert.Equal(5, merge.Entries.Count);
        Assert.Equal(2, merge.Rejected.Count(r => r.Reason == ClientRejectionReasons.Limit));
    }

    [Fact]
    public void A_full_manifest_counts_added_changed_deleted_and_renamed_files_against_the_base()
    {
        ClientManifestEntry[] base_ = [Entry("keep.cs", 'a'), Entry("change.cs", 'b'), Entry("delete.cs", 'c'), Entry("old-name.cs", 'd')];
        var merge = ClientManifestRules.MergeFull(base_, [Entry("keep.cs", 'a'), Entry("change.cs", 'e'), Entry("new-name.cs", 'd'), Entry("added.cs", 'f')], Limits);
        Assert.Equal((1, 1, 1, 1), (merge.Added, merge.Changed, merge.Deleted, merge.Renamed));
        Assert.Equal(["added.cs", "change.cs", "keep.cs", "new-name.cs"], merge.Entries.Select(e => e.Path));
    }

    [Fact]
    public void Delta_changes_upsert_delete_and_rename_in_order_and_a_case_only_rename_is_a_rename()
    {
        ClientManifestEntry[] base_ = [Entry("A.md", 'a'), Entry("b.cs", 'b'), Entry("c.cs", 'c')];
        var merge = ClientManifestRules.MergeChanges(base_,
        [
            new ClientChangeEntry(ClientChangeOperation.Rename, "a.md") { From = "A.md" },
            new ClientChangeEntry(ClientChangeOperation.Upsert, "b.cs") { Hash = Hash('e'), Size = 5 },
            new ClientChangeEntry(ClientChangeOperation.Delete, "c.cs"),
            new ClientChangeEntry(ClientChangeOperation.Delete, "unknown.cs"),
            new ClientChangeEntry(ClientChangeOperation.Upsert, "d.cs") { Hash = Hash('f'), Size = 7, Modified = 42 },
            new ClientChangeEntry(ClientChangeOperation.Rename, "x.cs") { From = "not-there.cs" },
            new ClientChangeEntry(ClientChangeOperation.Upsert, "B.CS") { Hash = Hash('9'), Size = 1 },
            new ClientChangeEntry(ClientChangeOperation.Upsert, "nohash.cs") { Size = 1 },
        ], Limits);

        Assert.Equal(["a.md", "b.cs", "d.cs"], merge.Entries.Select(e => e.Path));
        Assert.Equal(Hash('a'), merge.Entries[0].Hash);
        Assert.Equal(42, merge.Entries[2].Modified);
        Assert.Equal((1, 1, 1, 1), (merge.Added, merge.Changed, merge.Deleted, merge.Renamed));
        var reasons = merge.Rejected.ToDictionary(r => r.Path, r => r.Reason);
        Assert.Equal(ClientRejectionReasons.InvalidPath, reasons["x.cs"]);
        Assert.Equal(ClientRejectionReasons.CaseConflict, reasons["B.CS"]);
        Assert.Equal(ClientRejectionReasons.InvalidHash, reasons["nohash.cs"]);
    }

    [Fact]
    public void A_rename_onto_a_case_conflict_keeps_the_old_file()
    {
        ClientManifestEntry[] base_ = [Entry("one.cs", 'a'), Entry("Two.cs", 'b')];
        var merge = ClientManifestRules.MergeChanges(base_, [new ClientChangeEntry(ClientChangeOperation.Rename, "two.cs") { From = "one.cs" }], Limits);
        Assert.Equal(["Two.cs", "one.cs"], merge.Entries.Select(e => e.Path));
        Assert.Equal(ClientRejectionReasons.CaseConflict, Assert.Single(merge.Rejected).Reason);
    }

    [Fact]
    public void A_manifest_of_100k_entries_is_validated_merged_and_serialized_quickly()
    {
        var limits = new ClientManifestLimits(1_000_000, 200_000, _ => false);
        var entries = Enumerable.Range(0, 100_000)
            .Select(i => new ClientManifestEntry($"src/module{i % 500}/file{i}.cs", Convert.ToHexStringLower(BitConverter.GetBytes((long)i)).PadLeft(64, '0'), i, 0)).ToList();
        var watch = Stopwatch.StartNew();
        var full = ClientManifestRules.MergeFull([], entries, limits);
        var delta = ClientManifestRules.MergeChanges(full.Entries,
            [.. Enumerable.Range(0, 1000).Select(i => new ClientChangeEntry(ClientChangeOperation.Delete, $"src/module{i % 500}/file{i}.cs"))], limits);
        var bytes = ClientManifestFormat.Serialize(delta.Entries);
        var read = ClientManifestFormat.ReadManifest(new MemoryStream(bytes), long.MaxValue);
        watch.Stop();
        Assert.Equal(100_000, full.Entries.Count);
        Assert.Equal(99_000, read.Count);
        Assert.Equal(1000, delta.Deleted);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"100k entries took {watch.Elapsed}");
    }

    [Fact]
    public void Reading_stops_at_the_cap_and_refuses_lines_that_are_not_json()
    {
        var body = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("{\"p\":\"a.cs\",\"h\":\"" + Hash('a') + "\",\"s\":1,\"m\":0}\n", 100)));
        var tooLarge = Assert.Throws<ClientSyncException>(() => ClientManifestFormat.ReadManifest(new MemoryStream(body), 1000));
        Assert.Equal((413, ClientAgentErrorCodes.TooLarge), (tooLarge.Status, tooLarge.Code));
        var invalid = Assert.Throws<ClientSyncException>(() => ClientManifestFormat.ReadManifest(new MemoryStream("not json\n"u8.ToArray()), 1000));
        Assert.Equal(400, invalid.Status);
        Assert.Equal(100, ClientManifestFormat.ReadManifest(new MemoryStream(body), body.Length).Count);
    }
}
