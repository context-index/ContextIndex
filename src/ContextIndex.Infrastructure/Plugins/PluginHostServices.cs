// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// The stable id of this ContextIndex installation: a random GUID created once and stored in the management database (settings
/// key <c>instance.id</c>), so every server of one installation and every restart reports the same id. Publishers bind licenses
/// to it. It identifies the installation, not the hardware, and is not a secret.
/// </summary>
public sealed class InstanceIdentity(IServiceScopeFactory scopes)
{
    public const string SettingKey = "instance.id";
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? cached;

    public async Task<string> GetAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } known) return known;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (cached is { } again) return again;
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
            if (row is null)
            {
                db.Settings.Add(new SettingEntry { Key = SettingKey, Value = Guid.NewGuid().ToString("D"), UpdatedBy = "system" });
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    // Another server created it at the same time: use theirs.
                }
                db.ChangeTracker.Clear();
                row = await db.Settings.AsNoTracking().FirstAsync(s => s.Key == SettingKey, cancellationToken);
            }
            return cached = row.Value;
        }
        finally
        {
            gate.Release();
        }
    }
}

/// <summary>
/// <see cref="IPluginHost"/> for one loaded plugin package. Holds no plugin objects except the license-check delegate, which the
/// runtime drops when the plugin is unloaded.
/// </summary>
internal sealed partial class PluginHostServices : IPluginHost
{
    private readonly PluginRuntime runtime;
    private readonly string sha256;

    private readonly PluginPermissionsView permissions;
    private readonly Lazy<HttpMessageHandler> network;

    /// <param name="signedFirstParty">The package is signed with a first-party publisher key (<see cref="PluginCompatibility.IsFirstParty(PluginPackage, string)"/>):
    /// only then are its usage meters reported by name.</param>
    /// <param name="pricing">The manifest's pricing (plugin API 1.6, <see cref="IPluginHost.Pricing"/>).</param>
    public PluginHostServices(PluginRuntime runtime, string pluginId, string sha256, PluginPermissionDeclarations? declarations = null,
        IReadOnlyList<string>? usageMeters = null, bool signedFirstParty = false, PluginPricing? pricing = null)
    {
        this.runtime = runtime;
        this.sha256 = sha256;
        PluginId = pluginId;
        Pricing = pricing;
        ProtectedStore = new PluginProtectedStore(runtime, pluginId);
        DataStore = new DeferredPluginDataStore(() => Services().GetRequiredService<Data.PluginDataService>().For(pluginId));
        Usage = new DeferredPluginUsage(runtime, pluginId, usageMeters ?? [], signedFirstParty);
        permissions = new PluginPermissionsView(runtime, pluginId, declarations);
        Credentials = new PluginCredentialAccessor(runtime, pluginId, permissions);
        // One connection pool per plugin; redirects are followed by the policy handler (each hop is checked).
        network = new Lazy<HttpMessageHandler>(() => new PluginNetworkPolicyHandler(runtime, pluginId, permissions)
        {
            InnerHandler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) },
        });
    }

    public string PluginId { get; }
    public IPluginProtectedStore ProtectedStore { get; }

    /// <summary>Plugin API 1.6: the pricing of the verified package's manifest (null: none declared).</summary>
    public PluginPricing? Pricing { get; }

    /// <summary>Plugin API 1.6: the plugin's data store (usable once the host has started, like every host service).</summary>
    public IPluginDataStore DataStore { get; }
    public TimeProvider Time => runtime.Services?.GetService<TimeProvider>() ?? TimeProvider.System;

    /// <summary>The declared permissions with the current decisions (plugin API 1.6).</summary>
    public IPluginPermissions Permissions => permissions;

    public IPluginCredentials Credentials { get; }

    /// <summary>Plugin API 1.6: the plugin's usage meters (the names the manifest declares; nothing before the host has started).</summary>
    public IPluginUsage Usage { get; }

    /// <summary>A client of the shared, policy-checked handler (plugin API 1.6).</summary>
    public HttpClient CreateHttpClient() => new(network.Value, disposeHandler: false);

    public void ReportCapabilityUse(string capability, string? detail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        var id = PluginPermissionRules.CapabilityId(capability);
        var text = Clean(detail, 200);
        var allowed = permissions.IsGranted(id);
        runtime.UseAudit.Record(PluginId, id, allowed, string.IsNullOrEmpty(text) ? "used" : text);
        if (!allowed)
            throw new PluginPermissionDeniedException(id, $"The plugin '{PluginId}' may not use '{capability}': the manifest does not declare it or an administrator has not granted it.");
    }

    public async ValueTask<string> GetInstanceIdAsync(CancellationToken cancellationToken = default) =>
        await Services().GetRequiredService<InstanceIdentity>().GetAsync(cancellationToken);

    /// <summary>Format-1 licenses unchanged; format-2 licenses as a <see cref="Plugins.Licensing.LicenseBundle"/> (plugin API 1.3).</summary>
    public async ValueTask<byte[]?> ReadLicenseFileAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = Services().CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PluginLicenseService>().BuildPluginFileAsync(PluginId, cancellationToken);
    }

    public async ValueTask<DateTimeOffset?> GetLatestRecordedTimeAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = Services().CreateAsyncScope();
        return await PluginLicenseService.LatestRecordedTimeAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), cancellationToken);
    }

    public void ReportLicenseStatus(PluginLicenseStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        runtime.RecordLicenseStatus(PluginId, Sanitize(status));
    }

    public void SetLicenseCheck(Func<CancellationToken, Task<PluginLicenseStatus>> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        runtime.SetLicenseCheck(sha256, PluginId, check);
    }

    private IServiceProvider Services() => runtime.Services
        ?? throw new PluginHostUnavailableException("ContextIndex has not finished starting; host services are available once it has.");

    /// <summary>Plugin-provided text is shown on the administration page: strip control characters and limit lengths.</summary>
    internal static PluginLicenseStatus Sanitize(PluginLicenseStatus status) => status with
    {
        State = PluginLicenseStates.IsUsable(status.State) || KnownStates.Contains(status.State) ? status.State : PluginLicenseStates.Invalid,
        Message = Clean(status.Message, 1000),
        LicenseId = Clean(status.LicenseId, 100),
        Licensee = Clean(status.Licensee, 200),
        BoundInstanceId = Clean(status.BoundInstanceId, 100),
        Features = (status.Features ?? []).Take(50).Select(f => Clean(f, 100)!).Where(f => f.Length > 0).ToList(),
    };

    private static readonly HashSet<string> KnownStates =
    [
        PluginLicenseStates.Valid, PluginLicenseStates.Grace, PluginLicenseStates.Expired, PluginLicenseStates.NotYetValid, PluginLicenseStates.Missing,
        PluginLicenseStates.Invalid, PluginLicenseStates.WrongInstance, PluginLicenseStates.TamperingSuspected, PluginLicenseStates.RefreshRequired,
        PluginLicenseStates.SeatNotActivated, PluginLicenseStates.EmailMismatch, PluginLicenseStates.SignatureInvalid, PluginLicenseStates.HardwareChanged,
        PluginLicenseStates.TrialEnded,
    ];

    private static string? Clean(string? value, int max)
    {
        if (value is null) return null;
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > max ? text[..max] : text;
    }
}

