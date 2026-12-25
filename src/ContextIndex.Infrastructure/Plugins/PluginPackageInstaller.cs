// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Publisher verification of a package as shown to administrators.</summary>
/// <param name="State"><c>trusted</c>, <c>untrusted</c> (unverified publisher), <c>unsigned</c> or <c>invalid</c>.</param>
public sealed record PluginPackageVerificationInfo(string State, string? Publisher, string? Fingerprint, string? FormattedFingerprint, string? Algorithm,
    DateTimeOffset? SignedAt, string Detail)
{
    public const string Trusted = "trusted";
    public const string Untrusted = "untrusted";
    public const string Unsigned = "unsigned";
    public const string Invalid = "invalid";

    public bool IsVerified => State == Trusted;

    internal static PluginPackageVerificationInfo From(PackageSignatureVerification verification) => new(
        verification.State switch
        {
            PackageSignatureState.Trusted => Trusted,
            PackageSignatureState.Untrusted => Untrusted,
            PackageSignatureState.Unsigned => Unsigned,
            _ => Invalid,
        },
        verification.Publisher, verification.Fingerprint, verification.Fingerprint is null ? null : PublisherKeys.FormatFingerprint(verification.Fingerprint),
        verification.Algorithm, verification.SignedAt, verification.Detail);
}

/// <param name="Outcome"><c>installed</c>, <c>updated</c> or <c>unchanged</c>.</param>
/// <param name="Path">Main assembly path relative to the plugins directory (what the approval refers to).</param>
public sealed record PluginInstallResult(
    string Outcome,
    string PluginId,
    string Version,
    string? PreviousVersion,
    string Folder,
    string? Path,
    string? Sha256,
    string? ManifestSha256,
    PluginPackageVerificationInfo Verification,
    bool ApprovalRequired,
    string Message,
    IReadOnlyList<string> Warnings)
{
    /// <summary>
    /// A free plugin: the outcome of the automatic request of its free licence (<c>issued</c>, <c>held</c>, <c>failed</c>, <c>off</c>, or
    /// <c>statement-required</c> when no free-licence declaration is stored and nothing was requested); null for other plugins.
    /// </summary>
    public string? FreeLicense { get; init; }
}

