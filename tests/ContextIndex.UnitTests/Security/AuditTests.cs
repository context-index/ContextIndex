// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;

namespace ContextIndex.UnitTests.Security;

/// <summary>The audit helpers: old → new descriptions, secret masking and the ambient actor of a flow.</summary>
public sealed class AuditTests
{
    private sealed class Sample
    {
        public string Name { get; set; } = "";
        public int Limit { get; set; }
        public string? SmtpPassword { get; set; }
        public string? Endpoint { get; set; }
        public List<string> Tags { get; set; } = [];
        public int MaxTokens { get; set; }
    }

    [Fact]
    public void Changes_are_described_as_old_to_new_with_list_items_and_masked_secrets()
    {
        var before = new Sample { Name = "a", Limit = 1, SmtpPassword = "old-secret", Endpoint = "https://u:p@host/x", Tags = ["x", "y"], MaxTokens = 10 };
        var after = new Sample { Name = "b", Limit = 1, SmtpPassword = "new-secret", Endpoint = "https://u:q@host/y", Tags = ["y", "z"], MaxTokens = 20 };
        var text = AuditChanges.Describe(before, after);
        Assert.Equal("Name: a → b; SmtpPassword: *** → *** (changed); Endpoint: https://***@host/x → https://***@host/y; Tags: +z -x; MaxTokens: 10 → 20", text);
        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
        Assert.Null(AuditChanges.Describe(before, before));
        Assert.Equal("SmtpPassword: (none) → ***", AuditChanges.Change("SmtpPassword", null, "set"));
    }

    [Fact]
    public void Initial_values_and_json_documents_are_described()
    {
        Assert.Equal("Name: n; Limit: 3; MaxTokens: 0", AuditChanges.Describe(null, new Sample { Name = "n", Limit = 3 }));
        Assert.Equal("Name: n; Enabled: true", AuditChanges.Values(("Name", "n"), ("Skipped", null), ("Enabled", true)));
        Assert.Equal("email.host: a → b; telegram.botToken: *** → *** (changed); types: [x] → [x, y]",
            AuditChanges.DescribeJson("""{"email":{"host":"a","port":25},"telegram":{"botToken":"t1"},"types":["x"]}""",
                """{"email":{"host":"b","port":25},"telegram":{"botToken":"t2"},"types":["x","y"]}"""));
    }

    [Theory]
    [InlineData("password=hunter2; user=bob", "password=***; user=bob")]
    [InlineData("ApiKey: abc123 → def456", "ApiKey: ***")]
    [InlineData("BotToken: (none) → ***", "BotToken: (none) → ***")]
    [InlineData("MaxTokens: 1 → 2", "MaxTokens: 1 → 2")]
    [InlineData("url: https://admin:pw@db.example.org/x", "url: https://***@db.example.org/x")]
    public void Details_are_masked_whatever_the_writer_passed(string details, string expected) =>
        Assert.Equal(expected, AuditChanges.MaskDetails(details));

    [Fact]
    public async Task The_ambient_actor_fills_what_the_writer_left_empty()
    {
        var system = await AuditContext.CompleteAsync(new AuditEvent { Action = "maintenance.retention-completed" });
        Assert.Equal(("system", "system", null), (system.Actor, system.Channel, system.ActorId));

        using (AuditContext.Begin(new AuditActor(AuditChannels.Api, "Alice", "u-1", "apikey:42", "192.0.2.1")))
        {
            var filled = await AuditContext.CompleteAsync(new AuditEvent { Action = "project.updated" });
            Assert.Equal(("Alice", "u-1", "api", "apikey:42", "192.0.2.1"), (filled.Actor, filled.ActorId, filled.Channel, filled.Credential, filled.IpAddress));
            // An explicit actor that is the caller gets the caller's id; another one keeps its own identity.
            Assert.Equal("u-1", (await AuditContext.CompleteAsync(new AuditEvent { Actor = "Alice", Action = "x.y" })).ActorId);
            Assert.Null((await AuditContext.CompleteAsync(new AuditEvent { Actor = "bob", Action = "login.failed" })).ActorId);
            // The system as the writer's actor keeps the system channel.
            Assert.Equal("system", (await AuditContext.CompleteAsync(new AuditEvent { Actor = "system", Action = "chat.model-unloaded" })).Channel);
        }
        Assert.Null(await AuditContext.CurrentAsync());

        using (AuditContext.Begin(AuditActor.Cli("operator")))
            Assert.Equal(("cli:operator", "cli"), ((await AuditContext.CompleteAsync(new AuditEvent { Action = "backup.created" })).Actor,
                (await AuditContext.CompleteAsync(new AuditEvent())).Channel));
    }

    /// <summary>
    /// The automatic unloads of local embedding models (idle time, GPU memory for a chat model) are catalogued and stay the system's even when
    /// a user's request caused them (a chat model loading for an answer); the idle time's change has its own action.
    /// </summary>
    [Fact]
    public async Task Automatic_unloads_of_embedding_models_are_catalogued_and_written_as_the_system()
    {
        Assert.NotNull(AuditActions.Find("embedding-hardware.idle-unload-changed"));
        Assert.Contains("idle time", AuditActions.Find("embedding-profile.model-unloaded")!.Description, StringComparison.Ordinal);
        Assert.Contains("chat model", AuditActions.Find("embedding-profile.model-unloaded")!.Description, StringComparison.Ordinal);
        using (AuditContext.Begin(new AuditActor(AuditChannels.Ui, "Alice", "u-1")))
        {
            var entry = await AuditContext.CompleteAsync(new AuditEvent
            {
                Actor = "system", Channel = AuditChannels.System, Action = "embedding-profile.model-unloaded", Details = "e5: loaded, CPU → not loaded; reason: idle (15 min without use)",
            });
            Assert.Equal(("system", "system", null), (entry.Actor, entry.Channel, entry.ActorId));
        }
    }

    [Fact]
    public async Task Trackers_count_the_events_of_their_flow_and_the_actor_is_resolved_lazily()
    {
        var resolved = 0;
        using (AuditContext.Begin(() => { resolved++; return Task.FromResult(new AuditActor(AuditChannels.Ui, "Carol")); }))
        {
            using var outer = AuditContext.Track();
            Assert.Equal(0, resolved);
            using (var inner = AuditContext.Track())
            {
                AuditContext.NotifyWritten();
                await Task.Yield();
                AuditContext.NotifyWritten();
                Assert.Equal(2, inner.Written);
            }
            Assert.Equal(2, outer.Written);
            Assert.Equal("Carol", (await AuditContext.CompleteAsync(new AuditEvent())).Actor);
            Assert.Equal("Carol", (await AuditContext.CompleteAsync(new AuditEvent())).Actor);
            Assert.Equal(1, resolved);
        }
    }

    [Fact]
    public void The_catalog_finds_renamed_actions_and_lists_areas()
    {
        Assert.Equal("login.signed-out", AuditActions.Find("logout")!.Name);
        Assert.Equal(["chat.gpu-retried", "chat.gpu-retry"], AuditActions.StoredNames("chat.gpu-retried"));
        Assert.Contains("chat", AuditActions.Areas);
        Assert.True(AuditActions.Find("audit.exported")!.Read);
        Assert.False(AuditActions.IsWellFormed("Logout"));
        Assert.False(AuditActions.IsWellFormed("a.b.c.d"));
    }
}
