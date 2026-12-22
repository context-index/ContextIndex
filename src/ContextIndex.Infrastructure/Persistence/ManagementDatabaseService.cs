// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>A management database to test or select (Administration → Database, <c>/api/v1/admin/database</c>).</summary>
public sealed record ManagementDatabaseRequest
{
    /// <summary><c>sqlite</c> or <c>postgresql</c>.</summary>
    public string? Provider { get; init; }
    /// <summary>PostgreSQL: build the connection from the saved connection (Administration → Database connections).</summary>
    public bool UseSavedConnection { get; init; }
    /// <summary>With <see cref="UseSavedConnection"/>: the management database on that server (created by the migrations).</summary>
    public string? DatabaseName { get; init; }
    /// <summary>Without <see cref="UseSavedConnection"/>: the connection string (SQLite: empty = the default file in the data directory).</summary>
    public string? ConnectionString { get; init; }
}

/// <summary>Result of a management database connection test. Never contains a connection string or password.</summary>
/// <param name="Success">The database can be used: reachable, supported and, for PostgreSQL, the role can create databases.</param>
/// <param name="Message">What the provider found (English).</param>
/// <param name="CanCreateDatabases">PostgreSQL: whether the role has CREATEDB or superuser; null when unknown or not applicable.</param>
/// <param name="Privilege">PostgreSQL: the CREATEDB finding as a service message (with the fix when the right is missing).</param>
public sealed record ManagementDatabaseTestResult(bool Success, string Message, bool? CanCreateDatabases, string? Privilege)
{
    /// <summary>PostgreSQL: read-only facts about the server for the pgvector setup guide; null when the server could not be read.</summary>
    public PostgresSetupFacts? SetupFacts { get; init; }
    /// <summary>PostgreSQL: why pgvector blocks the database (<see cref="PgvectorIssues"/>), or null.</summary>
    public string? PgvectorIssue { get; init; }
}

/// <summary>The management database in use and a selection waiting for a restart (no connection strings).</summary>
public sealed record ManagementDatabaseView
{
    public required string Provider { get; init; }
    /// <summary><c>configuration</c>, <c>database.json</c> (an administrator's selection) or <c>default</c>.</summary>
    public required string Source { get; init; }
    /// <summary>Set by configuration (appsettings or environment variables): cannot be changed here.</summary>
    public bool LockedByConfiguration { get; init; }
    public string? PendingProvider { get; init; }
    public DateTimeOffset? PendingSavedAt { get; init; }
    public string? PendingSavedBy { get; init; }
    /// <summary>A saved selection takes effect after a restart; the new database starts empty (nothing is migrated).</summary>
    public bool RestartRequired { get; init; }
}