/// <summary>
/// Installs, updates and removes plugin packages (<c>.cipkg</c>) at runtime. A package is validated completely before anything in
/// the plugins directory changes: archive rules (<see cref="PluginPackageArchive"/>), the manifest and its compatibility with this
/// host, exactly one plugin assembly at the package root whose constant id equals the manifest id, the publisher signature and the
/// package policy. It is extracted into a staging directory and then moved into <c>&lt;plugins&gt;/&lt;plugin id&gt;/</c> with directory
/// renames, so the plugins directory never holds a half-written package. Installing never activates code: the files are hash-bound
/// to an approval, so a new or updated package must be approved before it runs (and an update replaces the running version
/// atomically). Every step is audited.
/// </summary>
public sealed class PluginPackageInstaller(
    PluginRuntime runtime,
    PluginTrustStore trust,
    ContextIndexDbContext db,
    IAuditLog audit,
    ILogger<PluginPackageInstaller> logger,
    FreePluginTermsStore? terms = null,
    ContextIndex.Core.Usage.FeatureUsageCounters? usage = null, Cloud.CloudStateStore? cloudState = null, IServiceProvider? services = null)
{
    public const string StagingFolder = ".staging";
    public const string TrashFolder = ".trash";

    /// <param name="acceptedFreeTermsVersion">
    /// The <see cref="FreePluginTerms.Version"/> the administrator accepted: required for a free plugin with free-plugin terms (manifest
    /// <c>pricing</c>); the acceptance is stored with the plugin's install record and audited.
    /// </param>
    /// <param name="source">upload or catalog (the install record).</param>
    /// <param name="licenseTermsVersion">The version of the ContextIndex Cloud's licence terms the free-plugin terms linked when they were
    /// accepted (recorded with the acceptance); null when none were shown.</param>
    public async Task<PluginInstallResult> InstallAsync(AccessScope scope, Stream upload, string? fileName,
        CancellationToken cancellationToken, string? acceptedFreeTermsVersion = null, string source = "upload", Cloud.CloudTestPackage? testPackage = null,
        string? licenseTermsVersion = null)
    {
        PluginAccess.EnsureAdministrator(scope);
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Installed);
        if (!runtime.Options.Enabled)
            throw new InvalidOperationException("Plugin loading is disabled (ContextIndex:Plugins:Enabled = false). Enable it in the deployment configuration first.");
        var name = CleanFileName(fileName);
        var policy = await trust.GetPolicyAsync(cancellationToken);
        var maxBytes = policy.MaxPackageSizeMegabytes * 1024L * 1024;
        var stagingRoot = Path.Combine(runtime.PluginsDirectory, StagingFolder);
        Directory.CreateDirectory(stagingRoot);
        HideOnWindows(stagingRoot);
        CleanUpOldEntries();
        var id = Guid.NewGuid().ToString("N");
        var archivePath = Path.Combine(stagingRoot, id + PluginPackageArchive.FileExtension);
        var extractTo = Path.Combine(stagingRoot, id);
        string packageHash;
        long packageSize;
        try
        {
            try
            {
                (packageHash, packageSize) = await CopyBoundedAsync(upload, archivePath, maxBytes, cancellationToken);
            }
            catch (PluginPackageException ex)
            {
                await RejectAsync(scope, name, null, ex.Message, cancellationToken);
                throw ValidationException.For("package", ex.Message);
            }
            await runtime.OperationGate.WaitAsync(cancellationToken);
            try
            {
                return await InstallStagedAsync(scope, name, archivePath, extractTo, packageHash, packageSize, acceptedFreeTermsVersion, source, testPackage,
                    cancellationToken, licenseTermsVersion);
            }
            finally
            {
                runtime.OperationGate.Release();
            }
        }
        finally
        {
            TryDelete(archivePath);
            TryDeleteDirectory(extractTo);
        }
    }

    private async Task<PluginInstallResult> InstallStagedAsync(AccessScope scope, string name, string archivePath, string extractTo, string packageHash,
        long packageSize, string? acceptedFreeTermsVersion, string source, Cloud.CloudTestPackage? testPackage, CancellationToken cancellationToken,
        string? licenseTermsVersion)
    {
        PackageContents contents;
        PluginManifest manifest;
        PluginPackageVerificationInfo verification;
        string mainAssembly;
        try
        {
            await using (var stream = File.OpenRead(archivePath))
            {
                contents = PluginPackageArchive.Read(stream, extractTo, new PackageLimits { MaxFileBytes = PluginPackageScanner.MaxFileBytes });
            }
            manifest = PluginPackageBuilder.ParseManifest(contents.Manifest);
            var lookup = await trust.LookupAsync(cancellationToken);
            verification = PluginPackageVerificationInfo.From(PackageSigner.Verify(contents.Signature, contents.Hashes, manifest.Id, manifest.Version, lookup));
            verification = runtime.IdentifyPublisher(verification)!;
            if (verification.State == PluginPackageVerificationInfo.Invalid)
                throw new PluginPackageException("The package signature is invalid - the package was modified after it was signed or the signature is damaged: " + verification.Detail);
            if (!runtime.AcceptsSigner(verification))
                throw new PluginPackageException(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired);
            // First-party plugins are released with every ContextIndex version under that same version, but any version installs while the
            // plugin API it needs is present and the signed catalog does not block it (revoked, withdrawn, below the minimum version).
            var compatibility = new PluginCompatibility(runtime.Options);
            if (compatibility.IsFirstParty(verification) && PluginCompatibility.FirstParty(manifest, runtime.Releases.Find(manifest.Id)) is { Compatible: false } blocked)
            {
                await PluginAccess.AuditAsync(audit, scope, "plugin.compatibility.blocked", $"{manifest.Id} {manifest.Version}", false,
                    $"{blocked.Code}: {blocked.Message} ({source}, {name})", cancellationToken);
                usage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "plugin-compatibility.blocked." + blocked.Code);
                throw new PluginPackageException(blocked.Message!);
            }
            var host = Core.Versioning.ProductInfo.Current;
            if (PluginManifestReader.CheckCompatibility(manifest, host.Semantic, host.IsDevelopmentBuild, PluginSdk.ApiVersion) is { } incompatible)
                throw new PluginPackageException("The plugin is not compatible with this ContextIndex: " + incompatible);
            // A free plugin with free-plugin terms: the administrator confirmed the terms before the install (catalog: before the download).
            if (FreePluginTerms.Required(manifest.Pricing) && acceptedFreeTermsVersion != FreePluginTerms.Version)
            {
                await RejectAsync(scope, name, packageHash, FreePluginTerms.Missing(manifest.Name), cancellationToken);
                throw ValidationException.For("acceptFreeTerms", FreePluginTerms.Missing(manifest.Name));
            }
            CheckDeclaredFiles(manifest, contents);
            mainAssembly = FindMainAssembly(manifest, contents, extractTo);
        }
        catch (PluginPackageException ex)
        {
            await RejectAsync(scope, name, packageHash, ex.Message, cancellationToken);
            throw ValidationException.For("package", ex.Message);
        }

        var pluginId = manifest.Id!;
        if (testPackage is not null)
        {
            if (cloudState is null || testPackage.PluginId != pluginId || testPackage.Version != manifest.Version)
                throw ValidationException.For("package", Core.Text.ServiceMessages.CloudDownloadUnknown);
            await cloudState.RememberTestPackageAsync(db, pluginId, contents.Hashes[mainAssembly], testPackage.ArtifactId, scope.DisplayName, cancellationToken);
        }
        var target = Path.Combine(runtime.PluginsDirectory, pluginId);
        string? previousVersion = null;
        var outcome = "installed";
        if (Directory.Exists(target))
        {
            var existingManifest = Path.Combine(target, PluginPackageArchive.ManifestFileName);
            PluginManifest? existing = null;
            try { existing = File.Exists(existingManifest) ? PluginPackageBuilder.ReadManifest(existingManifest) : null; }
            catch (PluginPackageException) { }
            if (existing?.Id != pluginId)
            {
                const string occupied = "The folder for this plugin id already exists in the plugins directory and does not contain this plugin. Remove it first.";
                await RejectAsync(scope, name, packageHash, occupied, cancellationToken);
                throw ValidationException.For("package", occupied);
            }
            previousVersion = existing.Version;
            if (SameFiles(target, contents))
            {
                await PluginAccess.AuditAsync(audit, scope, "plugin.package.unchanged", $"{pluginId} {manifest.Version}", true,
                    $"{name}: the installed files are identical (package sha256 {packageHash}).", cancellationToken);
                var installed = runtime.Scan().Packages.FirstOrDefault(p => p.RelativePath == pluginId + "/" + mainAssembly);
                return new PluginInstallResult("unchanged", pluginId, manifest.Version!, previousVersion, pluginId, pluginId + "/" + mainAssembly, installed?.Sha256,
                    installed?.ManifestSha256, verification, ApprovalRequired: true, "This exact package is already installed.", []);
            }
            outcome = "updated";
        }

        var trashRoot = Path.Combine(runtime.PluginsDirectory, TrashFolder);
        string? removed = null;
        if (previousVersion is not null)
        {
            Directory.CreateDirectory(trashRoot);
            HideOnWindows(trashRoot);
            removed = Path.Combine(trashRoot, pluginId + "-" + Guid.NewGuid().ToString("N")[..8]);
            // Loaded plugins hold no file handles (assemblies are loaded from verified bytes, native libraries from a private copy),
            // so the folder can be renamed while the previous version keeps running.
            Directory.Move(target, removed);
        }
        try
        {
            Directory.Move(extractTo, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (removed is not null) Directory.Move(removed, target);
            logger.LogError(ex, "Could not move the plugin package {Plugin} into place", pluginId);
            throw new InvalidOperationException($"The package could not be moved into the plugins directory ({ex.Message}); nothing was changed.", ex);
        }
        if (removed is not null) TryDeleteDirectory(removed);

        var warnings = new List<string>();
        if (FreePluginTerms.Required(manifest.Pricing))
        {
            var shownTerms = FreePluginTermsAcceptance.CleanLicenseTermsVersion(licenseTermsVersion);
            if (terms is not null)
                await terms.RecordAsync(new FreePluginTermsAcceptance(pluginId, manifest.Version!, FreePluginTerms.Version, FreePluginTerms.Text, scope.DisplayName, scope.UserId,
                    DateTimeOffset.UtcNow, source, packageHash, shownTerms), cancellationToken);
            await PluginAccess.AuditAsync(audit, scope, "plugin.free-terms.accepted", $"{pluginId} {manifest.Version}", true,
                $"Free-plugin terms version {FreePluginTerms.Version} accepted ({source}" + (shownTerms is null ? "" : $"; licence terms version {shownTerms} linked") +
                $"): {FreePluginTerms.Text}", cancellationToken);
        }
        var verdict = PluginPlatformCompatibility.Evaluate(manifest.Requirements, PluginHostPlatformProvider.Current());
        if (!verdict.Compatible) warnings.Add("The plugin does not fit this computer: " + string.Join(" ", verdict.Reasons));
        var scan = runtime.Scan();
        var relative = pluginId + "/" + mainAssembly;
        var package = scan.Packages.FirstOrDefault(p => p.RelativePath == relative);
        foreach (var other in scan.Packages.Where(p => p.RelativePath != relative && (p.Manifest?.Id ?? p.ExpectedPluginId) == pluginId))
            warnings.Add($"Another copy of this plugin is in the plugins directory ({other.RelativePath}); remove it so that only one version can be approved.");
        var active = runtime.Describe().Where(r => r.PluginId == pluginId && r.State == PluginRuntimeState.Active).ToList();
        await PluginAccess.AuditAsync(audit, scope, outcome == "updated" ? "plugin.package.updated" : "plugin.package.installed", $"{pluginId} {manifest.Version}", true,
            $"{name} ({packageSize} bytes, sha256 {packageHash}); {contents.Files.Count} file(s); " +
            (previousVersion is null ? "" : $"replaces {previousVersion}; ") +
            $"publisher: {verification.State}" + (verification.Publisher is null ? "" : $" '{verification.Publisher}'") + (verification.Fingerprint is null ? "" : $" ({verification.Fingerprint})") +
            "; awaiting approval", cancellationToken);
        // A free plugin needs a free licence for this computer: requested automatically now (no extra click); a failure is retried later. A
        // paid plugin with a basic level too, when the catalog offers that level's free licence (the requester checks the catalog).
        string? freeLicense = null;
        if (manifest.Pricing?.UsesFreeLicence(catalogOffersBasicLevel: true) == true && services?.GetService(typeof(IFreePluginLicenseRequester)) is IFreePluginLicenseRequester requester)
        {
            try { freeLicense = await requester.RequestAfterInstallAsync(scope, pluginId, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                freeLicense = "failed";
                logger.LogWarning(ex, "Requesting the free licence of {Plugin} after the install failed; it is retried automatically", pluginId);
            }
        }
        var message = outcome == "updated"
            ? active.Count > 0
                ? $"Version {manifest.Version} was installed. Version {string.Join(", ", active.Select(a => a.Version).Distinct())} stays active until you approve the update; approving switches without a restart."
                : $"Version {manifest.Version} replaced version {previousVersion}. Review and approve it to activate it."
            : $"{manifest.Name} {manifest.Version} was installed. Review and approve it to activate it.";
        return new PluginInstallResult(outcome, pluginId, manifest.Version!, previousVersion, pluginId, package?.RelativePath ?? relative,
            package?.Sha256, package?.ManifestSha256, verification, ApprovalRequired: true, message, warnings) { FreeLicense = freeLicense };
    }

    /// <summary>
    /// Removes an installed plugin: revokes its approvals, deactivates it (analyzer plugins immediately) and deletes its package
    /// folder. The plugin's data and its license stay; deleting them is a choice of <see cref="PluginUninstallService"/>.
    /// </summary>
    public Task<PluginActionResult> UninstallAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken) =>
        UninstallAsync(scope, pluginId, cancellationToken, null);

    /// <param name="whileRemoved">Runs after the removal while no other plugin operation can start (no reinstall in between).</param>
    internal async Task<PluginActionResult> UninstallAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken, Func<Task>? whileRemoved)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (string.IsNullOrWhiteSpace(pluginId) || pluginId.Length > 200) throw ValidationException.For("pluginId", "The plugin id is required.");
        using var notify = runtime.NotifyWhenDone(PluginChangeReasons.Uninstalled, pluginId);
        await runtime.OperationGate.WaitAsync(cancellationToken);
        try
        {
            var scan = runtime.Scan();
            var packages = scan.Packages.Where(p => (p.Manifest?.Id ?? p.ExpectedPluginId) == pluginId).ToList();
            var folders = packages.Select(p => p.RelativePath.Contains('/', StringComparison.Ordinal) ? p.RelativePath[..p.RelativePath.IndexOf('/', StringComparison.Ordinal)] : null).Distinct().ToList();
            if (folders.Contains(null))
                throw new InvalidOperationException("This plugin lies directly in the plugins directory (not in its own folder); remove its files manually.");
            var active = runtime.Describe().Where(r => r.PluginId == pluginId && r.State is PluginRuntimeState.Active or PluginRuntimeState.PendingRestart).ToList();
            if (packages.Count == 0 && active.Count == 0) throw new NotFoundException("No installed plugin has this id.");
            foreach (var folder in folders)
            {
                var others = scan.Packages.Where(p => p.RelativePath.StartsWith(folder + "/", StringComparison.Ordinal) && (p.Manifest?.Id ?? p.ExpectedPluginId) != pluginId).ToList();
                if (others.Count > 0) throw new InvalidOperationException($"The folder '{folder}' also contains other plugins ({others[0].RelativePath}); remove the files manually.");
            }

            var now = DateTimeOffset.UtcNow;
            var prefixes = folders.Select(f => f + "/").ToList();
            var hashes = packages.Select(p => p.Sha256).Concat(active.Select(a => a.Sha256)).ToHashSet(StringComparer.Ordinal);
            var approvals = (await db.PluginApprovals.Where(a => a.RevokedAt == null).ToListAsync(cancellationToken))
                .Where(a => a.PluginId == pluginId || hashes.Contains(a.Sha256) || prefixes.Any(p => a.RelativePath.StartsWith(p!, StringComparison.Ordinal))).ToList();
            foreach (var approval in approvals)
            {
                approval.RevokedAt = now;
                approval.RevokedBy = scope.DisplayName + " (uninstalled)";
            }
            await db.SaveChangesAsync(cancellationToken);

            var restart = false;
            foreach (var sha in hashes)
            {
                var deactivation = runtime.Deactivate(sha);
                restart |= deactivation.Outcome == PluginActivationOutcome.DeactivationRequiresRestart;
            }
            var trashRoot = Path.Combine(runtime.PluginsDirectory, TrashFolder);
            foreach (var folder in folders)
            {
                var source = Path.Combine(runtime.PluginsDirectory, folder!);
                if (!Directory.Exists(source)) continue;
                Directory.CreateDirectory(trashRoot);
                HideOnWindows(trashRoot);
                var removed = Path.Combine(trashRoot, folder + "-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.Move(source, removed);
                TryDeleteDirectory(removed);
            }
            var version = packages.FirstOrDefault()?.Manifest?.Version ?? packages.FirstOrDefault()?.Version ?? active.FirstOrDefault()?.Version;
            var message = restart
                ? "The plugin was removed. It contributes source connectors or embedding providers and stays active until ContextIndex is restarted."
                : "The plugin was removed and deactivated without a restart.";
            await PluginAccess.AuditAsync(audit, scope, "plugin.package.uninstalled", $"{pluginId} {version}", true,
                $"{message} Folder(s): {string.Join(", ", folders)}; {approvals.Count} approval(s) revoked.", cancellationToken);
            if (whileRemoved is not null) await whileRemoved();
            return new PluginActionResult(restart ? "restart-required" : "uninstalled", message, null, !restart && active.Count > 0);
        }
        finally
        {
            runtime.OperationGate.Release();
        }
    }

    /// <summary>A manifest that lists file hashes must list exactly the package files (the signature and the manifest excluded).</summary>
    private static void CheckDeclaredFiles(PluginManifest manifest, PackageContents contents)
    {
        if (manifest.Files.Count == 0) return;
        var actual = contents.Files.Where(f => f.Path != PluginPackageArchive.ManifestFileName).ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
        foreach (var declared in manifest.Files)
        {
            if (declared.Path is null || !actual.TryGetValue(declared.Path, out var hash)) throw new PluginPackageException($"The manifest lists '{declared.Path}', which is not in the package.");
            if (!string.Equals(hash, declared.Sha256, StringComparison.Ordinal)) throw new PluginPackageException($"'{declared.Path}' does not match the SHA-256 in the manifest.");
        }
        var extra = actual.Keys.Except(manifest.Files.Select(f => f.Path ?? ""), StringComparer.Ordinal).FirstOrDefault();
        if (extra is not null) throw new PluginPackageException($"'{extra}' is in the package but not listed in the manifest's files.");
    }

    /// <summary>Exactly one assembly with plugin entry points, at the package root, whose constant plugin id equals the manifest id.</summary>
    private static string FindMainAssembly(PluginManifest manifest, PackageContents contents, string directory)
    {
        var candidates = new List<(string Path, PluginMetadata Metadata)>();
        foreach (var file in contents.Files.Where(f => f.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            var metadata = PluginMetadataReader.TryRead(File.ReadAllBytes(Path.Combine(directory, file.Path.Replace('/', Path.DirectorySeparatorChar))));
            if (metadata is { EntryPoints.Count: > 0 }) candidates.Add((file.Path, metadata));
        }
        if (candidates.Count == 0) throw new PluginPackageException("The package contains no assembly with a public IContextIndexPlugin implementation.");
        if (candidates.Count > 1) throw new PluginPackageException($"The package contains more than one plugin assembly ({string.Join(", ", candidates.Select(c => c.Path))}); a package holds one plugin.");
        var (path, main) = candidates[0];
        if (path.Contains('/', StringComparison.Ordinal)) throw new PluginPackageException($"The plugin assembly '{path}' must be at the root of the package, next to the manifest.");
        var ids = main.EntryPoints.Select(e => e.Id).ToList();
        if (ids.Any(i => i is null))
            throw new PluginPackageException("The plugin's Id property must return a string constant (=> \"my-plugin\") so that ContextIndex can check it before running any code.");
        if (!ids.Contains(manifest.Id)) throw new PluginPackageException($"The plugin assembly's id ({string.Join(", ", ids)}) differs from the manifest id '{manifest.Id}'.");
        return path;
    }

    private static bool SameFiles(string directory, PackageContents contents)
    {
        try
        {
            var installed = PluginPackageArchive.HashDirectory(directory);
            var signature = Path.Combine(directory, PluginPackageArchive.SignatureFileName);
            var installedSignature = File.Exists(signature) ? File.ReadAllBytes(signature) : null;
            return installed.Count == contents.Files.Count
                   && installed.Zip(contents.Files).All(p => p.First.Path == p.Second.Path && p.First.Sha256 == p.Second.Sha256)
                   && (installedSignature is null ? contents.Signature is null : contents.Signature is not null && installedSignature.AsSpan().SequenceEqual(contents.Signature));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PluginPackageException)
        {
            return false;
        }
    }

    private static async Task<(string Hash, long Size)> CopyBoundedAsync(Stream upload, string path, long maxBytes, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await upload.ReadAsync(buffer, cancellationToken)) > 0)
        {
            size += read;
            if (size > maxBytes) throw new PluginPackageException($"The package is larger than {maxBytes / (1024 * 1024)} MB (ContextIndex:Plugins:MaxPackageSizeMegabytes).");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (size == 0) throw new PluginPackageException("The package is empty.");
        return (Convert.ToHexStringLower(hash.GetHashAndReset()), size);
    }

    private async Task RejectAsync(AccessScope scope, string name, string? packageHash, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await PluginAccess.AuditAsync(audit, scope, "plugin.package.rejected", name, false,
                (packageHash is null ? "" : $"sha256 {packageHash}: ") + reason, cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            logger.LogError(ex, "Could not audit the rejected plugin package {Package}", LogText.OneLine(name));
        }
    }

    private static string CleanFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? "") ?? "";
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length == 0 ? "(upload)" : name.Length > 200 ? name[..200] : name;
    }

    private static void HideOnWindows(string directory)
    {
        if (!OperatingSystem.IsWindows()) return;
        try { File.SetAttributes(directory, File.GetAttributes(directory) | FileAttributes.Hidden); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path) => Retry(() => { if (File.Exists(path)) File.Delete(path); });

    /// <summary>Deletes a directory; retries briefly because virus scanners may hold freshly written files open for a moment.</summary>
    internal static void TryDeleteDirectory(string path) => Retry(() => { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); });

    /// <summary>How long a deletion that still fails after the short retries keeps being retried in the background.</summary>
    internal static readonly TimeSpan BackgroundRetryWindow = TimeSpan.FromSeconds(30);

    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 5)
                {
                    // A scanner on a busy machine can hold a freshly extracted assembly longer: keep trying in the background for a while
                    // (never on the caller's thread); what is still left goes to the clean-up of the next installation (older than an hour).
                    _ = Task.Run(async () =>
                    {
                        var until = DateTime.UtcNow + BackgroundRetryWindow;
                        while (DateTime.UtcNow < until)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                            try { action(); return; }
                            catch (Exception retry) when (retry is IOException or UnauthorizedAccessException) { }
                        }
                    });
                    return;
                }
                Thread.Sleep(100 * attempt);
            }
        }
    }

    /// <summary>Removes leftovers of earlier installations (staging and removed package folders older than an hour).</summary>
    private void CleanUpOldEntries()
    {
        foreach (var folder in new[] { StagingFolder, TrashFolder })
        {
            var root = Path.Combine(runtime.PluginsDirectory, folder);
            if (!Directory.Exists(root)) continue;
            foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos().Where(e => e.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-1)))
            {
                if (entry is DirectoryInfo) TryDeleteDirectory(entry.FullName);
                else TryDelete(entry.FullName);
            }
        }
    }
}
