// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Notifications;

/// <summary>Validation and storage of system and personal webhooks (URL and secrets encrypted, SSRF check on save).</summary>
public sealed class WebhookManager(INotificationsDb db, INotificationSecretProtector protector, NotificationSettingsStore settingsStore, IAuditLog audit)
{
    public static WebhookView ToView(NotificationWebhook w) => new()
    {
        Id = w.Id, Name = w.Name, Display = w.Display, Format = w.Format, SecretHeaderName = w.SecretHeaderName,
        HasSecretHeader = w.ProtectedSecretHeaderValue is not null, HasSigningKey = w.ProtectedSigningKey is not null,
        EventTypes = NotificationPublisher.ParseTypes(w.EventTypesJson).Order(StringComparer.Ordinal).ToList(), MinSeverity = w.MinSeverity, Language = w.Language,
        Enabled = w.Enabled, Personal = w.OwnerUserId is not null, CreatedAt = w.CreatedAt, LastSuccessAt = w.LastSuccessAt, LastFailureAt = w.LastFailureAt,
        LastError = w.LastError,
    };

    /// <summary>Creates (<paramref name="id"/> null) or updates a webhook of <paramref name="ownerUserId"/> (null = system webhook).</summary>
    public async Task<NotificationWebhook> SaveAsync(AccessScope actor, Guid? id, string? ownerUserId, WebhookRequest request, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        NotificationWebhook? webhook = null;
        if (id is { } existingId)
        {
            webhook = await db.NotificationWebhooks.FirstOrDefaultAsync(w => w.Id == existingId && w.OwnerUserId == ownerUserId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.NtfWebhookNotFound);
        }
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var name = request.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 100 || name.Any(char.IsControl)) errors["name"] = [ServiceMessages.ApiKeyNameRequired];
        if (!WebhookFormats.IsValid(request.Format)) errors["format"] = [ServiceMessages.NtfWebhookFormatInvalid];
        if (!NotificationSeverities.IsValid(request.MinSeverity)) errors["minSeverity"] = [ServiceMessages.NtfSeverityInvalid];
        if (string.IsNullOrWhiteSpace(request.Language) || request.Language.Length > 8 || !request.Language.All(c => char.IsAsciiLetter(c) || c == '-'))
            errors["language"] = [ServiceMessages.Format(ServiceMessages.NtfLanguageInvalid, request.Language ?? "")];
        var headerName = string.IsNullOrWhiteSpace(request.SecretHeaderName) ? null : request.SecretHeaderName.Trim();
        if (headerName is not null && !WebhookSignature.IsValidHeaderName(headerName)) errors["secretHeaderName"] = [ServiceMessages.NtfHeaderNameInvalid];
        if (request.SecretHeaderValue is { Length: > 512 } || request.SigningKey is { Length: > 512 }) errors["secret"] = [ServiceMessages.NtfSecretTooLong];
        if (request.SecretHeaderValue is { } headerValue && headerValue.Any(c => char.IsControl(c))) errors["secretHeaderValue"] = [ServiceMessages.NtfHeaderValueInvalid];
        var types = (request.EventTypes ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (types.FirstOrDefault(t => NotificationCatalog.Find(t) is null && !NotificationCatalog.IsPluginType(t)) is { } unknown) errors["eventTypes"] = [ServiceMessages.Format(ServiceMessages.NtfUnknownType, unknown)];
        Uri? uri = null;
        if (request.Url is not null || webhook is null)
        {
            var guard = WebhookTargetGuard.For(settings.Webhooks, personal: ownerUserId is not null);
            if (guard.CheckUrl(request.Url, out uri) is { } invalid) errors["url"] = [invalid];
            else if (await guard.CheckTargetAsync(uri!, cancellationToken) is { } blocked) errors["url"] = [blocked];
        }
        if (errors.Count > 0) throw new ValidationException(errors);

        var before = webhook is null ? null : WebhookAuditState(webhook);
        var created = webhook is null;
        webhook ??= new NotificationWebhook { OwnerUserId = ownerUserId, CreatedBy = actor.DisplayName };
        webhook.Name = name;
        if (uri is not null)
        {
            webhook.ProtectedUrl = protector.Protect(uri.AbsoluteUri);
            webhook.Display = WebhookTargetGuard.Display(uri);
        }
        webhook.Format = request.Format;
        webhook.SecretHeaderName = headerName;
        if (headerName is null) webhook.ProtectedSecretHeaderValue = null;
        else if (request.SecretHeaderValue is { } value) webhook.ProtectedSecretHeaderValue = value.Length == 0 ? null : protector.Protect(value);
        if (request.SigningKey is { } key) webhook.ProtectedSigningKey = key.Length == 0 ? null : protector.Protect(key);
        webhook.EventTypesJson = JsonSerializer.Serialize(ownerUserId is null ? types : []);
        webhook.MinSeverity = request.MinSeverity;
        webhook.Language = request.Language!.ToLowerInvariant();
        webhook.Enabled = request.Enabled;
        webhook.UpdatedAt = DateTimeOffset.UtcNow;
        if (created) db.NotificationWebhooks.Add(webhook);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor.DisplayName, ActorId = actor.UserId, Action = created ? "notifications.webhook-created" : "notifications.webhook-updated",
            Target = $"{webhook.Name} ({webhook.Display})", Details = (ownerUserId is null ? "system webhook" : "personal webhook") + "; " +
                (before is null ? AuditChanges.Values(WebhookAuditState(webhook)) : AuditChanges.Describe(before.Zip(WebhookAuditState(webhook), (b, a) => (b.Name, b.Value, a.Value)).ToArray()) ?? "no changes"),
        }, cancellationToken);
        return webhook;
    }

    /// <summary>The audited fields of a webhook: the URL only as its display (host), secrets only whether they are set.</summary>
    private static (string Name, object? Value)[] WebhookAuditState(NotificationWebhook w) =>
    [
        ("Name", w.Name), ("Target", w.Display), ("Format", w.Format), ("SecretHeaderName", w.SecretHeaderName),
        ("SecretHeaderValue", w.ProtectedSecretHeaderValue is null ? null : AuditChanges.Masked + "#" + w.ProtectedSecretHeaderValue.GetHashCode(StringComparison.Ordinal)),
        ("SigningKey", w.ProtectedSigningKey is null ? null : AuditChanges.Masked + "#" + w.ProtectedSigningKey.GetHashCode(StringComparison.Ordinal)),
        ("EventTypes", w.EventTypesJson), ("MinSeverity", w.MinSeverity), ("Language", w.Language), ("Enabled", w.Enabled),
    ];

    public async Task DeleteAsync(AccessScope actor, Guid id, string? ownerUserId, CancellationToken cancellationToken)
    {
        var webhook = await db.NotificationWebhooks.FirstOrDefaultAsync(w => w.Id == id && w.OwnerUserId == ownerUserId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.NtfWebhookNotFound);
        db.NotificationWebhooks.Remove(webhook);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = actor.DisplayName, ActorId = actor.UserId, Action = "notifications.webhook-deleted", Target = $"{webhook.Name} ({webhook.Display})",
            Details = ownerUserId is null ? "system webhook" : "personal webhook",
        }, cancellationToken);
    }
}
