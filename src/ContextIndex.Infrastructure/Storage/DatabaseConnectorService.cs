// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Encrypts connector passwords with the installation's Data Protection key ring (same in every host).</summary>
public sealed class ConnectorSecretProtector(DataPaths paths, ContextIndexOptions options)
{
    private const string Purpose = "ContextIndex.DatabaseConnector.v1";
    private readonly Lazy<IDataProtector> protector = new(() =>
        DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose));

    public string Protect(string secret) => protector.Value.Protect(secret);

    public string Unprotect(string protectedSecret) => protector.Value.Unprotect(protectedSecret);
}

/// <summary>What administrators see of a connector profile: never a password or a connection string.</summary>
public sealed record DatabaseConnectorView
{
    public required Guid Id { get; init; }
    public required string ConnectorType { get; init; }
    public required string Name { get; init; }
    public required string Host { get; init; }
    public int Port { get; init; }
    public required string Username { get; init; }
    public bool HasPassword { get; init; }
    public string? RuntimeUsername { get; init; }
    public bool HasRuntimePassword { get; init; }
    public required string SslMode { get; init; }
    public required string CertificateValidation { get; init; }
    public string? RootCertificateFile { get; init; }
    public int ConnectTimeoutSeconds { get; init; }
    public int CommandTimeoutSeconds { get; init; }
    public required string MaintenanceDatabase { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string? CreatedBy { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public string? UpdatedBy { get; init; }
    public DateTimeOffset? LastTestedAt { get; init; }
    public bool? LastTestSucceeded { get; init; }
    public ConnectorTestReport? LastTest { get; init; }
    /// <summary>Project databases provisioned through this profile (active or kept after a migration).</summary>
    public int ProjectDatabaseCount { get; init; }
    /// <summary>Opaque optimistic-concurrency token; send it back when updating.</summary>
    public required string Version { get; init; }
}

/// <summary>Create or replace request. A blank password keeps the stored one on update.</summary>
public sealed record DatabaseConnectorRequest
{
    public string? Name { get; init; }
    public string? Host { get; init; }
    public int Port { get; init; } = 5432;
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string? RuntimeUsername { get; init; }
    public string? RuntimePassword { get; init; }
    /// <summary>Removes the runtime role (the provisioning role is then used for runtime access).</summary>
    public bool ClearRuntimeRole { get; init; }
    public string SslMode { get; init; } = ConnectorSslModes.Prefer;
    public string CertificateValidation { get; init; } = ConnectorCertificateValidation.Full;
    public string? RootCertificateFile { get; init; }
    public int ConnectTimeoutSeconds { get; init; } = 15;
    public int CommandTimeoutSeconds { get; init; } = 120;
    public string? MaintenanceDatabase { get; init; }
    /// <summary>Version from <see cref="DatabaseConnectorView.Version"/> (updates only).</summary>
    public string? Version { get; init; }
}

public sealed record DatabaseConnectorTestRequest
{
    /// <summary>Unsaved values to test; null tests the saved profile. A blank password uses the stored one.</summary>
    public DatabaseConnectorRequest? Draft { get; init; }
    /// <summary>Explicit authorization to create and remove a temporary database.</summary>
    public bool AllowProvisioningProbe { get; init; }
}

/// <summary>The profile already exists: only one profile per connector type is allowed.</summary>
public sealed class ConnectorAlreadyExistsException(string connectorType)
    : InvalidOperationException(ServiceMessages.Format(ServiceMessages.ConnectorExists, connectorType))
{
    public string ConnectorType { get; } = connectorType;
}

/// <summary>
/// The provisioning role of a PostgreSQL connection cannot create databases (no CREATEDB, no superuser). Every project can
/// get its own PostgreSQL database, so such a connection is not saved for first use, not made the default for new projects
/// and not selected as the management database (API: <c>409</c> problem with <c>code</c> <c>create-database-privilege-missing</c>).
/// </summary>
public sealed class CreateDatabasePrivilegeMissingException(string message, string role, ConnectorTestReport? report = null) : InvalidOperationException(message)
{
    /// <summary>The role that lacks the privilege.</summary>
    public string Role { get; } = role;

    /// <summary>The statement a database administrator runs to fix it.</summary>
    public string Fix => DatabaseConnectorService.GrantCreateDatabase(Role);

    /// <summary>The connection test that found it (connector profiles), or null (management database).</summary>
    public ConnectorTestReport? Report { get; } = report;
}

/// <summary>
/// Manages the single connection profile per external connector type (PostgreSQL). Administrators only; every change and
/// test is audited without secrets.
/// </summary>
public sealed partial class DatabaseConnectorService(
    ContextIndexDbContext db,
    ConnectorSecretProtector protector,
    IEnumerable<IDatabaseServerConnector> drivers,
    IAuditLog audit,
    DataPaths paths,
    StorageCatalog catalog,
    ILogger<DatabaseConnectorService> logger)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    [GeneratedRegex(@"^[A-Za-z0-9._\-]{1,253}$|^\[?[0-9A-Fa-f:.]{2,45}\]?$", RegexOptions.CultureInvariant)]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_.\-@$]{0,62}$", RegexOptions.CultureInvariant)]
    internal static partial Regex RolePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,63}$", RegexOptions.CultureInvariant)]
    internal static partial Regex DatabasePattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._\-]{0,200}\.(crt|pem|cer)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    internal static partial Regex CertificateFilePattern();

    /// <summary>The fix for a role without CREATEDB: <c>ALTER ROLE "name" CREATEDB;</c>.</summary>
    public static string GrantCreateDatabase(string role) => $"ALTER ROLE {QuoteRole(role)} CREATEDB;";

    /// <summary>The service message for a role without CREATEDB, with the fix.</summary>
    public static string CreateDatabaseRequired(string role) => ServiceMessages.Format(ServiceMessages.PgCreateDbRequired, role, QuoteRole(role));

    private static string QuoteRole(string role) => "\"" + role.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    public IReadOnlyList<string> SupportedTypes => drivers.Select(d => d.ConnectorType).Distinct(StringComparer.Ordinal).ToList();

    public bool IsSupported(string connectorType) => drivers.Any(d => d.ConnectorType == connectorType);

    public IDatabaseServerConnector Driver(string connectorType) =>
        drivers.FirstOrDefault(d => d.ConnectorType == connectorType)
        ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ConnectorTypeUnavailable, connectorType));

    /// <summary>Trusted root certificate files that may be selected (placed in the data directory's certificates folder).</summary>
    public IReadOnlyList<string> ListRootCertificates()
    {
        if (!Directory.Exists(paths.CertificatesDirectory)) return [];
        return Directory.EnumerateFiles(paths.CertificatesDirectory).Select(Path.GetFileName).OfType<string>()
            .Where(f => CertificateFilePattern().IsMatch(f)).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<DatabaseConnectorView?> GetAsync(AccessScope scope, string connectorType, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await db.DatabaseConnectors.AsNoTracking().FirstOrDefaultAsync(c => c.ConnectorType == connectorType, cancellationToken);
        return profile is null ? null : await ToViewAsync(profile, cancellationToken);
    }

    /// <summary>Decrypted settings for server-side use (provisioning, project database connections). Never returned to callers.</summary>
    public async Task<ConnectorSettings?> GetSettingsAsync(string connectorType, CancellationToken cancellationToken)
    {
        var profile = await db.DatabaseConnectors.AsNoTracking().FirstOrDefaultAsync(c => c.ConnectorType == connectorType, cancellationToken);
        return profile is null ? null : ToSettings(profile);
    }

    public async Task<ConnectorSettings?> GetSettingsAsync(Guid connectorId, CancellationToken cancellationToken)
    {
        var profile = await db.DatabaseConnectors.AsNoTracking().FirstOrDefaultAsync(c => c.Id == connectorId, cancellationToken);
        return profile is null ? null : ToSettings(profile);
    }

    public async Task<DatabaseConnectorView> CreateAsync(AccessScope scope, string connectorType, DatabaseConnectorRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        _ = Driver(connectorType);
        Validate(request, requirePassword: true);
        if (await db.DatabaseConnectors.AnyAsync(c => c.ConnectorType == connectorType, cancellationToken))
            throw new ConnectorAlreadyExistsException(connectorType);
        var profile = new DatabaseConnectorProfile
        {
            ConnectorType = connectorType, CreatedBy = scope.DisplayName, UpdatedBy = scope.DisplayName,
        };
        Apply(profile, request);
        // A new profile is only saved when its provisioning role is not known to lack CREATEDB (no project depends on it yet).
        Record(profile, await TestBeforeSaveAsync(scope, profile, inUse: false, cancellationToken));
        db.DatabaseConnectors.Add(profile);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique index on the connector type rejected a concurrent second profile.
            db.ChangeTracker.Clear();
            throw new ConnectorAlreadyExistsException(connectorType);
        }
        await AuditAsync(scope, "database-connector.created", connectorType, Describe(profile), cancellationToken);
        logger.LogInformation("Database connector {Type} created by {Actor} ({Server})", LogText.OneLine(connectorType), scope.DisplayName, ConnectorSettings.LogServer(profile.Host, profile.Port));
        return await ToViewAsync(profile, cancellationToken);
    }

    public async Task<DatabaseConnectorView> UpdateAsync(AccessScope scope, string connectorType, DatabaseConnectorRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await db.DatabaseConnectors.FirstOrDefaultAsync(c => c.ConnectorType == connectorType, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ConnectorProfileMissing, connectorType));
        if (request.Version is { Length: > 0 } version && !string.Equals(version, profile.Version.ToString("N"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(ServiceMessages.ConnectorChangedConcurrently);
        Validate(request, requirePassword: false);
        // Test the new values on a copy first: a refused change must not reach the tracked profile (the audit entry is saved
        // through the same context).
        var candidate = new DatabaseConnectorProfile
        {
            ConnectorType = profile.ConnectorType, ProtectedPassword = profile.ProtectedPassword, RuntimeUsername = profile.RuntimeUsername,
            ProtectedRuntimePassword = profile.ProtectedRuntimePassword,
        };
        Apply(candidate, request);
        var report = await TestBeforeSaveAsync(scope, candidate, await InUseAsync(profile.Id, cancellationToken), cancellationToken);
        var before = Describe(profile);
        Apply(profile, request);
        Record(profile, report);
        profile.UpdatedAt = DateTimeOffset.UtcNow;
        profile.UpdatedBy = scope.DisplayName;
        profile.Version = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException(ServiceMessages.ConnectorChangedConcurrently);
        }
        await AuditAsync(scope, "database-connector.updated", connectorType, $"{before} → {Describe(profile)}" +
            (string.IsNullOrEmpty(request.Password) ? "" : "; password changed") + (string.IsNullOrEmpty(request.RuntimePassword) ? "" : "; runtime password changed"),
            cancellationToken);
        catalog.Invalidate();
        return await ToViewAsync(profile, cancellationToken);
    }

    /// <summary>Removes the profile. Refused while project databases on the server are still in use (migrate them first).</summary>
    public async Task DeleteAsync(AccessScope scope, string connectorType, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profile = await db.DatabaseConnectors.FirstOrDefaultAsync(c => c.ConnectorType == connectorType, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ConnectorProfileMissing, connectorType));
        var inUse = await db.ProjectDatabases.Where(d => d.ConnectorId == profile.Id &&
                (d.State == ProjectDatabaseStates.Active || d.State == ProjectDatabaseStates.Provisioning || d.State == ProjectDatabaseStates.Preparing))
            .Select(d => d.ProjectId).ToListAsync(cancellationToken);
        if (inUse.Count > 0)
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ConnectorInUse, inUse.Count, string.Join(", ", inUse.Take(10))));
        db.DatabaseConnectors.Remove(profile);
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "database-connector.removed", connectorType, Describe(profile), cancellationToken);
    }

    /// <summary>
    /// Tests the values that are about to be saved. A provisioning role that signed in but cannot create databases is refused
    /// (<see cref="CreateDatabasePrivilegeMissingException"/>) unless project databases already depend on the profile: then the
    /// change is saved (it may be the fix for their runtime access) and the profile stays marked as unable to provision. An
    /// unreachable server is saved with its failed test; provisioning tests the server again anyway.
    /// </summary>
    private async Task<ConnectorTestReport> TestBeforeSaveAsync(AccessScope scope, DatabaseConnectorProfile candidate, bool inUse, CancellationToken cancellationToken)
    {
        var settings = ToSettings(candidate);
        var report = await Driver(candidate.ConnectorType).TestAsync(settings, new ConnectorTestOptions(), cancellationToken) with { Trigger = ConnectorTestTriggers.Save };
        if (report.LacksCreateDatabase && !inUse)
        {
            await AuditAsync(scope, "database-connector.save-refused", candidate.ConnectorType,
                $"{settings}; " + string.Join(", ", report.Checks.Select(c => $"{c.Id}={c.Status}")), cancellationToken);
            logger.LogInformation("Database connector {Type} not saved: {Role} cannot create databases", LogText.OneLine(candidate.ConnectorType), ConnectorSettings.LogName(candidate.Username));
            throw new CreateDatabasePrivilegeMissingException(
                ServiceMessages.Format(ServiceMessages.ConnectorNotSaved, CreateDatabaseRequired(candidate.Username)), candidate.Username, report);
        }
        return report;
    }

    /// <summary>Project databases (active or being created) that use the profile.</summary>
    private Task<bool> InUseAsync(Guid connectorId, CancellationToken cancellationToken) =>
        db.ProjectDatabases.AnyAsync(d => d.ConnectorId == connectorId &&
            (d.State == ProjectDatabaseStates.Active || d.State == ProjectDatabaseStates.Provisioning || d.State == ProjectDatabaseStates.Preparing), cancellationToken);

    /// <summary>Stores a test of the profile's current values as its last check (time, result, checks; never secrets).</summary>
    internal static void Record(DatabaseConnectorProfile profile, ConnectorTestReport report)
    {
        profile.LastTestedAt = report.TestedAt;
        profile.LastTestSucceeded = report.CanProvision;
        profile.LastTestJson = JsonSerializer.Serialize(report, Json);
    }

    /// <summary>
    /// Before PostgreSQL becomes the default for new projects: a profile must exist and its provisioning role must not lack
    /// CREATEDB (tested now; the result is stored as the profile's last check). An unreachable server does not block the
    /// default: provisioning tests the server again for every new project.
    /// </summary>
    public async Task EnsureUsableForNewProjectsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!IsSupported(ConnectorTypes.PostgreSql))
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.StorageDefaultPostgresRefused, ServiceMessages.StoragePostgresNotInBuild));
        var profile = await db.DatabaseConnectors.FirstOrDefaultAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken)
            ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.StorageDefaultPostgresRefused, ServiceMessages.StoragePostgresNotConfigured));
        var report = await Driver(ConnectorTypes.PostgreSql).TestAsync(ToSettings(profile), new ConnectorTestOptions(), cancellationToken)
            with { Trigger = ConnectorTestTriggers.Manual };
        Record(profile, report);
        await db.SaveChangesAsync(cancellationToken);
        if (report.LacksCreateDatabase)
            throw new CreateDatabasePrivilegeMissingException(
                ServiceMessages.Format(ServiceMessages.StorageDefaultPostgresRefused, CreateDatabaseRequired(profile.Username)), profile.Username, report);
    }

    public async Task<ConnectorTestReport> TestAsync(AccessScope scope, string connectorType, DatabaseConnectorTestRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var driver = Driver(connectorType);
        var profile = await db.DatabaseConnectors.FirstOrDefaultAsync(c => c.ConnectorType == connectorType, cancellationToken);
        ConnectorSettings settings;
        if (request.Draft is { } draft)
        {
            Validate(draft, requirePassword: profile is null);
            var candidate = new DatabaseConnectorProfile
            {
                ProtectedPassword = profile?.ProtectedPassword ?? "", RuntimeUsername = profile?.RuntimeUsername, ProtectedRuntimePassword = profile?.ProtectedRuntimePassword,
            };
            Apply(candidate, draft);
            settings = ToSettings(candidate);
        }
        else
        {
            settings = profile is null ? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ConnectorProfileMissing, connectorType)) : ToSettings(profile);
        }
        var databases = profile is null ? [] : await db.ProjectDatabases.AsNoTracking()
            .Where(d => d.ConnectorId == profile.Id && d.State == ProjectDatabaseStates.Active).Select(d => d.Location).ToListAsync(cancellationToken);
        var report = await driver.TestAsync(settings, new ConnectorTestOptions { AllowProvisioningProbe = request.AllowProvisioningProbe, ProjectDatabases = databases },
            cancellationToken) with { Trigger = ConnectorTestTriggers.Manual };
        // Only a test of the saved profile updates its stored status.
        if (profile is not null && request.Draft is null)
        {
            Record(profile, report);
            await db.SaveChangesAsync(cancellationToken);
        }
        await AuditAsync(scope, request.AllowProvisioningProbe ? "database-connector.tested-with-probe" : "database-connector.tested", connectorType,
            $"{settings}; " + string.Join(", ", report.Checks.Select(c => $"{c.Id}={c.Status}")), cancellationToken);
        return report;
    }

    /// <summary>
    /// First-run setup only (no administrator exists yet; the caller checks that): validates and tests unsaved PostgreSQL values
    /// without a saved profile. The server is not modified. Returns the report and the decrypted settings for server-side use.
    /// </summary>
    public async Task<(ConnectorTestReport Report, ConnectorSettings Settings)> TestForFirstRunAsync(DatabaseConnectorRequest request, CancellationToken cancellationToken)
    {
        var driver = Driver(ConnectorTypes.PostgreSql);
        Validate(request, requirePassword: true);
        var candidate = new DatabaseConnectorProfile { ConnectorType = ConnectorTypes.PostgreSql };
        Apply(candidate, request);
        var settings = ToSettings(candidate);
        var report = await driver.TestAsync(settings, new ConnectorTestOptions(), cancellationToken) with { Trigger = ConnectorTestTriggers.Manual };
        return (report, settings);
    }

    /// <summary>
    /// Connection string of a management database on the server of the saved profile (provisioning role: the migrations need
    /// DDL rights), built on the server with the stored password. Administrators only; for testing and saving the management
    /// database selection — never send it to a browser or API client.
    /// </summary>
    public async Task<string> ManagementConnectionStringAsync(AccessScope scope, string connectorType, string? databaseName, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var name = databaseName?.Trim();
        if (string.IsNullOrEmpty(name) || !DatabasePattern().IsMatch(name))
            throw ValidationException.For("databaseName", ServiceMessages.ConnectorDatabaseNameInvalid);
        var settings = await GetSettingsAsync(connectorType, cancellationToken)
            ?? throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ConnectorProfileMissing, connectorType));
        return Driver(connectorType).OwnerConnectionString(settings, name);
    }

    /// <summary>Tests the saved profile without an administrator scope (provisioning preflight); not audited separately.</summary>
    public async Task<ConnectorTestReport?> PreflightAsync(string connectorType, CancellationToken cancellationToken)
    {
        if (!IsSupported(connectorType)) return null;
        var settings = await GetSettingsAsync(connectorType, cancellationToken);
        return settings is null ? null : await Driver(connectorType).TestAsync(settings, new ConnectorTestOptions(), cancellationToken);
    }

    public ConnectorSettings ToSettings(DatabaseConnectorProfile profile) => new()
    {
        Host = profile.Host, Port = profile.Port, Username = profile.Username,
        Password = string.IsNullOrEmpty(profile.ProtectedPassword) ? "" : protector.Unprotect(profile.ProtectedPassword),
        RuntimeUsername = string.IsNullOrWhiteSpace(profile.RuntimeUsername) ? null : profile.RuntimeUsername,
        RuntimePassword = string.IsNullOrEmpty(profile.ProtectedRuntimePassword) ? null : protector.Unprotect(profile.ProtectedRuntimePassword),
        SslMode = profile.SslMode, CertificateValidation = profile.CertificateValidation,
        RootCertificatePath = profile.RootCertificateFile is { Length: > 0 } file ? Path.Combine(paths.CertificatesDirectory, file) : null,
        ConnectTimeoutSeconds = profile.ConnectTimeoutSeconds, CommandTimeoutSeconds = profile.CommandTimeoutSeconds,
        MaintenanceDatabase = profile.MaintenanceDatabase,
    };

    private void Apply(DatabaseConnectorProfile profile, DatabaseConnectorRequest request)
    {
        profile.Name = string.IsNullOrWhiteSpace(request.Name) ? "PostgreSQL" : request.Name.Trim();
        profile.Host = request.Host!.Trim();
        profile.Port = request.Port;
        profile.Username = request.Username!.Trim();
        if (!string.IsNullOrEmpty(request.Password)) profile.ProtectedPassword = protector.Protect(request.Password);
        if (request.ClearRuntimeRole)
        {
            profile.RuntimeUsername = null;
            profile.ProtectedRuntimePassword = null;
        }
        else if (!string.IsNullOrWhiteSpace(request.RuntimeUsername))
        {
            var changedRole = !string.Equals(profile.RuntimeUsername, request.RuntimeUsername.Trim(), StringComparison.Ordinal);
            profile.RuntimeUsername = request.RuntimeUsername.Trim();
            if (!string.IsNullOrEmpty(request.RuntimePassword)) profile.ProtectedRuntimePassword = protector.Protect(request.RuntimePassword);
            else if (changedRole) profile.ProtectedRuntimePassword = null;
        }
        profile.SslMode = request.SslMode;
        profile.CertificateValidation = request.CertificateValidation;
        profile.RootCertificateFile = string.IsNullOrWhiteSpace(request.RootCertificateFile) ? null : request.RootCertificateFile.Trim();
        profile.ConnectTimeoutSeconds = request.ConnectTimeoutSeconds;
        profile.CommandTimeoutSeconds = request.CommandTimeoutSeconds;
        profile.MaintenanceDatabase = string.IsNullOrWhiteSpace(request.MaintenanceDatabase) ? "postgres" : request.MaintenanceDatabase.Trim();
    }

    private void Validate(DatabaseConnectorRequest request, bool requirePassword)
    {
        var errors = new Dictionary<string, string[]>();
        void Error(string field, string message) => errors[field] = [message];
        if (string.IsNullOrWhiteSpace(request.Host) || !HostPattern().IsMatch(request.Host.Trim())) Error("host", ServiceMessages.ConnectorHostInvalid);
        if (request.Port is < 1 or > 65535) Error("port", ServiceMessages.ConnectorPortRange);
        if (string.IsNullOrWhiteSpace(request.Username) || !RolePattern().IsMatch(request.Username.Trim())) Error("username", ServiceMessages.ConnectorRoleInvalid);
        if (requirePassword && string.IsNullOrEmpty(request.Password)) Error("password", ServiceMessages.ConnectorPasswordRequired);
        if (request.Password is { Length: > 1024 }) Error("password", ServiceMessages.ConnectorPasswordTooLong);
        if (!string.IsNullOrWhiteSpace(request.RuntimeUsername))
        {
            if (!RolePattern().IsMatch(request.RuntimeUsername.Trim())) Error("runtimeUsername", ServiceMessages.ConnectorRoleInvalid);
            else if (string.Equals(request.RuntimeUsername.Trim(), request.Username?.Trim(), StringComparison.Ordinal))
                Error("runtimeUsername", ServiceMessages.ConnectorRuntimeRoleSame);
        }
        if (request.RuntimePassword is { Length: > 1024 }) Error("runtimePassword", ServiceMessages.ConnectorPasswordTooLong);
        if (!ConnectorSslModes.All.Contains(request.SslMode)) Error("sslMode", ServiceMessages.ConnectorTlsModeInvalid);
        if (!ConnectorCertificateValidation.All.Contains(request.CertificateValidation)) Error("certificateValidation", ServiceMessages.ConnectorValidationInvalid);
        if (!string.IsNullOrWhiteSpace(request.RootCertificateFile))
        {
            var file = request.RootCertificateFile.Trim();
            if (!CertificateFilePattern().IsMatch(file) || !File.Exists(Path.Combine(paths.CertificatesDirectory, file)))
                Error("rootCertificateFile", ServiceMessages.ConnectorCertificateMissing);
        }
        if (request.ConnectTimeoutSeconds is < 1 or > 300) Error("connectTimeoutSeconds", ServiceMessages.ConnectorConnectTimeoutRange);
        if (request.CommandTimeoutSeconds is < 1 or > 3600) Error("commandTimeoutSeconds", ServiceMessages.ConnectorCommandTimeoutRange);
        if (!string.IsNullOrWhiteSpace(request.MaintenanceDatabase) && !DatabasePattern().IsMatch(request.MaintenanceDatabase.Trim()))
            Error("maintenanceDatabase", ServiceMessages.ConnectorDatabaseNameInvalid);
        if (request.Name is { Length: > 100 }) Error("name", ServiceMessages.ConnectorNameTooLong);
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private async Task<DatabaseConnectorView> ToViewAsync(DatabaseConnectorProfile profile, CancellationToken cancellationToken)
    {
        ConnectorTestReport? last = null;
        if (profile.LastTestJson is { Length: > 0 } json)
        {
            try
            {
                last = JsonSerializer.Deserialize<ConnectorTestReport>(json, Json);
            }
            catch (JsonException)
            {
                last = null;
            }
        }
        var count = await db.ProjectDatabases.CountAsync(d => d.ConnectorId == profile.Id && d.State != ProjectDatabaseStates.Deleted
                                                              && d.State != ProjectDatabaseStates.Failed, cancellationToken);
        return new DatabaseConnectorView
        {
            Id = profile.Id, ConnectorType = profile.ConnectorType, Name = profile.Name, Host = profile.Host, Port = profile.Port, Username = profile.Username,
            HasPassword = !string.IsNullOrEmpty(profile.ProtectedPassword), RuntimeUsername = profile.RuntimeUsername,
            HasRuntimePassword = !string.IsNullOrEmpty(profile.ProtectedRuntimePassword), SslMode = profile.SslMode,
            CertificateValidation = profile.CertificateValidation, RootCertificateFile = profile.RootCertificateFile,
            ConnectTimeoutSeconds = profile.ConnectTimeoutSeconds, CommandTimeoutSeconds = profile.CommandTimeoutSeconds,
            MaintenanceDatabase = profile.MaintenanceDatabase, CreatedAt = profile.CreatedAt, CreatedBy = profile.CreatedBy, UpdatedAt = profile.UpdatedAt,
            UpdatedBy = profile.UpdatedBy, LastTestedAt = profile.LastTestedAt, LastTestSucceeded = profile.LastTestSucceeded, LastTest = last,
            ProjectDatabaseCount = count, Version = profile.Version.ToString("N"),
        };
    }

    private static string Describe(DatabaseConnectorProfile p) =>
        $"{p.Username}@{p.Host}:{p.Port}, runtime role {(string.IsNullOrEmpty(p.RuntimeUsername) ? "none" : p.RuntimeUsername)}, tls {p.SslMode}/{p.CertificateValidation}" +
        (p.RootCertificateFile is null ? "" : $", root {p.RootCertificateFile}");

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey)
            throw new AccessDeniedException(ServiceMessages.ConnectorAdministratorRequired);
    }

    private Task AuditAsync(AccessScope scope, string action, string target, string details, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Details = Truncate(details, 2000) },
            cancellationToken);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
