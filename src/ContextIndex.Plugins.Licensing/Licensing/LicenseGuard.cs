// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Plugins.Licensing;

/// <summary>Configuration of a <see cref="LicenseGuard"/> (compiled into the licensed plugin).</summary>
public sealed record LicenseGuardOptions
{
    /// <summary>The plugin id (manifest id); licenses for other plugins are rejected.</summary>
    public required string PluginId { get; init; }
    /// <summary>The publisher public key(s) licenses must be signed with (Base64 SubjectPublicKeyInfo or PEM).</summary>
    public required IReadOnlyList<string> PublisherPublicKeys { get; init; }
    /// <summary>A plugin-specific secret (≥ 16 bytes) for the clock high-water mark; obfuscate it in release builds.</summary>
    public required byte[] ClockSecret { get; init; }
    /// <summary>How far the clock may be behind the high-water mark before tampering is suspected.</summary>
    public TimeSpan ClockTolerance { get; init; } = TimeSpan.FromHours(1);
    /// <summary>How long a result is reused before the license is checked again.</summary>
    public TimeSpan CacheDuration { get; init; } = TimeSpan.FromMinutes(5);
    /// <summary>Optional online refresh for licenses with refresh terms (no network access without it).</summary>
    public ILicenseRefreshClient? RefreshClient { get; init; }
    /// <summary>
    /// License format 2: require the host's confirmation that the customer and seat e-mails belong to accounts of the installation
    /// (default true; hosts before plugin API 1.3 cannot confirm it, so format-2 licenses then report <c>email-mismatch</c>).
    /// </summary>
    public bool RequireAccountMatch { get; init; } = true;
}

/// <summary>
/// License enforcement for a closed-source plugin, built from the helpers in this package: the license file the administrator
/// uploaded is verified with the publisher key embedded in the plugin, against the installation id and the plugin id, at an
/// effective time that cannot be turned back (<see cref="TamperEvidentClock"/>). The result is cached, reported to the host's
/// administration page and re-evaluated when the host asks (license uploaded or removed).
/// <para>
/// Call <see cref="EnsureLicensedAsync"/> before doing licensed work: it throws <see cref="PluginWorkRefusedException"/> when the
/// license is not usable, which the host records as a refused (not failed) analysis and which never deletes existing data.
/// </para>
/// </summary>
public sealed class LicenseGuard
{
    public const string RefreshedLicenseKey = "license.refreshed";
    private static readonly TimeSpan RetryAfterError = TimeSpan.FromSeconds(30);

    private readonly IPluginHost? host;
    private readonly LicenseGuardOptions options;
    private readonly LicenseVerifier verifier;
    private readonly TamperEvidentClock? clock;
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile CacheEntry? cached;

    private sealed record CacheEntry(PluginLicenseStatus Status, LicenseCheck Check, DateTimeOffset Until);

    public LicenseGuard(IPluginHost? host, LicenseGuardOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.host = host;
        this.options = options;
        verifier = new LicenseVerifier([.. options.PublisherPublicKeys]);
        if (host is null) return;
        clock = new TamperEvidentClock(host, options.ClockSecret, options.ClockTolerance);
        host.SetLicenseCheck(ct => CheckAsync(force: true, ct));
    }

    /// <summary>The most recent result (null before the first check).</summary>
    public LicenseCheck? Last => cached?.Check;

    /// <summary>
    /// True while no check could run yet because the host has not finished starting (its services are not available): the license is
    /// neither usable nor refused for a reason of its own, and a check once the host has started gives the real state. Work is refused
    /// meanwhile (<see cref="EnsureLicensedAsync"/>), as before.
    /// </summary>
    public bool AwaitingHost => awaitingHost;
    private volatile bool awaitingHost;

