// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// Fast tests of the usage statistics building blocks (no database): the hash chain and its tamper detection, the request signature,
/// counter keys and the classes that replace identifying values. The vectors are shared with the receiver's tests
/// (contextindex-stats/receiver/test/worker/vectors), so both sides compute the same hashes and signatures.
/// </summary>
public sealed class UsageStatisticsUnitTests
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef");

    [Fact]
    public void Bucket_hashes_match_the_receiver_test_vectors()
    {
        var first = UsageHashChain.Hash(1, "2026-11-22T09:00:00Z", UsageHashChain.Genesis, new Dictionary<string, long>
        {
            // Insertion order must not matter: the canonical form sorts the keys ordinally.
            ["mcp.tool_calls{tool=search,transport=stdio}"] = 3,
            ["api.requests{group=search,status=2xx}"] = 12,
        });
        Assert.Equal("b130eba171d0e6e1e64a7b4a400e7d03d04975255854773b165f115fc59a94aa", first);
        Assert.Equal("4cb16e3724737c5f85efccce15ff0c78fc1037aab47095671e44085067ad5647",
            UsageHashChain.Hash(2, "2026-11-22T10:00:00Z", first, new Dictionary<string, long>()));
        Assert.Equal("contextindex-usage-v1\n1\n2026-11-22T09:00:00Z\n" + UsageHashChain.Genesis + "\na{b=c}=1\n",
            UsageHashChain.Canonical(1, "2026-11-22T09:00:00Z", UsageHashChain.Genesis, [new("a{b=c}", 1)]));
    }

    [Fact]
    public void The_signature_matches_the_receiver_test_vector()
    {
        Assert.Equal("v1=3c0314931ffdf892d449cdc4b4c84a2b28bd6fcded2e96530dcb2f872affbc91",
            UsageReportSigner.Sign("test-secret", "1795000000", "{\"schema\":1}"u8));
        // Any change of the body or the timestamp changes the signature.
        Assert.NotEqual(UsageReportSigner.Sign("test-secret", "1795000000", "{\"schema\":1}"u8), UsageReportSigner.Sign("test-secret", "1795000001", "{\"schema\":1}"u8));
        Assert.NotEqual(UsageReportSigner.Sign("test-secret", "1795000000", "{\"schema\":1}"u8), UsageReportSigner.Sign("test-secret", "1795000000", "{\"schema\":2}"u8));
        Assert.NotEqual(UsageReportSigner.Sign("test-secret", "1795000000", "{\"schema\":1}"u8), UsageReportSigner.Sign("other-secret", "1795000000", "{\"schema\":1}"u8));
    }

    private static List<UsageBucket> Chain(int count)
    {
        var rows = new List<UsageBucket>();
        var previous = UsageHashChain.Genesis;
        var hour = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
        for (var i = 1; i <= count; i++)
        {
            var counters = new Dictionary<string, long> { [UsageMetrics.Key(UsageMetrics.SearchRequests, ("channel", "api"), ("mode", "hybrid"))] = i * 10 };
            var row = UsageHashChain.Seal(Key, i, hour.AddHours(i), previous, counters, hour);
            rows.Add(row);
            previous = row.Hash;
        }
        return rows;
    }

    [Fact]
    public void An_untouched_chain_verifies()
    {
        Assert.Equal(UsageChainCheck.Ok, UsageHashChain.Verify(Chain(5), UsageHashChain.Genesis, Key));
        Assert.True(UsageHashChain.Verify([], UsageHashChain.Genesis, Key).Verified);
    }

    [Fact]
    public void Every_kind_of_database_edit_breaks_the_chain()
    {
        // A changed counter (hash no longer matches the content).
        var rows = Chain(5);
        rows[2].Counters = rows[2].Counters.Replace("30", "3000", StringComparison.Ordinal);
        Assert.Equal((false, 3L, "hash"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));

        // A changed counter with a recomputed SHA-256 (what anyone can do without the key ring): the local MAC fails.
        rows = Chain(5);
        var counters = UsageHashChain.ParseCounters(rows[2].Counters);
        counters[counters.Keys.First()] = 999_999;
        rows[2].Counters = UsageHashChain.SerializeCounters(counters);
        rows[2].Hash = UsageHashChain.Hash(3, UsageHashChain.HourText(rows[2].HourStart), rows[2].PreviousHash, counters);
        Assert.Equal((false, 3L, "mac"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));

        // A deleted row in the middle (sequence hole), a deleted first row (anchor) and a reordered pair.
        rows = Chain(5);
        rows.RemoveAt(2);
        Assert.Equal((false, 4L, "sequence"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
        rows = Chain(5);
        rows.RemoveAt(0);
        Assert.Equal((false, 2L, "link"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
        // ... unless the anchor is the hash of the removed row (pruning by the service itself).
        Assert.True(UsageHashChain.Verify(rows, Chain(1)[0].Hash, Key).Verified);

        // A changed hour, a forged key, invalid counter keys or negative values.
        rows = Chain(3);
        rows[1].HourStart = rows[1].HourStart.AddHours(5);
        Assert.Equal((false, 2L, "hash"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
        Assert.Equal((false, 1L, "mac"), Result(UsageHashChain.Verify(Chain(3), UsageHashChain.Genesis, RandomNumberGenerator.GetBytes(32))));
        rows = Chain(2);
        rows[0].Counters = "{\"Project Secret\":1}";
        Assert.Equal((false, 1L, "counters"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
        rows[0].Counters = "{\"search.requests\":-5}";
        Assert.Equal((false, 1L, "counters"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
        rows[0].Counters = "not json";
        Assert.Equal((false, 1L, "counters"), Result(UsageHashChain.Verify(rows, UsageHashChain.Genesis, Key)));
    }

    private static (bool, long?, string?) Result(UsageChainCheck check) => (check.Verified, check.BrokenAtSequence, check.Reason);

    [Fact]
    public void Counter_keys_are_sorted_normalized_and_restricted_to_known_metrics()
    {
        Assert.Equal("api.requests{group=search,status=2xx}", UsageMetrics.Key(UsageMetrics.ApiRequests, ("status", "2xx"), ("group", "search")));
        Assert.Equal("index.runs_failed", UsageMetrics.Key(UsageMetrics.IndexRunsFailed));
        Assert.Equal("my-project-c--users-x", UsageMetrics.Value("My Project/C:\\Users\\X"));
        Assert.Equal("none", UsageMetrics.Value("  "));
        Assert.Equal(64, UsageMetrics.Value(new string('a', 200)).Length);
        Assert.Throws<ArgumentException>(() => UsageMetrics.Key("project.names"));
        foreach (var metric in UsageMetrics.All) Assert.True(UsageMetrics.IsValidKey(UsageMetrics.Key(metric, ("model", "qwen3-1.7b-q8"))), metric);
        Assert.False(UsageMetrics.IsValidKey("search.requests{mode=Hybrid Search}"));

        var set = new UsageCounterSet();
        set.Add(UsageMetrics.ChatTokensGenerated, 0, ("model", "x"));
        set.Add(UsageMetrics.ChatTokensGenerated, -3, ("model", "x"));
        set.Add(UsageMetrics.ChatTokensGenerated, 5, ("model", "x"));
        set.Add(UsageMetrics.ChatTokensGenerated, 7, ("model", "x"));
        Assert.Equal(new Dictionary<string, long> { ["chat.tokens_generated{model=x}"] = 12 }, set.Values);
    }

    [Fact]
    public void Identifying_values_become_classes()
    {
        Assert.Equal("8-15", UsageClasses.CpuCores(12));
        Assert.Equal("64+", UsageClasses.CpuCores(128));
        Assert.Equal("16-31gb", UsageClasses.Memory((long)(15.8 * 1024 * 1024 * 1024)));
        Assert.Equal("<4gb", UsageClasses.Memory(2L * 1024 * 1024 * 1024));
        Assert.Equal("unknown", UsageClasses.Memory(null));
        Assert.Equal("8-15gb", UsageClasses.GpuMemory(12L * 1024 * 1024 * 1024));
        Assert.Equal("24-47gb", UsageClasses.GpuMemory(24L * 1024 * 1024 * 1024));
        Assert.Equal("1k-9k", UsageClasses.Count(4321));
        Assert.Equal("0", UsageClasses.Count(0));
        Assert.Equal("10m+", UsageClasses.Count(50_000_000));

        Assert.Equal(("nvidia", "discrete"), Gpu("NVIDIA GeForce RTX 4070 Laptop GPU"));
        Assert.Equal(("amd", "integrated"), Gpu("AMD Radeon(TM) Graphics"));
        Assert.Equal(("amd", "integrated"), Gpu("AMD Radeon 780M"));
        Assert.Equal(("amd", "discrete"), Gpu("AMD Radeon RX 7900 XTX"));
        Assert.Equal(("intel", "integrated"), Gpu("Intel(R) UHD Graphics 770"));
        Assert.Equal(("intel", "integrated"), Gpu("Intel(R) Arc(TM) Graphics"));
        Assert.Equal(("intel", "discrete"), Gpu("Intel(R) Arc(TM) A770 Graphics"));
        Assert.Equal(("apple", "integrated"), Gpu("Apple M3 Max"));
        Assert.Equal(("virtual", "unknown"), Gpu("Microsoft Basic Render Driver"));
    }

    private static (string, string) Gpu(string name)
    {
        var vendor = UsageClasses.GpuVendor(name);
        return (vendor, UsageClasses.GpuKind(vendor, name));
    }

    [Fact]
    public void Route_templates_and_model_references_never_carry_names()
    {
        Assert.Equal("search", UsageClasses.RouteGroup("GET /api/v1/search"));
        Assert.Equal("documents", UsageClasses.RouteGroup("GET /api/v1/projects/{projectId}/documents/{documentId}"));
        Assert.Equal("projects", UsageClasses.RouteGroup("GET /api/v1/projects/{projectId}"));
        Assert.Equal("admin", UsageClasses.RouteGroup("PUT /api/v1/admin/usage-statistics/enabled"));
        Assert.Equal("unmatched", UsageClasses.RouteGroup("(unmatched)"));
        Assert.Equal("other", UsageClasses.RouteGroup("GET /api/docs"));

        Assert.Equal("qwen3-4b-q4km", UsageClasses.ChatModel("local:qwen3-4b-q4km"));
        Assert.Equal("local-custom", UsageClasses.ChatModel("local:my-private-finetune"));
        Assert.Equal("ollama", UsageClasses.ChatModel("ollama:llama3:70b"));
        Assert.Equal("openai-compatible", UsageClasses.ChatModel("openai:gpt-secret"));
        Assert.Equal("multilingual-e5-small", UsageClasses.EmbeddingModel("onnx", "multilingual-e5-small"));
        Assert.Equal("custom", UsageClasses.EmbeddingModel("ollama", "nomic-embed-text"));
        Assert.Equal("custom", UsageClasses.EmbeddingModel("onnx", "C:\\models\\mine"));

        Assert.Equal("vulkan-nvidia", UsageClasses.LoadDevice("GPU NVIDIA GeForce RTX 4090, 36/36 layers, 2 parallel; load 812 ms"));
        Assert.Equal("vulkan-split", UsageClasses.LoadDevice("GPU split A 50 % + B 50 %, 36/36 layers, 2 parallel; load 900 ms"));
        Assert.Equal("cpu", UsageClasses.LoadDevice("CPU (no GPU), 2 parallel; load 300 ms"));
        Assert.Equal("multi-instance", UsageClasses.LoadDevice("instance a: CPU, 1 parallel; instance b: GPU X, 1/1 layers, 1 parallel; load 1 ms"));
        Assert.Equal("unknown", UsageClasses.LoadDevice(null));
        Assert.Equal("search_knowledge", UsageSourceReader.ToolName("search_knowledge"));
        Assert.Equal("other", UsageSourceReader.ToolName("(unknown)"));
    }

    private static ProductBuild BuildOf(string channel) => ProductInfo.Parse("1.0.0" + (channel == "stable" ? "" : "-x") + "+abc", channel, null, null, null);

    [Fact]
    public void The_receiver_is_resolved_from_the_configuration_the_built_in_default_or_nothing()
    {
        var release = BuildOf(ReleaseChannels.Prerelease);
        var dev = BuildOf(ReleaseChannels.Development);
        // Development builds (every test run, every build from source) never use the built-in receiver.
        Assert.Null(UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions(), dev, out var source));
        Assert.Equal("development-build", source);
        // Release builds use the built-in default; while it is the placeholder, nothing is sent.
        var builtIn = UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions(), release, out source);
        if (UsageStatisticsDefaults.IsPlaceholder(UsageStatisticsDefaults.Endpoint))
        {
            Assert.Null(builtIn);
            Assert.Equal("placeholder", source);
        }
        else
        {
            Assert.Equal("built-in", source);
            Assert.Equal(Uri.UriSchemeHttps, builtIn!.Scheme);
        }
        // An explicit empty string (or off/none) turns sending off, also for release builds.
        foreach (var off in new[] { "", "  ", "off", "None" })
        {
            Assert.Null(UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions { Endpoint = off }, release, out source));
            Assert.Equal("off", source);
        }
        Assert.Equal("https://usage.example.org/", UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions { Endpoint = "https://usage.example.org" }, dev, out source)!.AbsoluteUri);
        Assert.Equal("configuration", source);
        Assert.Equal("https://usage.example.org/base/", UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions { Endpoint = "https://usage.example.org/base/" }, dev, out _)!.AbsoluteUri);
        foreach (var invalid in new[] { "http://usage.example.org", "ftp://x", "https://user:pw@usage.example.org", "not a url" })
        {
            Assert.Null(UsageStatisticsOptions.ResolveEndpoint(new UsageStatisticsOptions { Endpoint = invalid }, release, out source));
            Assert.Equal("invalid", source);
        }
    }

    [Fact]
    public void Back_off_grows_to_twelve_hours_with_jitter()
    {
        Assert.InRange(UsageStatisticsService.Backoff(1), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15 * 1.25));
        Assert.InRange(UsageStatisticsService.Backoff(3), TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(75));
        Assert.InRange(UsageStatisticsService.Backoff(50), TimeSpan.FromHours(12), TimeSpan.FromHours(15));
    }
}
