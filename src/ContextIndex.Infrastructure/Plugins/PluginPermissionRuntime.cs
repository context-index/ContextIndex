// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>The summary of a plugin's permissions (<see cref="PluginPermissionEvaluation.Summary"/>).</summary>
public static class PluginPermissionSummaries
{
    /// <summary>The manifest declares no permissions.</summary>
    public const string None = "none";
    /// <summary>Every declared permission is granted.</summary>
    public const string Granted = "granted";
    /// <summary>Every required permission is granted; an optional one is denied or pending: the plugin runs limited.</summary>
    public const string Limited = "limited";
    /// <summary>A required permission is not decided yet (new plugin, or an update asks for more): the plugin is not loaded.</summary>
    public const string Pending = "pending";
    /// <summary>A required permission is denied: the plugin stays disabled.</summary>
    public const string Denied = "denied";
}

/// <summary>A stored decision as the runtime uses it (<see cref="Scope"/>: scheme:port pairs of a host, or the address of an endpoint).</summary>
public sealed record PluginGrantRecord(bool Granted, string Scope);

/// <summary>The declared permissions of a manifest with the decisions that apply to them.</summary>
public sealed record PluginPermissionEvaluation(IReadOnlyList<PluginPermissionStatus> Items, string Summary)
{
    public static PluginPermissionEvaluation Empty { get; } = new([], PluginPermissionSummaries.None);

    /// <summary>True when the plugin may run (no required permission is pending or denied).</summary>
    public bool Loadable => Summary is PluginPermissionSummaries.None or PluginPermissionSummaries.Granted or PluginPermissionSummaries.Limited;

    public bool IsGranted(string permissionId) => Items.Any(i => i.Id == permissionId && i.IsGranted);

    /// <summary>The granted address of a network endpoint, or null.</summary>
    public string? EndpointAddress(string name) =>
        Items.FirstOrDefault(i => i.Id == PluginPermissionRules.EndpointId(name) && i.IsGranted)?.Address;
}

/// <summary>Applies stored decisions to declared permissions.</summary>
public static class PluginPermissionEvaluator
{
    /// <summary>
    /// A permission is granted when a stored grant covers what the manifest asks for now (a network host's scheme:port pairs; a network
    /// endpoint's address must still be allowed by its declared schemes and ports), denied when it was denied, and pending otherwise - also
    /// when it was granted for less than an update asks for.
    /// </summary>
    public static PluginPermissionEvaluation Evaluate(PluginPermissionDeclarations? declarations, IReadOnlyDictionary<string, PluginGrantRecord> grants)
    {
        var declared = PluginPermissionRules.Enumerate(declarations);
        if (declared.Count == 0) return PluginPermissionEvaluation.Empty;
        var endpoints = (declarations?.Network ?? []).Where(n => n.Endpoint is not null).ToDictionary(n => PluginPermissionRules.EndpointId(n.Endpoint!), StringComparer.Ordinal);
        var items = new List<PluginPermissionStatus>(declared.Count);
        foreach (var (id, kind, name, optional, scope) in declared)
        {
            var endpoint = endpoints.GetValueOrDefault(id);
            var covered = grants.TryGetValue(id, out var grant) && grant.Granted &&
                          (endpoint is null ? PluginPermissionRules.Covers(grant.Scope, scope) : PluginPermissionRules.EndpointAddressAllowed(endpoint, grant.Scope));
            var state = grant is null ? PluginPermissionStates.Pending
                : !grant.Granted ? PluginPermissionStates.Denied
                : covered ? PluginPermissionStates.Granted : PluginPermissionStates.Pending;
            items.Add(new PluginPermissionStatus(id, kind, name, optional, state, endpoint is not null && covered ? grant!.Scope : null));
        }
        var summary = items.Any(i => !i.Optional && i.State == PluginPermissionStates.Denied) ? PluginPermissionSummaries.Denied
            : items.Any(i => !i.Optional && i.State == PluginPermissionStates.Pending) ? PluginPermissionSummaries.Pending
            : items.Any(i => !i.IsGranted) ? PluginPermissionSummaries.Limited
            : PluginPermissionSummaries.Granted;
        return new PluginPermissionEvaluation(items, summary);
    }
}