/// <summary>
/// The protected store of one plugin: values encrypted with ASP.NET Core Data Protection (purpose
/// <c>ContextIndex.Plugins.ProtectedStore.v1</c> / plugin id / key) in two locations - a file under
/// <c>&lt;data&gt;/plugin-data/&lt;plugin&gt;/protected/</c> and a row in <c>ci_plugin_protected_values</c>.
/// </summary>
internal sealed partial class PluginProtectedStore(PluginRuntime runtime, string pluginId) : IPluginProtectedStore
{
    public const string FileLocation = "file";
    public const string DatabaseLocation = "database";
    public const int MaxValueBytes = 16 * 1024;
    public const int MaxKeys = 100;

    public IReadOnlyList<string> Locations { get; } = [FileLocation, DatabaseLocation];

    public async Task<IReadOnlyList<PluginProtectedValue>> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        var services = Services();
        var protector = Protector(services, key);
        var results = new List<PluginProtectedValue>(2);
        var file = FilePath(services, key);
        if (File.Exists(file))
        {
            try
            {
                var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
                results.Add(Unprotect(protector, FileLocation, bytes, File.GetLastWriteTimeUtc(file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                results.Add(new PluginProtectedValue(FileLocation, null, true, null));
            }
        }
        else results.Add(new PluginProtectedValue(FileLocation, null, false, null));

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var row = await db.PluginProtectedValues.AsNoTracking().FirstOrDefaultAsync(v => v.PluginId == pluginId && v.Key == key, cancellationToken);
        if (row is null) results.Add(new PluginProtectedValue(DatabaseLocation, null, false, null));
        else
        {
            byte[]? bytes = null;
            try { bytes = Convert.FromBase64String(row.Value); }
            catch (FormatException) { }
            results.Add(bytes is null ? new PluginProtectedValue(DatabaseLocation, null, true, row.UpdatedAt) : Unprotect(protector, DatabaseLocation, bytes, row.UpdatedAt));
        }
        return results;
    }

    public async Task<IReadOnlyList<string>> WriteAsync(string key, byte[] value, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > MaxValueBytes) throw new ArgumentException($"Protected values are limited to {MaxValueBytes / 1024} KB.", nameof(value));
        var services = Services();
        var protectedBytes = Protector(services, key).Protect(value);
        var failed = new List<string>();
        var file = FilePath(services, key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllBytesAsync(temporary, protectedBytes, cancellationToken);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed.Add(FileLocation);
        }
        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.PluginProtectedValues.FirstOrDefaultAsync(v => v.PluginId == pluginId && v.Key == key, cancellationToken);
            if (row is null)
            {
                if (await db.PluginProtectedValues.CountAsync(v => v.PluginId == pluginId, cancellationToken) >= MaxKeys)
                    throw new InvalidOperationException($"A plugin can store at most {MaxKeys} protected values.");
                // Two writes of a new key at the same time: inserted once (atomically), then both update the stored row.
                await db.InsertIfMissingAsync(new PluginProtectedEntry { PluginId = pluginId, Key = key, Value = Convert.ToBase64String(protectedBytes) }, cancellationToken);
                row = await db.PluginProtectedValues.FirstAsync(v => v.PluginId == pluginId && v.Key == key, cancellationToken);
            }
            row.Value = Convert.ToBase64String(protectedBytes);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            failed.Add(DatabaseLocation);
        }
        return failed;
    }

