// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Services the host offers a loaded plugin (<see cref="IPluginRegistration.Host"/>): the stable id of this ContextIndex
/// installation, encrypted per-plugin storage, the license file an administrator uploaded for the plugin, evidence of the
/// newest time the host has recorded, and a channel to report the plugin's license status to the administration page.
/// Everything is scoped to the calling plugin: a plugin cannot read another plugin's storage or license.
/// <para>
/// The services are backed by the host's database and become usable once the host has started; call them from analyzer or
/// connector code (or lazily), not from <see cref="IContextIndexPlugin.Register"/>. Calls before that throw
/// <see cref="PluginHostUnavailableException"/>.
/// </para>
/// </summary>
public interface IPluginHost
{
    /// <summary>The plugin id (manifest id) these services are scoped to.</summary>
    string PluginId { get; }

    /// <summary>
    /// Stable, random id of this ContextIndex installation (a GUID stored in the management database, shared by all servers of
    /// one installation). Publishers bind licenses to it. It is not a secret and not a hardware fingerprint.
    /// </summary>
    ValueTask<string> GetInstanceIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Per-plugin storage encrypted by the host, kept in more than one place (see <see cref="IPluginProtectedStore"/>).</summary>
    IPluginProtectedStore ProtectedStore { get; }

    /// <summary>
    /// Plugin API 1.6: the plugin's data store - versioned JSON and binary entries per plugin and per project, with tags, queries, a quota,
    /// retention and audited writes (see <see cref="IPluginDataStore"/>). Hosts older than 1.6 throw <see cref="NotSupportedException"/>;
    /// declare <c>pluginApiMinorVersion</c> 6 in the manifest to use it.
    /// </summary>
    IPluginDataStore DataStore => throw new NotSupportedException("The plugin data store needs plugin API 1.6.");

    /// <summary>The license file an administrator uploaded for this plugin (Administration → Plugins), or null.</summary>
    ValueTask<byte[]?> ReadLicenseFileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The newest timestamp the host has recorded in its database (audit log, indexing runs), or null when there is none. It cannot
    /// go backwards when the system clock is turned back, so it serves as evidence against clock rollback.
    /// </summary>
    ValueTask<DateTimeOffset?> GetLatestRecordedTimeAsync(CancellationToken cancellationToken = default);

    /// <summary>The host's clock (tests replace it); plugins should use it instead of <see cref="DateTimeOffset.UtcNow"/>.</summary>
    TimeProvider Time { get; }

    /// <summary>Publishes the plugin's current license status; the administration page shows the latest one.</summary>
    void ReportLicenseStatus(PluginLicenseStatus status);

    /// <summary>
    /// Registers a function the host calls to re-evaluate the license on demand (after an administrator uploaded or removed a
    /// license file, or when the administration page is opened). The host calls it with a timeout and never more often than
    /// every few seconds. Replaces an earlier registration.
    /// </summary>
    void SetLicenseCheck(Func<CancellationToken, Task<PluginLicenseStatus>> check);

    /// <summary>
    /// The plugin's declared permissions with the administrator's current decisions (plugin API 1.6), or null on older hosts. Decisions can
    /// change while the plugin runs: check them when the work starts, not once in <c>Register</c>.
    /// </summary>
    IPluginPermissions? Permissions => null;

    /// <summary>
    /// An HTTP client that only reaches the hosts, schemes and ports the manifest declares and the administrator approved (plugin API 1.6).
    /// Other requests, also redirects to other hosts, throw <see cref="PluginPermissionDeniedException"/>. Redirects are followed by the host
    /// (at most 5, each one checked; the <c>Authorization</c> and <c>Cookie</c> headers are dropped when the scheme, host or port changes). Requests are audited per host
    /// (rate-limited). Dispose the client when done; the connections are shared. Hosts before plugin API 1.6 throw <see cref="NotSupportedException"/>.
    /// </summary>
    HttpClient CreateHttpClient() =>
        throw new NotSupportedException("This ContextIndex version does not offer plugin network access (plugin API 1.6 or later is needed).");

    /// <summary>The credentials the administrator entered for this plugin (plugin API 1.6), or null on older hosts.</summary>
    IPluginCredentials? Credentials => null;

    /// <summary>
    /// Records that the plugin used a declared sensitive capability (<see cref="PluginSensitiveCapabilities"/>, plugin API 1.6) for the audit
    /// log (rate-limited). Throws <see cref="PluginPermissionDeniedException"/> when the capability is not declared or not granted; call it
    /// before the use. <paramref name="detail"/> is a short description without secrets (for example the program started).
    /// </summary>
    void ReportCapabilityUse(string capability, string? detail = null)
    {
    }

    /// <summary>
    /// The plugin's usage meters for the anonymous usage statistics (plugin API 1.6; <see cref="IPluginUsage"/>): <c>Count(name, by)</c> and the
    /// daily state <c>Set(name, classValue)</c> of the names the manifest declares (<see cref="PluginManifest.UsageMeters"/>). Recorded only while
    /// the administrator has usage statistics on; first-party plugins appear as <c>feature:plugin.&lt;id&gt;.&lt;name&gt;</c>, other plugins only in
    /// the totals <c>feature:plugin.third-party.*</c>. Hosts before 1.6 return <see cref="PluginUsageMeters.Disabled"/>, which records nothing.
    /// </summary>
    IPluginUsage Usage => PluginUsageMeters.Disabled;

