// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The stored client agent policy (settings key <see cref="SettingsKey"/>, JSON in the management database) with a short in-memory cache.
/// Every change path (the administration page, the HTTP API, the CLI) saves through <see cref="SaveAsync"/>, which validates, audits
/// <c>agent.policy-changed</c> with the old and new values, counts the switch on or off and publishes <c>SettingsChanged("client-agents")</c>.
/// Absent or unreadable: the defaults, with the feature off.
/// </summary>
public sealed class ClientAgentPolicyService(IServiceScopeFactory scopes, TimeProvider time) : IDomainEventHandler<SettingsChanged>
{
    /// <summary>The settings key, also the section of the <see cref="SettingsChanged"/> event.</summary>
    public const string SettingsKey = "client-agents";

    /// <summary>The audit action of a change.</summary>
    public const string ChangedAction = "agent.policy-changed";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    private ClientAgentPolicy? cached;
    private DateTimeOffset cachedAt;

    /// <summary>
    /// Raised after the policy changed (saved here, or changed elsewhere and announced with <see cref="SettingsChanged"/>): the navigation shows or
    /// hides the client agent pages.
    /// </summary>
    public event Action? Changed;

    /// <summary>Forgets the cached policy: the next read comes from the database.</summary>
    public void Invalidate() => cached = null;

    public async Task<ClientAgentPolicy> GetAsync(CancellationToken cancellationToken = default)
    {
        var current = cached;
        if (current is not null && time.GetUtcNow() - cachedAt < CacheDuration) return current;
        using var scope = scopes.CreateScope();
        var policy = await ReadAsync(scope.ServiceProvider.GetRequiredService<IClientSyncDb>(), cancellationToken);
        cached = policy;
        cachedAt = time.GetUtcNow();
        return policy;
    }

    /// <summary>
    /// Validates and stores <paramref name="policy"/> (throws <see cref="ValidationException"/> keyed by the field to change). Audited with the
    /// changed values; a save that changes nothing writes no audit entry. Returns the stored policy.
    /// </summary>
    public async Task<ClientAgentPolicy> SaveAsync(ClientAgentPolicy policy, string? actor, string? actorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policy = Normalize(policy);
        if (ClientAgentPolicyValidation.ValidateFields(policy) is { Count: > 0 } errors) throw new ValidationException(errors);
        await gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SettingsKey, cancellationToken);
            var previous = Parse(row?.Value);
            var now = time.GetUtcNow();
            var changes = AuditChanges.DescribeJson(Comparable(previous), Comparable(policy));
            if (changes is null) return previous;
            var stored = policy with { ChangedAt = now, ChangedBy = actor };
            var json = JsonSerializer.Serialize(stored, Json);
            if (row is null) db.Settings.Add(new SettingEntry { Key = SettingsKey, Value = json, UpdatedAt = now, UpdatedBy = actor });
            else
            {
                row.Value = json;
                row.UpdatedAt = now;
                row.UpdatedBy = actor;
            }
            await db.SaveChangesAsync(cancellationToken);
            cached = stored;
            cachedAt = now;
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor ?? "", ActorId = actorId, Action = ChangedAction, Target = SettingsKey, Details = changes,
                }, cancellationToken);
            if (previous.Enabled != stored.Enabled)
                scope.ServiceProvider.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature,
                    stored.Enabled ? ClientAgentUsage.PolicyEnabled : ClientAgentUsage.PolicyDisabled);
            if (scope.ServiceProvider.GetService<IDomainEventPublisher>() is { } publisher)
                await publisher.PublishAsync(new SettingsChanged(SettingsKey), cancellationToken);
            Changed?.Invoke();
            return stored;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Another process (or another path in this one) changed the policy: read it again.</summary>
    public Task HandleAsync(SettingsChanged domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.Section != SettingsKey) return Task.CompletedTask;
        Invalidate();
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>The stored policy read with the caller's own database context (defaults when none is stored or it cannot be read).</summary>
    public static async Task<ClientAgentPolicy> ReadAsync(IClientSyncDb db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SettingsKey, cancellationToken);
        return Parse(row?.Value);
    }

    internal static ClientAgentPolicy Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ClientAgentPolicy();
        try
        {
            return Normalize(JsonSerializer.Deserialize<ClientAgentPolicy>(json, Json) ?? new ClientAgentPolicy());
        }
        catch (JsonException)
        {
            return new ClientAgentPolicy();
        }
    }

    /// <summary>Lists that are missing in a request or a stored document are empty, a missing indexing block has its defaults; entries are trimmed.</summary>
    private static ClientAgentPolicy Normalize(ClientAgentPolicy policy) => policy with
    {
        AllowedRoles = Trim(policy.AllowedRoles),
        AllowedGroups = Trim(policy.AllowedGroups),
        AllowedUsers = Trim(policy.AllowedUsers),
        GroupQuotaBytes = Trim(policy.GroupQuotaBytes),
        ExtraExcludePatterns = Trim(policy.ExtraExcludePatterns),
        PersonalIndexing = policy.PersonalIndexing ?? new ClientAgentPersonalIndexing(),
        MinimumAgentVersion = string.IsNullOrWhiteSpace(policy.MinimumAgentVersion) ? null : policy.MinimumAgentVersion.Trim(),
    };

    private static IReadOnlyList<string> Trim(IReadOnlyList<string>? values) => values is null ? [] : values.Select(v => v?.Trim() ?? "").ToList();

    private static Dictionary<string, long> Trim(IReadOnlyDictionary<string, long>? quotas)
    {
        var trimmed = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (group, bytes) in quotas ?? new Dictionary<string, long>()) trimmed[group.Trim()] = bytes;
        return trimmed;
    }

    /// <summary>The policy as JSON without the bookkeeping (who changed it when), for the audit description of a change.</summary>
    private static string Comparable(ClientAgentPolicy policy) => JsonSerializer.Serialize(policy with { ChangedAt = null, ChangedBy = null }, Json);
}