    /// <summary>
    /// Raised after every check that produced a result (the host's services answered), whoever started it: the plugin's own checks and the
    /// host's (after its start, an upload of the license, the hourly pass). A plugin that keeps its own copy of the state (a non-blocking gate)
    /// applies it here, so the state the host's check found is the state the plugin's work sees (raised before the state is reported to the host,
    /// which calls the plugin's licensed work only once it has a usable state). Not raised while <see cref="AwaitingHost"/>.
    /// Handlers must be fast; their exceptions are ignored.
    /// </summary>
    public event Action<PluginLicenseStatus>? Checked;

    /// <summary>Checks the license (cached for <see cref="LicenseGuardOptions.CacheDuration"/> unless <paramref name="force"/>) and reports it to the host.</summary>
    public async Task<PluginLicenseStatus> CheckAsync(bool force = false, CancellationToken cancellationToken = default)
        => (await EvaluateAsync(force, cancellationToken).ConfigureAwait(false)).Status;

    /// <summary>
    /// <see cref="CheckAsync"/>, but null when the license cannot be checked yet because the host has not finished starting (see
    /// <see cref="AwaitingHost"/>): a gate that keeps the plugin's own copy of the state does not take that answer for a state of the license.
    /// </summary>
    public async Task<PluginLicenseStatus?> CheckIfReadyAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        var (status, _, answered) = await EvaluateAsync(force, cancellationToken).ConfigureAwait(false);
        return answered ? status : null;
    }

    /// <summary>
    /// Returns the license when it is usable (valid or in its grace period) and includes <paramref name="feature"/> (when given);
    /// otherwise throws <see cref="PluginWorkRefusedException"/> with the reason.
    /// </summary>
    public async Task<LicenseCheck> EnsureLicensedAsync(string? feature = null, CancellationToken cancellationToken = default)
    {
        var (status, check, _) = await EvaluateAsync(false, cancellationToken).ConfigureAwait(false);
        if (!status.IsUsable) throw new PluginWorkRefusedException($"{options.PluginId}: no valid license ({status.State}). {status.Message}");
        if (feature is not null && !check.HasFeature(feature))
            throw new PluginWorkRefusedException($"{options.PluginId}: the license does not include the feature '{feature}'.");
        return check;
    }

    private async Task<(PluginLicenseStatus Status, LicenseCheck Check, bool Answered)> EvaluateAsync(bool force, CancellationToken cancellationToken)
    {
        if (host is null || clock is null)
        {
            var unsupported = new LicenseCheck(PluginLicenseStates.Invalid, "This ContextIndex version does not provide license services to plugins.", null, null, null);
            return (ToStatus(unsupported, DateTimeOffset.UtcNow, null), unsupported, true);
        }
        var now = host.Time.GetUtcNow();
        if (!force && cached is { } hit && now < hit.Until && now >= hit.Status.CheckedAt) return (hit.Status, hit.Check, true);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            now = host.Time.GetUtcNow();
            if (!force && cached is { } again && now < again.Until && now >= again.Status.CheckedAt) return (again.Status, again.Check, true);
            LicenseCheck check;
            string? instance = null;
            var cacheFor = options.CacheDuration;
            var answered = true;
            try
            {
                instance = await host.GetInstanceIdAsync(cancellationToken).ConfigureAwait(false);
                var file = await host.ReadLicenseFileAsync(cancellationToken).ConfigureAwait(false);
                // The issue date the publisher signed is evidence too: the real time cannot be earlier (expiry works offline even
                // when every stored high-water mark was deleted, as long as a newer license or seat certificate was applied).
                var signed = file is null ? null : LicenseVerifier.Peek(file).Payload?.IssuedAt - LicenseVerifier.IssueSkew;
                var reading = await clock.ReadAsync(signed, cancellationToken).ConfigureAwait(false);
                // The hardware is read by the plugin itself (once per process); the host only hands over the data folder's instance key.
                machine = MachineIdentity.Local(file is null ? null : LicenseBundle.TryRead(file)?.MachineKey);
                check = await VerifyBestAsync(file, instance, reading.Effective, cancellationToken).ConfigureAwait(false);
                if (options.RefreshClient is not null && check.License?.Refresh is { } terms && !reading.TamperingSuspected && NeedsRefresh(check, terms, reading.Effective))
                    check = await RefreshAsync(check, instance, reading.Effective, cancellationToken).ConfigureAwait(false);
                if (reading.TamperingSuspected)
                    check = check with { State = PluginLicenseStates.TamperingSuspected, Message = reading.Reason + " Licensed functions are disabled; existing data is kept." };
            }
            catch (PluginHostUnavailableException ex)
            {
                // The host has not finished starting: not a state of the license. Work is refused, the result is not cached and not reported
                // to the host (a report would replace its "not checked yet", and once started the host checks every plugin that has not
                // reported a state; that check raises Checked with the real state).
                check = new LicenseCheck(PluginLicenseStates.Invalid, "The license cannot be checked yet: " + ex.Message, null, null, null);
                cacheFor = TimeSpan.Zero;
                answered = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                check = new LicenseCheck(PluginLicenseStates.Invalid, $"The license could not be checked ({ex.GetType().Name}: {ex.Message}).", null, null, null);
                cacheFor = RetryAfterError;
            }
            var status = ToStatus(check, now, instance);
            cached = new CacheEntry(status, check, now + cacheFor);
            awaitingHost = !answered;
            if (!answered) return (status, check, false);
            // The plugin's observers first: once the host records a usable state it calls the plugin's work, which must see that state too.
            try { Checked?.Invoke(status); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* observers are best effort */ }
            try { host.ReportLicenseStatus(status); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* reporting is best effort */ }
            return (status, check, true);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The administrator's license file or a license obtained by online refresh, whichever verifies with the latest issue date.</summary>
    private async Task<LicenseCheck> VerifyBestAsync(byte[]? file, string instance, DateTimeOffset effective, CancellationToken cancellationToken)
    {
        var uploaded = verifier.Verify(file, options.PluginId, instance, effective, Options(instance));
        if (options.RefreshClient is null || uploaded.License?.Refresh is null) return uploaded;
        var refreshed = (await host!.ProtectedStore.ReadAsync(RefreshedLicenseKey, cancellationToken).ConfigureAwait(false))
            .Where(v => v.Value is not null)
            .Select(v => verifier.Verify(Rewrap(file!, v.Value!), options.PluginId, instance, effective, Options(instance)))
            .Where(c => c.License is not null && c.License.LicenseId == uploaded.License.LicenseId && c.State != PluginLicenseStates.Invalid)
            .OrderByDescending(c => c.License!.IssuedAt)
            .FirstOrDefault();
        return refreshed is not null && refreshed.License!.IssuedAt > uploaded.License.IssuedAt ? refreshed : uploaded;
    }

    private static bool NeedsRefresh(LicenseCheck check, LicenseRefreshTerms terms, DateTimeOffset effective) =>
        check.State == PluginLicenseStates.RefreshRequired
        || (check.IsUsable && effective > check.License!.IssuedAt.AddDays(terms.MaxOfflineDays / 2.0));

    private async Task<LicenseCheck> RefreshAsync(LicenseCheck current, string instance, DateTimeOffset effective, CancellationToken cancellationToken)
    {
        var license = current.License!;
        if (!Uri.TryCreate(license.Refresh!.Url, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps) return current;
        try
        {
            var file = await host!.ReadLicenseFileAsync(cancellationToken).ConfigureAwait(false);
            var licenseOnly = file is null ? null : LicenseBundle.TryRead(file)?.LicenseBytes ?? file;
            var request = new LicenseRefreshRequest(license.LicenseId, options.PluginId, instance, licenseOnly is null ? "" : Convert.ToBase64String(licenseOnly));
            var renewed = await options.RefreshClient!.RefreshAsync(endpoint, request, cancellationToken).ConfigureAwait(false);
            if (renewed is null || renewed.Length > LicenseIssuer.MaxLicenseBytes) return current;
            var check = verifier.Verify(Rewrap(file ?? renewed, renewed), options.PluginId, instance, effective, Options(instance));
            if (check.License is null || check.License.LicenseId != license.LicenseId || check.License.IssuedAt <= license.IssuedAt || check.State == PluginLicenseStates.Invalid)
                return current;
            await host.ProtectedStore.WriteAsync(RefreshedLicenseKey, renewed, cancellationToken).ConfigureAwait(false);
            return check;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            return current with { Message = current.Message + $" Online refresh failed: {ex.Message}" };
        }
    }

    private volatile MachineIdentity? machine;

    /// <summary>The verification options of this server: its host fingerprint and its hardware (<see cref="MachineIdentity"/>).</summary>
    private LicenseVerificationOptions Options(string instance) => new()
    {
        HostFingerprint = SeatBinding.CurrentHostFingerprint(instance),
        RequireAccountMatch = options.RequireAccountMatch,
        Machine = machine ?? MachineIdentity.Local(null),
    };

    /// <summary>A license renewed online replaces the license inside the host's bundle (seats and account confirmation stay).</summary>
    private static byte[] Rewrap(byte[] hostFile, byte[] license) => LicenseBundle.TryRead(hostFile) is { } bundle
        ? new LicenseBundle
        {
            LicenseBytes = license, SeatCertificateBytes = bundle.SeatCertificateBytes, Claims = bundle.Claims, ReleasedSeats = bundle.ReleasedSeats,
            ReleasedCertificates = bundle.ReleasedCertificates, Account = bundle.Account, MachineKey = bundle.MachineKey,
        }.ToBytes()
        : license;

    private static PluginLicenseStatus ToStatus(LicenseCheck check, DateTimeOffset now, string? instance) => new(
        check.State, check.Message, now, check.License?.LicenseId, check.License?.Licensee, check.ValidUntil, check.GraceUntil,
        check.Seat?.InstanceId ?? check.License?.InstanceId, check.License?.Features ?? [], check.License?.IsTrial == true);
}

/// <summary>The request a plugin sends to its publisher's license service to renew a refreshable license.</summary>
/// <param name="License">The current license file, Base64.</param>
public sealed record LicenseRefreshRequest(string LicenseId, string PluginId, string InstanceId, string License);

/// <summary>Renews refreshable licenses online. Implementations must only contact the publisher's HTTPS endpoint.</summary>
public interface ILicenseRefreshClient
{
    /// <summary>Returns a renewed license file, or null when the service has none (the current license stays in use).</summary>
    Task<byte[]?> RefreshAsync(Uri endpoint, LicenseRefreshRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Default refresh client: <c>POST</c> of the <see cref="LicenseRefreshRequest"/> as JSON to the license's HTTPS refresh URL; a
/// <c>200</c> response carries the renewed license file, <c>204</c>/<c>404</c> mean "no renewal". Contract: docs/LICENSING.md.
/// </summary>
public sealed class HttpsLicenseRefreshClient(HttpClient http) : ILicenseRefreshClient
{
    public async Task<byte[]?> RefreshAsync(Uri endpoint, LicenseRefreshRequest request, CancellationToken cancellationToken)
    {
        if (endpoint.Scheme != Uri.UriSchemeHttps) throw new HttpRequestException("License refresh requires HTTPS.");
        using var response = await http.PostAsJsonAsync(endpoint, request, LicensingJson.Default.LicenseRefreshRequest, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is System.Net.HttpStatusCode.NoContent or System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > LicenseIssuer.MaxLicenseBytes) throw new HttpRequestException("The renewed license is too large.");
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return bytes.Length > LicenseIssuer.MaxLicenseBytes ? null : bytes;
    }
}