    private static PluginProtectedValue Unprotect(IDataProtector protector, string location, byte[] bytes, DateTimeOffset? writtenAt)
    {
        try
        {
            return new PluginProtectedValue(location, protector.Unprotect(bytes), false, writtenAt);
        }
        catch (CryptographicException)
        {
            return new PluginProtectedValue(location, null, true, writtenAt);
        }
    }

    private IDataProtector Protector(IServiceProvider services, string key) =>
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector("ContextIndex.Plugins.ProtectedStore.v1", pluginId, key);

    private string FilePath(IServiceProvider services, string key) =>
        Path.Combine(services.GetRequiredService<DataPaths>().DataDirectory, "plugin-data", PluginDataFolder(pluginId), "protected", key + ".bin");

    /// <summary>A file-system-safe folder name for a plugin id (manifest ids are already safe; others are sanitized and hashed).</summary>
    internal static string PluginDataFolder(string pluginId) => SafeId().IsMatch(pluginId)
        ? pluginId
        : Regex.Replace(pluginId, "[^a-z0-9.-]", "_", RegexOptions.None, TimeSpan.FromSeconds(1))[..Math.Min(pluginId.Length, 60)] + "-" +
          Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(pluginId)))[..12];

    private IServiceProvider Services() => runtime.Services
        ?? throw new PluginHostUnavailableException("ContextIndex has not finished starting; the protected store is available once it has.");

    private static void ValidateKey(string key)
    {
        if (key is null || !KeyPattern().IsMatch(key)) throw new ArgumentException("Keys are 1-64 characters [a-z0-9._-] and must not start with a dot.", nameof(key));
    }

    [GeneratedRegex("^[a-z0-9_-][a-z0-9._-]{0,63}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex SafeId();
}

/// <summary>A data store whose host service is resolved on every call: a plugin may keep the reference from <c>Register</c>.</summary>
internal sealed class DeferredPluginDataStore(Func<IPluginDataStore> resolve) : IPluginDataStore
{
    public Task<PluginDataEntry?> GetAsync(PluginDataKey key, CancellationToken cancellationToken = default) => resolve().GetAsync(key, cancellationToken);
    public Task<PluginDataEntry> PutAsync(PluginDataWrite write, CancellationToken cancellationToken = default) => resolve().PutAsync(write, cancellationToken);
    public Task<bool> DeleteAsync(PluginDataKey key, string? ifMatch = null, CancellationToken cancellationToken = default) => resolve().DeleteAsync(key, ifMatch, cancellationToken);
    public Task<PluginDataPage> QueryAsync(PluginDataQuery query, CancellationToken cancellationToken = default) => resolve().QueryAsync(query, cancellationToken);
    public Task SetCollectionRetentionAsync(string collection, TimeSpan? timeToLive, CancellationToken cancellationToken = default) =>
        resolve().SetCollectionRetentionAsync(collection, timeToLive, cancellationToken);
    public Task<PluginDataUsage> GetUsageAsync(CancellationToken cancellationToken = default) => resolve().GetUsageAsync(cancellationToken);
    public IPluginDataStore ForUser(PluginDataUser user, bool requireManageForWrites = true)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new DeferredPluginDataStore(() => resolve().ForUser(user, requireManageForWrites));
    }
}

/// <summary>
/// The usage channel of one plugin (<see cref="IPluginHost.Usage"/>): forwards to the host's <see cref="PluginUsageChannel"/> once the host has
/// started. Meters recorded before that (from <c>Register</c>) are dropped, never thrown: a meter must not break the plugin.
/// </summary>
internal sealed class DeferredPluginUsage(PluginRuntime runtime, string pluginId, IReadOnlyList<string> declarations, bool signedFirstParty) : IPluginUsage
{
    private IPluginUsage? inner;

    public bool IsEnabled => Inner()?.IsEnabled ?? false;
    public void Count(string name, long by = 1) => Inner()?.Count(name, by);
    public void Set(string name, string classValue) => Inner()?.Set(name, classValue);

    private IPluginUsage? Inner()
    {
        if (inner is { } known) return known;
        if (runtime.Services?.GetService<PluginUsageChannel>() is not { } channel) return null;
        return inner = channel.For(pluginId, declarations, signedFirstParty);
    }
}
