using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Monitoring.Observability;

/// <summary>Encrypts the OTLP headers (API keys) with the installation's Data Protection key ring.</summary>
public interface IObservabilitySecretProtector
{
    string Protect(string value);
    /// <summary>Null when the value cannot be decrypted (key ring changed).</summary>
    string? Unprotect(string protectedValue);
}

/// <summary>Thrown by <see cref="ObservabilitySettingsStore.SaveAsync"/> with field keys and English messages.</summary>
public sealed class ObservabilityValidationException(IReadOnlyDictionary<string, string> errors)
    : ArgumentException(string.Join(" ", errors.Values))
{
    public IReadOnlyDictionary<string, string> Errors { get; } = errors;
}

/// <summary>
/// Database-backed observability settings (row <c>observability</c>; the headers are a separate encrypted row). Cached in memory;
/// <see cref="Changed"/> is raised after every save so the export and the log store reconfigure at once.
/// </summary>
public sealed class ObservabilitySettingsStore(IServiceScopeFactory scopeFactory, ObservabilityConfiguration configuration, IObservabilitySecretProtector protector)
{
    public const string Key = "observability";
    public const string HeadersKey = "observability.secret.headers";
    private readonly SemaphoreSlim gate = new(1, 1);
    private ObservabilitySettings current = configuration.Defaults();
    private bool saved;
    private string? headers;
    private DateTimeOffset loadedAt = DateTimeOffset.MinValue;

    /// <summary>Raised (on the saving thread) after the settings or the headers changed.</summary>
    public event Action<ObservabilitySettings>? Changed;

    public ObservabilityConfiguration Configuration => configuration;

    /// <summary>The last loaded settings (the configured defaults before the first load); callers must not modify it.</summary>
    public ObservabilitySettings Snapshot => current;

    /// <summary>True when an administrator saved settings (otherwise the configuration applies).</summary>
    public bool SavedInDashboard => saved;