    /// <summary>
    /// Plugin API 1.6: the <c>pricing</c> of the plugin's manifest as the host read it from the verified package (the same value the host uses to
    /// decide whether the plugin needs a licence: <c>free</c> needs none), or null when the manifest declares no pricing or the host is older.
    /// The host loads a plugin's assemblies from verified bytes, so <c>Assembly.Location</c> is empty and a manifest next to the assembly cannot
    /// be found: read the pricing here.
    /// </summary>
    PluginPricing? Pricing => null;
}

/// <summary>
/// Small key/value storage for one plugin, encrypted and integrity-protected by the host (ASP.NET Core Data Protection with a
/// purpose per plugin and key). Every value is written to all <see cref="Locations"/> (a file in the plugin's data directory and
/// a row in the management database); reading returns what each location holds, so a plugin can detect a location that was
/// deleted, rolled back or tampered with. Keys: 1-64 characters <c>[a-z0-9._-]</c>; values up to 16 KB; at most 100 keys.
/// </summary>
public interface IPluginProtectedStore
{
    /// <summary>Names of the storage locations (for example <c>file</c> and <c>database</c>).</summary>
    IReadOnlyList<string> Locations { get; }

    /// <summary>One entry per location (value null when the location holds nothing for the key).</summary>
    Task<IReadOnlyList<PluginProtectedValue>> ReadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Writes the value to every location. Locations that fail are reported in the result (never throws for one location).</summary>
    Task<IReadOnlyList<string>> WriteAsync(string key, byte[] value, CancellationToken cancellationToken = default);
}

/// <param name="Location">Storage location name.</param>
/// <param name="Value">Decrypted value; null when absent or unreadable.</param>
/// <param name="Unreadable">True when the location holds data that cannot be decrypted (modified, or protected with another key ring).</param>
/// <param name="WrittenAt">When the host wrote the value (host clock), when known.</param>
public sealed record PluginProtectedValue(string Location, byte[]? Value, bool Unreadable, DateTimeOffset? WrittenAt);

/// <summary>License states reported by plugins (<see cref="PluginLicenseStatus.State"/>).</summary>
public static class PluginLicenseStates
{
    /// <summary>A valid license.</summary>
    public const string Valid = "valid";
    /// <summary>Expired, but within the grace period the license grants: the plugin still works and warns.</summary>
    public const string Grace = "grace";
    public const string Expired = "expired";
    public const string NotYetValid = "not-yet-valid";
    /// <summary>No license file uploaded.</summary>
    public const string Missing = "missing";
    /// <summary>Unreadable, wrongly signed, or for another plugin.</summary>
    public const string Invalid = "invalid";
    /// <summary>Bound to another ContextIndex installation.</summary>
    public const string WrongInstance = "wrong-instance";
    /// <summary>The clock was turned back or the plugin's protected state was modified.</summary>
    public const string TamperingSuspected = "tampering-suspected";
    /// <summary>The license must be refreshed online (its offline period has ended).</summary>
    public const string RefreshRequired = "refresh-required";
    /// <summary>Plugin API 1.3, license format 2: this installation (or server) holds no seat of the license.</summary>
    public const string SeatNotActivated = "seat-not-activated";
    /// <summary>Plugin API 1.3, license format 2: the license or seat e-mail does not match an account of the installation.</summary>
    public const string EmailMismatch = "email-mismatch";
    /// <summary>Plugin API 1.3: the license is signed by an accepted key, but the signature does not verify (the file was modified).</summary>
    public const string SignatureInvalid = "signature-invalid";
    /// <summary>
    /// Plugin API 1.3, license format 2: this installation's seat is bound to other hardware (fewer of its hardware components match than
    /// the license requires); the seat is transferred to the new hardware online.
    /// </summary>
    public const string HardwareChanged = "hardware-changed";
    /// <summary>
    /// A trial licence (<see cref="PluginLicenseStatus.Trial"/>) whose time is up: the plugin refuses work (no grace period for trials) and
    /// every setting is kept; buying the plugin replaces the trial licence.
    /// </summary>
    public const string TrialEnded = "trial-ended";

    /// <summary>States in which a licensed plugin does its work.</summary>
    public static bool IsUsable(string state) => state is Valid or Grace;
}

/// <summary>A plugin's license status as shown on the administration page.</summary>
/// <param name="State">One of <see cref="PluginLicenseStates"/>.</param>
/// <param name="Message">Human-readable explanation (no secrets).</param>
public sealed record PluginLicenseStatus(
    string State,
    string? Message,
    DateTimeOffset CheckedAt,
    string? LicenseId = null,
    string? Licensee = null,
    DateTimeOffset? ValidUntil = null,
    DateTimeOffset? GraceUntil = null,
    string? BoundInstanceId = null,
    IReadOnlyList<string>? Features = null,
    bool Trial = false)
{
    public bool IsUsable => PluginLicenseStates.IsUsable(State);

    /// <summary>Whole days left of a usable trial (rounded up; 0 on its last day's end), else null.</summary>
    public int? TrialDaysLeft(DateTimeOffset now) => Trial && IsUsable && ValidUntil is { } until
        ? Math.Max(0, (int)Math.Ceiling((until - now).TotalDays)) : null;
}

/// <summary>Thrown when host services are used before the host is ready (for example from <c>Register</c> at startup).</summary>
public sealed class PluginHostUnavailableException(string message) : InvalidOperationException(message);

/// <summary>
/// Thrown by plugin code that deliberately refuses work - typically because its license is not valid. The host records a
/// warning for the file instead of an analyzer failure and does not count it toward the circuit breaker; the plugin's
/// earlier results for unchanged files stay in the index.
/// </summary>
public sealed class PluginWorkRefusedException(string message) : Exception(message);
