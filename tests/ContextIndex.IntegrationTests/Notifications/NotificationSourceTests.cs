// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Infrastructure.Notifications;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>Where events come from: security audit events and the AI model notifications for the model runtime.</summary>
public sealed class NotificationSourceTests
{
    private sealed class Capture : INotificationPublisher
    {
        public List<NotificationEvent> Events { get; } = [];

        public Task PublishAsync(NotificationEvent notification, CancellationToken cancellationToken = default)
        {
            Events.Add(notification);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Security_audit_events_become_notifications_without_audit_details()
    {
        var lockout = NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "alice", ActorId = "u1", Action = "login.locked-out", Success = false, Details = "secret details" })!;
        Assert.Equal(NotificationEventTypes.SignInLockout, lockout.Type);
        Assert.Equal(NotificationSeverity.Warning, lockout.Severity);
        Assert.Equal("u1", lockout.UserId);
        Assert.Equal(["alice"], lockout.Arguments);

        var key = NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "bob", ActorId = "u2", Action = "apikey.created", Target = "cix_ab12 (ci)", Details = "projects: shop" })!;
        Assert.Equal(NotificationEventTypes.ApiKeyCreated, key.Type);
        Assert.Equal("u2", key.UserId);
        Assert.DoesNotContain("shop", key.Body, StringComparison.Ordinal);

        var rotated = NotifyingAuditLog.ToNotification(new AuditEvent
        {
            Actor = "bob", ActorId = "u2", Action = "apikey.rotated", Target = "cix_cd34 (ci)", Details = "old key id: 1; new key id: 2 (cix_cd34)",
        })!;
        Assert.Equal(NotificationEventTypes.ApiKeyRotated, rotated.Type);
        Assert.Equal("u2", rotated.UserId);
        Assert.DoesNotContain("key id", rotated.Body, StringComparison.Ordinal);

        var change = NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "admin", Action = "user.updated", Target = "carol", Details = "enabled=False; role=Reader" })!;
        Assert.Equal(NotificationEventTypes.AdminChange, change.Type);
        Assert.Equal(["user.updated", "admin", "carol"], change.Arguments);
        Assert.DoesNotContain("role=", change.Body, StringComparison.Ordinal);

        var storage = NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "admin", Action = "project.storage.change-failed", Target = "shop", Success = false })!;
        Assert.Equal(NotificationEventTypes.StorageChangeFailed, storage.Type);
        Assert.Equal("shop", storage.ProjectId);

        Assert.Null(NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "alice", Action = "login.succeeded" }));
        Assert.Null(NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "admin", Action = "user.updated", Success = false }));
        // A failed attempt (the endpoint's own audited-action wrapper, recorded even when the service call threw) never notifies: it
        // would otherwise tell the owner a key was created/rotated when nothing actually happened.
        Assert.Null(NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "bob", ActorId = "u2", Action = "apikey.created", Target = "cix_ab12 (ci)", Success = false }));
        Assert.Null(NotifyingAuditLog.ToNotification(new AuditEvent { Actor = "bob", ActorId = "u2", Action = "apikey.rotated", Target = "cix_cd34 (ci)", Success = false }));
        // Every mapped type exists in the catalog.
        foreach (var type in new[] { lockout, key, rotated, change, storage }.Select(e => e.Type)) Assert.NotNull(NotificationCatalog.Find(type));
    }

    [Fact]
    public async Task Ai_model_notifications_build_catalog_events_with_short_safe_texts()
    {
        var capture = new Capture();
        IAiModelNotifications models = new AiModelNotifications(capture);
        await models.ModelLoadedAsync("qwen3-4b-q4km", "Vulkan: NVIDIA RTX 4060", TestContext.Current.CancellationToken);
        await models.ModelUnloadedAsync("qwen3-4b-q4km", "Replaced by gemma-3-4b", TestContext.Current.CancellationToken);
        await models.ModelLoadFailedAsync("qwen3-4b-q4km", "unsupported architecture\nline two", TestContext.Current.CancellationToken);
        await models.OutOfMemoryAsync("qwen3-8b-q4km", "CUDA0", 6_442_450_944, 4_294_967_296, TestContext.Current.CancellationToken);
        await models.EnergySaveUnloadAsync("qwen3-4b-q4km", TimeSpan.FromMinutes(15), TestContext.Current.CancellationToken);
        await models.DownloadFinishedAsync("qwen3-4b-q4km", 2_497_280_256, "u1", TestContext.Current.CancellationToken);
        await models.DownloadFailedAsync("qwen3-4b-q4km", new string('x', 500), "u1", TestContext.Current.CancellationToken);
        Assert.Equal(
        [
            NotificationEventTypes.AiModelLoaded, NotificationEventTypes.AiModelUnloaded, NotificationEventTypes.AiModelLoadFailed, NotificationEventTypes.AiModelOutOfMemory,
            NotificationEventTypes.AiModelEnergySaveUnload, NotificationEventTypes.AiModelDownloadFinished, NotificationEventTypes.AiModelDownloadFailed,
        ], capture.Events.Select(e => e.Type));
        Assert.All(capture.Events, e =>
        {
            Assert.NotNull(NotificationCatalog.Find(e.Type));
            Assert.Equal("/admin/ai-models", e.Link);
            Assert.DoesNotContain('\n', e.Body);
            Assert.True(e.Body.Length <= 200, e.Body);
        });
        Assert.Equal(NotificationSeverity.Critical, capture.Events[3].Severity);
        Assert.Equal("6 GB needed, 4 GB free", capture.Events[3].Arguments[2]);
        Assert.Equal("15", capture.Events[4].Arguments[1]);
        Assert.Equal("u1", capture.Events[5].UserId);
    }

    /// <summary>
    /// Regression: the downloads of embedding models (built-in catalog and Hugging Face) linked to the chat models (/admin/ai-models); they
    /// link to the embedding models (/admin/models) - the in-app link and the one e-mail, Telegram and webhooks carry (the event's link).
    /// </summary>
    [Fact]
    public async Task Embedding_model_downloads_link_to_the_embedding_models_page()
    {
        var capture = new Capture();
        IAiModelNotifications models = new AiModelNotifications(capture);
        await models.EmbeddingDownloadFinishedAsync("bge-m3", 2_270_000_000, "u1", TestContext.Current.CancellationToken);
        await models.EmbeddingDownloadFailedAsync("bge-m3", "checksum mismatch", "u1", TestContext.Current.CancellationToken);
        Assert.Equal([NotificationEventTypes.AiModelDownloadFinished, NotificationEventTypes.AiModelDownloadFailed], capture.Events.Select(e => e.Type));
        Assert.All(capture.Events, e => Assert.Equal("/admin/models", e.Link));
        Assert.Equal("Download of bge-m3 finished", capture.Events[0].Title);
        Assert.Equal("u1", capture.Events[1].UserId);

        // Chat model downloads keep their page.
        await models.DownloadFinishedAsync("qwen3-4b-q4km", 2_497_280_256, null, TestContext.Current.CancellationToken);
        Assert.Equal("/admin/ai-models", capture.Events[^1].Link);
    }
}
