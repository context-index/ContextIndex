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
    private ChatSettings? cached;
    private DateTimeOffset cachedAt;

    public event Action<ChatSettings>? Changed;

    public async Task<ChatSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } current && DateTimeOffset.UtcNow - cachedAt < TimeSpan.FromSeconds(10)) return current;
        await gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            cached = Read(row?.Value);
            cachedAt = DateTimeOffset.UtcNow;
            return cached;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(ChatSettings settings, string actor, string? actorId, CancellationToken cancellationToken = default)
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
        // Likewise the consent that questions are sent to the web search provider.
        var webConsented = settings.WebSearch.Enabled && !previous.WebSearch.Enabled;
        settings = settings with
        {
            WebSearch = webConsented ? settings.WebSearch with { ConsentBy = actor, ConsentAt = DateTimeOffset.UtcNow }
                : !settings.WebSearch.Enabled ? settings.WebSearch with { ConsentBy = null, ConsentAt = null }
                : settings.WebSearch with { ConsentBy = previous.WebSearch.ConsentBy, ConsentAt = previous.WebSearch.ConsentAt },
        };
        var json = JsonSerializer.Serialize(settings, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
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
                    Actor = actor, ActorId = actorId, Action = "chat.remote-endpoints-consent", Target = "chat",
                    Details = "Consented that questions and retrieved source excerpts may be sent to model endpoints on other machines.",
                }, cancellationToken);
            if (webConsented)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor, ActorId = actorId, Action = "chat.web-search-consent", Target = "chat",
                    Details = $"Consented that the questions of users who switch on web search are sent to {settings.WebSearch.Provider} ({settings.WebSearch.Endpoint}).",
                }, cancellationToken);
        }
        Changed?.Invoke(settings);
    }

    /// <summary>Discards the cache (tests, external changes).</summary>
    public void Invalidate() => cached = null;

    internal static ChatSettings Read(string? json)
    {
        if (string.IsNullOrEmpty(json)) return new ChatSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<ChatSettings>(json, Json) ?? new ChatSettings();
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("runtime", out _) ? settings : Upgrade(settings, document.RootElement);
        }
        catch (JsonException) { return new ChatSettings(); }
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
            if (property.Name.StartsWith("remoteEndpointsConsent", StringComparison.Ordinal) || property.Name == "defaults") continue;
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