/// <summary>
/// The permission decisions the runtime applies (all plugins), loaded at startup and after every change; refreshed from the database at most
/// every 30 seconds when a plugin uses a permission, so that a decision made on another server applies there too.
/// </summary>
public sealed class PluginPermissionGrantStore
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly IReadOnlyDictionary<string, PluginGrantRecord> Nothing = new Dictionary<string, PluginGrantRecord>(StringComparer.Ordinal);
    private volatile IReadOnlyDictionary<string, IReadOnlyDictionary<string, PluginGrantRecord>> byPlugin =
        new Dictionary<string, IReadOnlyDictionary<string, PluginGrantRecord>>(StringComparer.Ordinal);
    private long loadedAtTicks;
    private int refreshing;

    public IReadOnlyDictionary<string, PluginGrantRecord> For(string pluginId) => byPlugin.TryGetValue(pluginId, out var grants) ? grants : Nothing;

    public void Replace(IEnumerable<PluginPermissionGrant> grants, DateTimeOffset now)
    {
        byPlugin = grants.GroupBy(g => g.PluginId, StringComparer.Ordinal).ToDictionary(g => g.Key,
            g => (IReadOnlyDictionary<string, PluginGrantRecord>)g.ToDictionary(x => x.PermissionId, x => new PluginGrantRecord(x.Granted, x.Scope), StringComparer.Ordinal),
            StringComparer.Ordinal);
        Interlocked.Exchange(ref loadedAtTicks, now.UtcTicks);
    }

    /// <summary>Reloads every decision from the database.</summary>
    public async Task ReloadAsync(ContextIndexDbContext db, DateTimeOffset now, CancellationToken cancellationToken) =>
        Replace(await db.PluginPermissionGrants.AsNoTracking().ToListAsync(cancellationToken), now);

    /// <summary>Starts a background reload when the decisions are older than <see cref="RefreshInterval"/> (never blocks the caller).</summary>
    internal void RefreshIfStale(PluginRuntime runtime)
    {
        if (runtime.Services is not { } services) return;
        var now = runtime.Clock.GetUtcNow();
        if (now.UtcTicks - Interlocked.Read(ref loadedAtTicks) < RefreshInterval.Ticks) return;
        if (Interlocked.Exchange(ref refreshing, 1) == 1) return;
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await using var scope = services.CreateAsyncScope();
                    await ReloadAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), runtime.Clock.GetUtcNow(), CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    services.GetService<ILoggerFactory>()?.CreateLogger<PluginPermissionGrantStore>().LogDebug(ex, "Plugin permission decisions could not be reloaded");
                }
                finally
                {
                    Interlocked.Exchange(ref refreshing, 0);
                }
            });
        }
    }
}

/// <summary>
/// Writes the use of permissions (allowed and refused) to the audit log, at most one entry per plugin, permission and outcome every
/// <see cref="Window"/>; the entry counts the uses since the previous one. The details never contain paths, query strings or secrets.
/// </summary>
public sealed class PluginPermissionUseAudit(PluginRuntime runtime)
{
    public const string UsedAction = "plugin.permission.used";
    public const string RefusedAction = "plugin.permission.refused";
    private const int MaxTracked = 10_000;

    /// <summary>The minimum time between two entries of the same plugin, permission and outcome.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<(string PluginId, string PermissionId, bool Allowed), Counter> counters = new();

    private sealed class Counter
    {
        public readonly Lock Gate = new();
        public DateTimeOffset? LastWritten;
        public int Suppressed;
    }

    /// <summary>Entries in flight (tests wait for them).</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    public void Record(string pluginId, string permissionId, bool allowed, string detail)
    {
        PluginPermissionUsage.Count(runtime.Services, allowed ? "plugin-permission.used." + permissionId[..Math.Max(0, permissionId.IndexOf(':'))] : "plugin-permission.refused");
        var now = runtime.Clock.GetUtcNow();
        if (counters.Count > MaxTracked) counters.Clear();
        var counter = counters.GetOrAdd((pluginId, permissionId, allowed), _ => new Counter());
        int suppressed;
        lock (counter.Gate)
        {
            if (counter.LastWritten is { } last && now - last < Window)
            {
                counter.Suppressed++;
                return;
            }
            suppressed = counter.Suppressed;
            counter.Suppressed = 0;
            counter.LastWritten = now;
        }
        var details = PluginAccess.Limit(detail, 500) + (suppressed > 0 ? $" (+{suppressed} more since the previous entry)" : "") +
                      $"; at most one entry every {Window.TotalMinutes:0} minutes";
        var auditEvent = new AuditEvent
        {
            Timestamp = now, Actor = "plugin:" + pluginId, Channel = AuditChannels.System, Action = allowed ? UsedAction : RefusedAction,
            Target = PluginAccess.Limit(pluginId + " " + permissionId, 512), Success = allowed, Details = details,
        };
        if (runtime.Services is not { } services)
        {
            runtime.QueueEvent(new PluginRuntimeEvent(auditEvent.Action, auditEvent.Target, allowed, details, now));
            return;
        }
        using (ExecutionContext.SuppressFlow())
        {
            var write = Task.Run(async () =>
            {
                try
                {
                    await using var scope = services.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(auditEvent, CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    services.GetService<ILoggerFactory>()?.CreateLogger<PluginPermissionUseAudit>().LogWarning(ex, "The permission use of plugin {Plugin} could not be audited", pluginId);
                }
            });
            lock (counters) Pending = Task.WhenAll(Pending, write);
        }
    }
}

/// <summary>Encryption of plugin credentials (ASP.NET Core Data Protection, one purpose per plugin and credential).</summary>
public static class PluginCredentialProtection
{
    public const string Purpose = "ContextIndex.Plugins.Credentials.v1";