/// <summary>
/// Tests and saves the management database selection. Switching it does not move users, settings, API keys, projects or
/// history: the new database starts empty after a restart. A PostgreSQL role that cannot create databases is refused
/// (<see cref="CreateDatabasePrivilegeMissingException"/>), because each project can get its own PostgreSQL database.
/// Interactive administrators only; every saved selection is audited without secrets.
/// </summary>
public sealed class ManagementDatabaseService(
    EffectiveDatabase database,
    IReadOnlyList<IDatabaseProviderModule> providers,
    DataPaths paths,
    ContextIndexOptions options,
    DatabaseConnectorService connectors,
    IAuditLog audit)
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

    public static string ProviderId(DatabaseProvider provider) => provider == DatabaseProvider.PostgreSql ? "postgresql" : "sqlite";

    public ManagementDatabaseView Get(AccessScope scope)
    {
        RequireAdministrator(scope);
        var pending = DatabaseBootstrap.ReadSelection(paths);
        return new ManagementDatabaseView
        {
            Provider = ProviderId(database.Provider), Source = database.Source, LockedByConfiguration = database.LockedByConfiguration,
            PendingProvider = pending is null ? null : ProviderId(pending.Provider), PendingSavedAt = pending?.SavedAt, PendingSavedBy = pending?.SavedBy,
            RestartRequired = pending is not null && (pending.Provider != database.Provider || database.Source != "database.json"),
        };
    }

    public async Task<ManagementDatabaseTestResult> TestAsync(AccessScope scope, ManagementDatabaseRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var (module, connectionString, refusal) = await ResolveAsync(scope, request, cancellationToken);
        // A refused connection string is never opened: the test fails with the reason (audited without the string).
        if (refusal is not null) return await AuditTestAsync(scope, module.Provider, new ManagementDatabaseTestResult(false, refusal, null, null), cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TestTimeout);
        var (success, message) = await module.TestConnectionAsync(connectionString, paths, timeout.Token);
        if (module.Provider != DatabaseProvider.PostgreSql) return await AuditTestAsync(scope, module.Provider, new ManagementDatabaseTestResult(success, message, null, null), cancellationToken);
        // Reported also when another check failed (for example pgvector), so every fix is shown at once.
        var privileges = await module.GetRolePrivilegesAsync(connectionString, timeout.Token);
        // Only for a server that answered (an unreachable one would wait for another connection timeout).
        var facts = privileges is null ? null : await module.GetSetupFactsAsync(connectionString, timeout.Token);
        var result = privileges switch
        {
            null => new ManagementDatabaseTestResult(success, message, null, null),
            { CanCreateDatabases: true } => new ManagementDatabaseTestResult(success, message, true,
                ServiceMessages.Format(ServiceMessages.PgCreateDbConfirmed, privileges.Role)),
            _ => new ManagementDatabaseTestResult(false, message, false, DatabaseConnectorService.CreateDatabaseRequired(privileges.Role)),
        };
        return await AuditTestAsync(scope, module.Provider, result with { SetupFacts = facts, PgvectorIssue = PgvectorIssueOf(success, facts) }, cancellationToken);
    }

    /// <summary>A connection test reaches another server with credentials: audited with its outcome (never the connection string).</summary>
    private async Task<ManagementDatabaseTestResult> AuditTestAsync(AccessScope scope, DatabaseProvider provider, ManagementDatabaseTestResult result,
        CancellationToken cancellationToken)
    {
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "database.connection-tested", Target = provider.ToString(), Success = result.Success,
            Details = "management database" + (result.CanCreateDatabases is { } create ? $"; can create databases: {(create ? "yes" : "no")}" : "") +
                      (result.PgvectorIssue is { } issue ? "; pgvector: " + issue : "") + (result.Success ? "" : "; " + result.Message),
        }, cancellationToken);
        return result;
    }

    /// <summary>
    /// Why pgvector blocks a management database: not installed on the server, or installed but the provider's test could not
    /// enable it (a supported server, a role that is no superuser).
    /// </summary>
    internal static string? PgvectorIssueOf(bool providerTestSucceeded, PostgresSetupFacts? facts) => facts switch
    {
        null => null,
        { PgvectorStatus: PgvectorStatuses.Missing } => PgvectorIssues.Missing,
        { Superuser: false, MajorVersion: >= 13 } when !providerTestSucceeded => PgvectorIssues.NotInstallable,
        _ => null,
    };

    /// <summary>
    /// Saves the selection (encrypted in <c>database.json</c>; takes effect after a restart). PostgreSQL: refused when the role
    /// signed in and cannot create databases. An unreachable server is not refused here (the restart reports it).
    /// </summary>
    public async Task<ManagementDatabaseView> SaveAsync(AccessScope scope, ManagementDatabaseRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (database.LockedByConfiguration) throw new InvalidOperationException(ServiceMessages.ManagementDatabaseLocked);
        var (module, connectionString, refusal) = await ResolveAsync(scope, request, cancellationToken);
        if (refusal is not null)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "database.selection-refused", Target = module.Provider.ToString(),
                Details = refusal,
            }, cancellationToken);
            throw ValidationException.For("connectionString", refusal);
        }
        if (module.Provider == DatabaseProvider.PostgreSql)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TestTimeout);
            if (await module.GetRolePrivilegesAsync(connectionString, timeout.Token) is { CanCreateDatabases: false } privileges)
            {
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "database.selection-refused", Target = module.Provider.ToString(),
                    Details = $"Role '{privileges.Role}' cannot create databases (CREATEDB).",
                }, cancellationToken);
                throw new CreateDatabasePrivilegeMissingException(
                    ServiceMessages.Format(ServiceMessages.ManagementDatabaseNotSaved, DatabaseConnectorService.CreateDatabaseRequired(privileges.Role)), privileges.Role);
            }
        }
        // The SQLite default file is stored as "no connection string" (resolved against the data directory at start).
        var stored = request.UseSavedConnection || !string.IsNullOrWhiteSpace(request.ConnectionString) ? connectionString : null;
        DatabaseBootstrap.SaveSelection(paths, module.Provider, stored, scope.DisplayName, options.DataProtection);
        var server = request.UseSavedConnection && await connectors.GetAsync(scope, ConnectorTypes.PostgreSql, cancellationToken) is { } profile
            ? $"Saved connection {profile.Username}@{profile.Host}:{profile.Port}/{request.DatabaseName?.Trim()}. " : "";
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "database.selection-saved", Target = module.Provider.ToString(),
            Details = server + $"Previous: {database.Provider}. Takes effect after a restart; the new management database starts empty (nothing is migrated).",
        }, cancellationToken);
        return Get(scope);
    }

    /// <summary>
    /// The provider and the connection string to test or save. An entered string is checked by the provider and replaced by the string
    /// rebuilt from the checked values (SQLite: only a file directly in the data directory; PostgreSQL: one host and the documented
    /// keywords); <c>Refusal</c> says why it was refused.
    /// </summary>
    private async Task<(IDatabaseProviderModule Module, string ConnectionString, string? Refusal)> ResolveAsync(AccessScope scope,
        ManagementDatabaseRequest request, CancellationToken cancellationToken)
    {
        var provider = request.Provider?.Trim().ToLowerInvariant() switch
        {
            "sqlite" => DatabaseProvider.Sqlite,
            "postgresql" or "postgres" => DatabaseProvider.PostgreSql,
            _ => throw ValidationException.For("provider", ServiceMessages.Format(ServiceMessages.ManagementDatabaseProviderUnknown, request.Provider ?? "")),
        };
        var module = providers.FirstOrDefault(p => p.Provider == provider)
            ?? throw ValidationException.For("provider", ServiceMessages.Format(ServiceMessages.StorageProviderNotInBuild, provider));
        if (request.UseSavedConnection)
        {
            if (provider != DatabaseProvider.PostgreSql) throw ValidationException.For("useSavedConnection", ServiceMessages.ManagementSavedConnectionPostgresOnly);
            // Built on the server from the saved profile; the password never reaches the caller.
            return (module, await connectors.ManagementConnectionStringAsync(scope, ConnectorTypes.PostgreSql, request.DatabaseName, cancellationToken), null);
        }
        var connectionString = string.IsNullOrWhiteSpace(request.ConnectionString) ? module.DefaultConnectionString(paths) : request.ConnectionString.Trim();
        if (string.IsNullOrWhiteSpace(connectionString)) throw ValidationException.For("connectionString", ServiceMessages.ManagementConnectionStringRequired);
        var checkedString = module.CheckEnteredConnectionString(connectionString, paths);
        return checkedString.ConnectionString is { } accepted ? (module, accepted, null) : (module, "", checkedString.Refusal);
    }

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}