    public async Task<ObservabilitySettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(30)) return current.Clone();
        await LoadAsync(cancellationToken);
        return current.Clone();
    }

    /// <summary>Reloads from the database now (and raises <see cref="Changed"/> when another process changed the settings).</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        bool changed;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            var rows = await db.Settings.AsNoTracking().Where(s => s.Key == Key || s.Key == HeadersKey).ToListAsync(cancellationToken);
            var row = rows.FirstOrDefault(r => r.Key == Key);
            var next = row is null ? configuration.Defaults() : Parse(row.Value);
            var nextHeaders = rows.FirstOrDefault(r => r.Key == HeadersKey)?.Value;
            changed = loadedAt != DateTimeOffset.MinValue && (ObservabilitySettings.DescribeChanges(current, next) is not null || nextHeaders != headers);
            current = next;
            saved = row is not null;
            headers = string.IsNullOrEmpty(nextHeaders) ? null : nextHeaders;
            loadedAt = DateTimeOffset.UtcNow;
            TelemetryLabels.IncludeUserNames = current.IncludeUserNames;
        }
        finally
        {
            gate.Release();
        }
        if (changed) Changed?.Invoke(current);
    }

    /// <summary>The decrypted headers saved in the dashboard (empty when none or not decryptable).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> StoredHeaders()
    {
        if (headers is null) return [];
        var plain = protector.Unprotect(headers);
        return plain is null ? [] : OtlpHeaders.Parse(plain, out _);
    }

    /// <summary>
    /// Where the export sends to: the endpoint and protocol of the settings or else OTEL_EXPORTER_OTLP_ENDPOINT / _PROTOCOL; the headers
    /// saved in the dashboard or else OTEL_EXPORTER_OTLP_HEADERS. Null without an endpoint.
    /// </summary>
    public OtlpConnection? ResolveConnection(ObservabilitySettings settings)
    {
        var fromSettings = settings.Endpoint is not null;
        var endpoint = settings.Endpoint ?? configuration.OtlpEndpoint?.Trim();
        if (string.IsNullOrEmpty(endpoint) || ObservabilitySettings.EndpointError(endpoint) is not null) return null;
        var protocol = settings.Protocol ?? OtlpProtocols.Normalize(configuration.OtlpProtocol) ?? OtlpProtocols.Grpc;
        var stored = StoredHeaders();
        var list = stored.Count > 0 ? stored : OtlpHeaders.Parse(configuration.OtlpHeaders, out _);
        return new OtlpConnection(new Uri(endpoint), protocol, list, fromSettings ? OtlpConnection.FromSettings : OtlpConnection.FromEnvironment);
    }

    /// <summary>
    /// Validates and stores the settings. <paramref name="newHeaders"/>: null keeps the stored headers, an empty string removes them,
    /// any other text replaces them (encrypted; only their names are kept in the settings). Audited without header values.
    /// </summary>
    public async Task SaveAsync(ObservabilitySettings settings, string? newHeaders, string? actor, string? actorId, CancellationToken cancellationToken = default)
    {
        settings = settings.Clone();
        var errors = new Dictionary<string, string>(settings.Validate(), StringComparer.Ordinal);
        IReadOnlyList<KeyValuePair<string, string>>? parsed = null;
        if (!string.IsNullOrWhiteSpace(newHeaders))
        {
            parsed = OtlpHeaders.Parse(newHeaders, out var headerError);
            if (headerError is not null) errors["Headers"] = headerError;
        }
        if (errors.Count > 0) throw new ObservabilityValidationException(errors);

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
        var rows = await db.Settings.Where(s => s.Key == Key || s.Key == HeadersKey).ToListAsync(cancellationToken);
        var row = rows.FirstOrDefault(r => r.Key == Key);
        var headerRow = rows.FirstOrDefault(r => r.Key == HeadersKey);
        var previous = row is null ? configuration.Defaults() : Parse(row.Value);
        string? headerAction = null;
        if (parsed is not null)
        {
            var value = protector.Protect(OtlpHeaders.Format(parsed));
            if (headerRow is null) db.Settings.Add(new SettingEntry { Key = HeadersKey, Value = value, UpdatedBy = actor });
            else { headerRow.Value = value; headerRow.UpdatedAt = DateTimeOffset.UtcNow; headerRow.UpdatedBy = actor; }
            settings.HeaderNames = parsed.Select(h => h.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            headerAction = "observability.headers-stored";
        }
        else if (newHeaders is not null)
        {
            if (headerRow is not null) db.Settings.Remove(headerRow);
            settings.HeaderNames = [];
            headerAction = headerRow is null ? null : "observability.headers-removed";
        }
        else
        {
            settings.HeaderNames = previous.HeaderNames;
        }
        var json = JsonSerializer.Serialize(settings, ObservabilityJson.Options);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; row.UpdatedBy = actor; }
        await db.SaveChangesAsync(cancellationToken);

        await gate.WaitAsync(cancellationToken);
        try
        {
            current = settings.Clone();
            saved = true;
            if (parsed is not null) headers = (await db.Settings.AsNoTracking().FirstAsync(s => s.Key == HeadersKey, cancellationToken)).Value;
            else if (newHeaders is not null) headers = null;
            loadedAt = DateTimeOffset.UtcNow;
            TelemetryLabels.IncludeUserNames = current.IncludeUserNames;
        }
        finally
        {
            gate.Release();
        }
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
        {
            if (ObservabilitySettings.DescribeChanges(previous, settings) is { } changes)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor ?? "system", ActorId = actorId, Action = "observability.settings-updated", Target = Key,
                    Details = changes.Length > 2000 ? changes[..2000] : changes,
                }, cancellationToken);
            if (headerAction is not null)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor ?? "system", ActorId = actorId, Action = headerAction, Target = HeadersKey,
                    Details = settings.HeaderNames.Count == 0 ? null : "Header names: " + string.Join(", ", settings.HeaderNames),
                }, cancellationToken);
        }
        Changed?.Invoke(current);
    }

    internal static ObservabilitySettings Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ObservabilitySettings();
        try
        {
            var settings = JsonSerializer.Deserialize<ObservabilitySettings>(json, ObservabilityJson.Options) ?? new ObservabilitySettings();
            settings.Metrics = new Dictionary<string, bool>(settings.Metrics ?? [], StringComparer.Ordinal);
            settings.HeaderNames ??= [];
            settings.LocalLogs ??= new LocalLogSettings();
            return settings;
        }
        catch (JsonException)
        {
            return new ObservabilitySettings();
        }
    }
}