    public static IDataProtector Protector(IDataProtectionProvider provider, string pluginId, string name) => provider.CreateProtector(Purpose, pluginId, name);
}

/// <summary><see cref="IPluginPermissions"/> of one plugin: its declared permissions with the runtime's current decisions.</summary>
internal sealed class PluginPermissionsView(PluginRuntime runtime, string pluginId, PluginPermissionDeclarations? declarations) : IPluginPermissions
{
    public PluginPermissionDeclarations? Declarations => declarations;

    public PluginPermissionEvaluation Evaluate()
    {
        runtime.Grants.RefreshIfStale(runtime);
        return PluginPermissionEvaluator.Evaluate(declarations, runtime.Grants.For(pluginId));
    }

    public IReadOnlyList<PluginPermissionStatus> List() => Evaluate().Items;

    public bool IsGranted(string permissionId) => Evaluate().IsGranted(permissionId);

    public bool IsLimited => Evaluate().Summary == PluginPermissionSummaries.Limited;

    public Uri? GetEndpoint(string name) =>
        Evaluate().EndpointAddress(name) is { } address && Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null;

    /// <summary>
    /// The declared network permission that allows the URI (a granted fixed host, or a granted endpoint whose address has the URI's scheme,
    /// host and port), or the permission id it would need.
    /// </summary>
    public (bool Allowed, string PermissionId) CheckNetwork(Uri uri)
    {
        var host = uri.IsAbsoluteUri ? PluginPermissionRules.NormalizeHost(uri) : "";
        var evaluation = Evaluate();
        if (uri.IsAbsoluteUri)
            foreach (var endpoint in evaluation.Items.Where(i => i.Address is not null && i.IsGranted))
                if (PluginPermissionRules.MatchesEndpoint(endpoint.Address!, uri)) return (true, endpoint.Id);
        var matching = (declarations?.Network ?? []).Where(n => n.Host is not null && uri.IsAbsoluteUri && PluginPermissionRules.Matches(n, uri)).ToList();
        if (matching.Count == 0) return (false, PluginPermissionRules.NetworkId(host));
        var granted = matching.FirstOrDefault(n => evaluation.IsGranted(PluginPermissionRules.NetworkId(n.Host!)));
        return granted is null ? (false, PluginPermissionRules.NetworkId(matching[0].Host!)) : (true, PluginPermissionRules.NetworkId(granted.Host!));
    }
}

/// <summary>
/// The HTTP handler of a plugin's host client: every request (and every redirect, followed here) must match a granted network permission;
/// others throw <see cref="PluginPermissionDeniedException"/>. Uses and refusals are audited (rate-limited) with method, scheme, host and port
/// only (never the path or the query, which may carry secrets).
/// </summary>
internal sealed class PluginNetworkPolicyHandler(PluginRuntime runtime, string pluginId, PluginPermissionsView permissions) : DelegatingHandler
{
    public const int MaxRedirects = 5;

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SendAsync(request, cancellationToken).GetAwaiter().GetResult();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var current = request;
        for (var hop = 0; ; hop++)
        {
            Check(current);
            var response = await base.SendAsync(current, cancellationToken).ConfigureAwait(false);
            if (hop >= MaxRedirects || !IsRedirect(response.StatusCode) || response.Headers.Location is not { } location) return response;
            var target = location.IsAbsoluteUri ? location : new Uri(current.RequestUri!, location);
            // Like HttpClient: never follow a redirect from https to http.
            if (current.RequestUri!.Scheme == Uri.UriSchemeHttps && target.Scheme == Uri.UriSchemeHttp) return response;
            var next = Redirect(current, response.StatusCode, target);
            response.Dispose();
            current = next;
        }
    }

