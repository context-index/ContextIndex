// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>Chat settings in <c>ci_settings</c> (key <c>chat</c>), cached for a few seconds; changes are audited.</summary>
public sealed class ChatSettingsStore(IServiceScopeFactory scopeFactory) : IChatSettingsStore
{
    public const string Key = "chat";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    /// <summary>One write at a time (a save of the whole document or <see cref="UpdateAsync"/>): a read-modify-write never loses a concurrent change.</summary>
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private ChatSettings? cached;
    private DateTimeOffset cachedAt;
    /// <summary>Incremented by every save: a read that raced with a save does not cache the older value.</summary>
    private long version;

    public event Action<ChatSettings>? Changed;

    public async Task<ChatSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } current && DateTimeOffset.UtcNow - cachedAt < TimeSpan.FromSeconds(10)) return current;
        await gate.WaitAsync(cancellationToken);
        try
        {
            var before = Interlocked.Read(ref version);
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            var read = Read(row?.Value);
            if (Interlocked.Read(ref version) != before) return cached ?? read;
            cached = read;
            cachedAt = DateTimeOffset.UtcNow;
            return read;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(ChatSettings settings, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await SaveLockedAsync(settings, actor, actorId, cancellationToken);
        }
        finally
        {
            writeGate.Release();
        }
    }

    /// <summary>
    /// Changes the stored settings atomically: <paramref name="change"/> receives the settings as stored now (read again from the database,
    /// never the cache), and its result is validated, stored and audited before any other save may run. A save of the whole document and a
    /// focused change (one model's device) therefore never lose each other's values. <paramref name="change"/> may throw to refuse the change.
    /// </summary>
    /// <returns>The settings before and after the change.</returns>
    public async Task<(ChatSettings Previous, ChatSettings Saved)> UpdateAsync(Func<ChatSettings, ChatSettings> change, string actor, string? actorId,
        CancellationToken cancellationToken = default)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            ChatSettings previous;
            using (var scope = scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
                previous = Read((await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken))?.Value);
            }
            var saved = await SaveLockedAsync(change(previous), actor, actorId, cancellationToken);
            return (previous, saved);
        }
        finally
        {
            writeGate.Release();
        }
    }

    private async Task<ChatSettings> SaveLockedAsync(ChatSettings settings, string actor, string? actorId, CancellationToken cancellationToken)
    {
        settings.Validate();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = Read(row?.Value);
        // The consent is recorded when remote endpoints are switched on and cleared when they are switched off.
        if (settings.AllowRemoteEndpoints && !previous.AllowRemoteEndpoints)
            settings = settings with { RemoteEndpointsConsentBy = actor, RemoteEndpointsConsentAt = DateTimeOffset.UtcNow };
        else if (!settings.AllowRemoteEndpoints) settings = settings with { RemoteEndpointsConsentBy = null, RemoteEndpointsConsentAt = null };
        else settings = settings with { RemoteEndpointsConsentBy = previous.RemoteEndpointsConsentBy, RemoteEndpointsConsentAt = previous.RemoteEndpointsConsentAt };
        // Likewise the consent that text and API key travel unencrypted to endpoints in the private network.
        var privateHttpConsented = settings.AllowPrivateNetworkHttp && !previous.AllowPrivateNetworkHttp;
        if (privateHttpConsented) settings = settings with { PrivateNetworkHttpConsentBy = actor, PrivateNetworkHttpConsentAt = DateTimeOffset.UtcNow };
        else if (!settings.AllowPrivateNetworkHttp) settings = settings with { PrivateNetworkHttpConsentBy = null, PrivateNetworkHttpConsentAt = null };
        else settings = settings with { PrivateNetworkHttpConsentBy = previous.PrivateNetworkHttpConsentBy, PrivateNetworkHttpConsentAt = previous.PrivateNetworkHttpConsentAt };
        // Likewise the consent that questions are sent to the web search provider.
        var webConsented = settings.WebSearch.Enabled && !previous.WebSearch.Enabled;
        settings = settings with
        {
            WebSearch = webConsented ? settings.WebSearch with { ConsentBy = actor, ConsentAt = DateTimeOffset.UtcNow }
                : !settings.WebSearch.Enabled ? settings.WebSearch with { ConsentBy = null, ConsentAt = null }
                : settings.WebSearch with { ConsentBy = previous.WebSearch.ConsentBy, ConsentAt = previous.WebSearch.ConsentAt },
        };
        // What is saved is what the administrator chose: a later read must not upgrade it again (a 90-day retention chosen now stays).
        settings = settings with { DefaultsRevision = ChatSettings.CurrentDefaultsRevision };
        var json = JsonSerializer.Serialize(settings, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        Interlocked.Increment(ref version);
        cached = settings;
        cachedAt = DateTimeOffset.UtcNow;
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
        {
            var changes = Describe(previous, settings);
            if (changes.Length > 0)
                await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = "chat.settings-changed", Target = "chat", Details = Truncate(changes) },
                    cancellationToken);
            if (settings.AllowRemoteEndpoints && !previous.AllowRemoteEndpoints)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "chat.remote-endpoints-consented", Target = "chat",
                    Details = "Consented that questions and retrieved source excerpts may be sent to model endpoints on other machines.",
                }, cancellationToken);
            if (privateHttpConsented)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "chat.private-network-http-consented", Target = "chat",
                    Details = "Consented that questions, retrieved source excerpts and the API key may travel unencrypted (plain HTTP) to model endpoints " +
                              "in the private network.",
                }, cancellationToken);
            if (webConsented)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "chat.web-search-consented", Target = "chat",
                    Details = $"Consented that the questions of users who switch on web search are sent to {settings.WebSearch.Provider} ({settings.WebSearch.Endpoint}).",
                }, cancellationToken);
        }
        Changed?.Invoke(settings);
        return settings;
    }

    /// <summary>Discards the cache (tests, external changes).</summary>
    public void Invalidate() => cached = null;

    /// <summary>The stored settings with the defaults changed since they were saved (<see cref="ChatSettings.UpgradeDefaults"/>).</summary>
    internal static ChatSettings Read(string? json) => ReadStored(json).UpgradeDefaults();

    private static ChatSettings ReadStored(string? json)
    {
        if (string.IsNullOrEmpty(json)) return new ChatSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<ChatSettings>(json, Json) ?? new ChatSettings();
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("runtime", out _) ? settings : Upgrade(settings, document.RootElement);
        }
        // Unreadable: an administrator saved something that cannot be read now, so the chat stays off until it is saved again.
        catch (JsonException) { return new ChatSettings { Enabled = false }; }
    }

    /// <summary>
    /// Settings saved before the per-model runtime: <c>idleUnloadMinutes</c> becomes energy saving (0: off), and the old default of one generation
    /// for the whole server (one model at a time) becomes the new default of four (one per model unless configured otherwise).
    /// </summary>
    private static ChatSettings Upgrade(ChatSettings settings, JsonElement root)
    {
        var idle = root.TryGetProperty("idleUnloadMinutes", out var value) && value.TryGetInt32(out var minutes) ? minutes : 30;
        return settings with
        {
            MaxConcurrentGenerations = settings.MaxConcurrentGenerations <= 1 ? new ChatSettings().MaxConcurrentGenerations : settings.MaxConcurrentGenerations,
            Runtime = settings.Runtime with { EnergySaving = idle > 0, IdleUnloadMinutes = idle > 0 ? Math.Min(idle, 10080) : 30 },
        };
    }

    /// <summary>"name: old -> new" for every changed top-level value (the settings contain no secrets).</summary>
    internal static string Describe(ChatSettings before, ChatSettings after)
    {
        var a = JsonSerializer.SerializeToElement(before, Json);
        var b = JsonSerializer.SerializeToElement(after, Json);
        var changes = new List<string>();
        foreach (var property in b.EnumerateObject())
        {
            if (property.Name.StartsWith("remoteEndpointsConsent", StringComparison.Ordinal) || property.Name.StartsWith("privateNetworkHttpConsent", StringComparison.Ordinal)
                || property.Name == "defaults") continue;
            if (property.Name is "webSearch" or "runtime")
            {
                // Nested: every changed value except the consent fields.
                var oldNested = a.TryGetProperty(property.Name, out var w) ? w : default;
                foreach (var item in property.Value.EnumerateObject())
                {
                    if (item.Name.StartsWith("consent", StringComparison.Ordinal)) continue;
                    var was = oldNested.ValueKind == JsonValueKind.Object && oldNested.TryGetProperty(item.Name, out var v) ? v.GetRawText() : "null";
                    if (was != item.Value.GetRawText()) changes.Add($"{property.Name}.{item.Name}: {was} -> {item.Value.GetRawText()}");
                }
                continue;
            }
            var old = a.TryGetProperty(property.Name, out var value) ? value.GetRawText() : "null";
            var current = property.Value.GetRawText();
            if (old != current) changes.Add($"{property.Name}: {old} -> {current}");
        }
        return string.Join("; ", changes);
    }

    private static string Truncate(string text) => text.Length <= 1900 ? text : text[..1900] + "...";
}