    private void Check(HttpRequestMessage request)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var (allowed, permissionId) = permissions.CheckNetwork(uri);
        var detail = uri.IsAbsoluteUri ? $"{request.Method} {uri.Scheme}://{PluginPermissionRules.NormalizeHost(uri)}:{uri.Port}" : request.Method.ToString();
        runtime.UseAudit.Record(pluginId, permissionId, allowed, detail);
        if (!allowed)
            throw new PluginPermissionDeniedException(permissionId,
                $"The plugin '{pluginId}' may not connect to {detail[(detail.IndexOf(' ') + 1)..]}: the manifest does not declare it or an administrator has not granted '{permissionId}'.");
    }

    private static bool IsRedirect(HttpStatusCode code) => code is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static HttpRequestMessage Redirect(HttpRequestMessage previous, HttpStatusCode code, Uri target)
    {
        var keepMethod = code is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
                         || (code is HttpStatusCode.MovedPermanently or HttpStatusCode.Found && previous.Method == HttpMethod.Get);
        var next = new HttpRequestMessage(keepMethod ? previous.Method : (previous.Method == HttpMethod.Head ? HttpMethod.Head : HttpMethod.Get), target)
        {
            Version = previous.Version, VersionPolicy = previous.VersionPolicy,
            Content = keepMethod ? previous.Content : null,
        };
        // Same origin: scheme, host and port (another port on the same host can be another service).
        var sameOrigin = string.Equals(previous.RequestUri!.IdnHost, target.IdnHost, StringComparison.OrdinalIgnoreCase)
                         && previous.RequestUri.Scheme == target.Scheme && previous.RequestUri.Port == target.Port;
        foreach (var header in previous.Headers)
        {
            // Credentials do not travel to another origin.
            if (!sameOrigin && (header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) || header.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase))) continue;
            next.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
        return next;
    }
}

/// <summary><see cref="IPluginCredentials"/> of one plugin.</summary>
internal sealed class PluginCredentialAccessor(PluginRuntime runtime, string pluginId, PluginPermissionsView permissions) : IPluginCredentials
{
    public async ValueTask<PluginSecret?> GetAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var id = PluginPermissionRules.CredentialId(name);
        var declared = permissions.Declarations?.Credentials.Any(c => c.Name == name) == true;
        if (!declared || !permissions.IsGranted(id))
        {
            runtime.UseAudit.Record(pluginId, id, false, declared ? "read refused: not granted" : "read refused: not declared in the manifest");
            throw new PluginPermissionDeniedException(id, declared
                ? $"An administrator has not granted the credential '{name}' to the plugin '{pluginId}'."
                : $"The manifest of the plugin '{pluginId}' does not declare the credential '{name}'.");
        }
        var services = runtime.Services ?? throw new PluginHostUnavailableException("ContextIndex has not finished starting; credentials are available once it has.");
        await using var scope = services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().PluginCredentials.AsNoTracking()
            .FirstOrDefaultAsync(c => c.PluginId == pluginId && c.Name == name, cancellationToken);
        if (row is null)
        {
            runtime.UseAudit.Record(pluginId, id, true, "read: not set");
            return null;
        }
        string value;
        try
        {
            var bytes = PluginCredentialProtection.Protector(services.GetRequiredService<IDataProtectionProvider>(), pluginId, name).Unprotect(Convert.FromBase64String(row.ProtectedValue));
            value = System.Text.Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            runtime.UseAudit.Record(pluginId, id, false, "read failed: the stored value cannot be decrypted (another key ring); enter it again");
            throw new PluginPermissionDeniedException(id, $"The credential '{name}' cannot be decrypted on this server; an administrator must enter it again.");
        }
        runtime.UseAudit.Record(pluginId, id, true, "read");
        return new PluginSecret(name, value);
    }
}

/// <summary>Feature usage counts of the permission layer (keys in feature-usage-keys.json; no ids, hosts or names).</summary>
internal static class PluginPermissionUsage
{
    public static void Count(IServiceProvider? services, string name) =>
        services?.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, name);
}