/// <summary>Chat secrets in <c>ci_settings</c> (keys <c>chat.secret.*</c>), encrypted with the installation's Data Protection key ring.</summary>
public sealed class ChatSecretStore(IServiceScopeFactory scopeFactory, DataPaths paths, ContextIndexOptions options) : IChatSecretStore
{
    private const string Purpose = "ContextIndex.Chat.Secrets.v1";
    private const string Prefix = "chat.secret.";
    private readonly Lazy<IDataProtector> protector = new(() => DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose));

    public async Task<string?> GetAsync(string name, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Prefix + name, cancellationToken);
        if (row is null || row.Value.Length == 0) return null;
        try { return protector.Value.Unprotect(row.Value); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    public async Task<bool> HasAsync(string name, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        return await db.Settings.AsNoTracking().AnyAsync(s => s.Key == Prefix + name && s.Value != "", cancellationToken);
    }

    public async Task SetAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        if (name is not (ChatSecrets.HuggingFaceToken or ChatSecrets.OpenAiApiKey)) throw new ArgumentException("Unknown secret.");
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (value is not null && (value.Length > 512 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
            throw new ArgumentException(ServiceMessages.ChatHfTokenInvalid);
        if (value is not null && name == ChatSecrets.HuggingFaceToken && !value.StartsWith("hf_", StringComparison.Ordinal))
            throw new ArgumentException(ServiceMessages.ChatHfTokenInvalid);
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Prefix + name, cancellationToken);
        if (value is null)
        {
            if (row is not null) db.Settings.Remove(row);
        }
        else if (row is null) db.Settings.Add(new SettingEntry { Key = Prefix + name, Value = protector.Value.Protect(value), UpdatedBy = actor });
        else
        {
            row.Value = protector.Value.Protect(value);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = value is null ? "chat.secret-removed" : "chat.secret-stored", Target = name,
                Details = value is null ? "removed" : "stored (encrypted; the value is not logged)",
            }, cancellationToken);
    }
}
