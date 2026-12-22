// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>The PostgreSQL server chosen in the first-run setup (before the administrator account exists).</summary>
public sealed record FirstRunPostgresRequest
{
    public string? Host { get; init; }
    public int Port { get; init; } = 5432;
    public string? Username { get; init; }
    public string? Password { get; init; }
    /// <summary>The management database (created by the migrations when it does not exist).</summary>
    public string? DatabaseName { get; init; } = "contextindex";
    /// <summary><see cref="ConnectorSslModes"/>: disable, prefer or require (require validates certificate and host name).</summary>
    public string? SslMode { get; init; } = ConnectorSslModes.Prefer;
}

/// <summary>Outcome of choosing PostgreSQL in the first-run setup: the checks, and whether the selection was saved.</summary>
public sealed record FirstRunDatabaseResult(bool Saved, ConnectorTestReport Report);

/// <summary>
/// The database step of the first-run setup. SQLite is the default and needs no input. PostgreSQL is only accepted when the
/// connection checks pass — connectivity, authentication, version, CREATEDB (each project can get its own database) and
/// pgvector — and is then saved exactly like Administration → Database (encrypted <c>database.json</c>). The same values are
/// kept, encrypted with the installation's Data Protection keys, until the restarted host has created the management database
/// and stored them as the saved PostgreSQL connection (<see cref="FirstRunConnectorImport"/>), so project databases can be
/// provisioned without entering the server twice. A provider set by configuration wins and cannot be changed here.
/// <para>Callers (the setup endpoints) must only use this while setup is required (no user exists yet).</para>
/// </summary>
public sealed partial class FirstRunDatabaseSetup(
    DatabaseConnectorService connectors,
    EffectiveDatabase database,
    DataPaths paths,
    ContextIndexOptions options,
    IAuditLog audit,
    ILogger<FirstRunDatabaseSetup> logger)
{
    private const string Purpose = "ContextIndex.FirstRunConnector.v1";
    private const string Actor = "setup";

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatabasePattern();

    /// <summary>File with the encrypted connection values waiting for the restart.</summary>
    public static string PendingConnectorFile(DataPaths paths) => Path.Combine(paths.DataDirectory, "setup-connector.json");

    /// <summary>The database is set by configuration (appsettings or environment variables).</summary>
    public bool LockedByConfiguration => database.LockedByConfiguration;

    public DatabaseProvider CurrentProvider => database.Provider;

    public bool PostgresAvailable => connectors.IsSupported(ConnectorTypes.PostgreSql);

    /// <summary>Tests the values without saving anything. The server is not modified.</summary>
    public async Task<ConnectorTestReport> TestAsync(FirstRunPostgresRequest request, CancellationToken cancellationToken)
    {
        ValidateDatabaseName(request.DatabaseName);
        var report = (await connectors.TestForFirstRunAsync(ToConnector(request), cancellationToken)).Report;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = Actor, Action = "database.connection-tested", Target = DatabaseProvider.PostgreSql.ToString(), Success = report.CanProvision,
            Details = "first-run setup; " + string.Join(", ", report.Checks.Select(c => $"{c.Id}={c.Status}")),
        }, cancellationToken);
        return report;
    }

    /// <summary>Saves PostgreSQL as the management database when every check passes; otherwise nothing is saved.</summary>
    public async Task<FirstRunDatabaseResult> UsePostgresAsync(FirstRunPostgresRequest request, CancellationToken cancellationToken)
    {
        if (database.LockedByConfiguration) throw new InvalidOperationException(ServiceMessages.ManagementDatabaseLocked);
        var name = ValidateDatabaseName(request.DatabaseName);
        var connector = ToConnector(request);
        var (report, settings) = await connectors.TestForFirstRunAsync(connector, cancellationToken);
        if (!report.CanProvision)
        {
            logger.LogInformation("First-run setup: PostgreSQL {Server} was not selected: {Checks}", settings.ToString(),
                string.Join(", ", report.Checks.Select(c => $"{c.Id}={c.Status}")));
            return new FirstRunDatabaseResult(false, report);
        }
        // The provisioning role owns the management database too (the migrations need DDL rights), as with a saved connection.
        var connectionString = connectors.Driver(ConnectorTypes.PostgreSql).OwnerConnectionString(settings, name);
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.PostgreSql, connectionString, Actor, options.DataProtection);
        var protector = DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose);
        var pending = PendingConnectorFile(paths);
        await File.WriteAllTextAsync(pending + ".tmp", protector.Protect(JsonSerializer.Serialize(connector)), cancellationToken);
        File.Move(pending + ".tmp", pending, overwrite: true);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = Actor, Action = "database.selection-saved", Target = DatabaseProvider.PostgreSql.ToString(),
            Details = $"First-run setup: {settings.Username}@{settings.Host}:{settings.Port}/{name}. Takes effect after the restart.",
        }, cancellationToken);
        return new FirstRunDatabaseResult(true, report);
    }

    /// <summary>Selects the SQLite default (only needed when another provider was selected before).</summary>
    public async Task UseSqliteAsync(CancellationToken cancellationToken)
    {
        if (database.LockedByConfiguration) throw new InvalidOperationException(ServiceMessages.ManagementDatabaseLocked);
        DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.Sqlite, null, Actor, options.DataProtection);
        File.Delete(PendingConnectorFile(paths));
        await audit.WriteAsync(new AuditEvent
        {
            Actor = Actor, Action = "database.selection-saved", Target = DatabaseProvider.Sqlite.ToString(),
            Details = "First-run setup: SQLite (local file). Takes effect after the restart.",
        }, cancellationToken);
    }

    private static string ValidateDatabaseName(string? databaseName)
    {
        var name = databaseName?.Trim();
        if (string.IsNullOrEmpty(name) || !DatabasePattern().IsMatch(name))
            throw ValidationException.For("databaseName", ServiceMessages.ConnectorDatabaseNameInvalid);
        return name;
    }

    private static DatabaseConnectorRequest ToConnector(FirstRunPostgresRequest request)
    {
        var ssl = ConnectorSslModes.All.Contains(request.SslMode ?? "") ? request.SslMode! : ConnectorSslModes.Prefer;
        return new DatabaseConnectorRequest
        {
            Name = "PostgreSQL", Host = request.Host?.Trim(), Port = request.Port, Username = request.Username?.Trim(), Password = request.Password,
            ClearRuntimeRole = true, SslMode = ssl,
            CertificateValidation = ssl == ConnectorSslModes.Require ? ConnectorCertificateValidation.Full : ConnectorCertificateValidation.None,
            ConnectTimeoutSeconds = 15,
        };
    }

    /// <summary>
    /// After the restart: stores the connection chosen in the setup as the saved PostgreSQL connection (unless one exists) and
    /// deletes the encrypted file in any case.
    /// </summary>
    public static async Task ImportPendingConnectorAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var paths = services.GetRequiredService<DataPaths>();
        var file = PendingConnectorFile(paths);
        if (!File.Exists(file)) return;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<FirstRunDatabaseSetup>();
        try
        {
            if (services.GetRequiredService<EffectiveDatabase>().Provider != DatabaseProvider.PostgreSql) return;
            var options = services.GetRequiredService<ContextIndexOptions>();
            var protector = DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose);
            var request = JsonSerializer.Deserialize<DatabaseConnectorRequest>(protector.Unprotect(await File.ReadAllTextAsync(file, cancellationToken)));
            if (request is null) return;
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            if (await db.DatabaseConnectors.AnyAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken)) return;
            await scope.ServiceProvider.GetRequiredService<DatabaseConnectorService>()
                .CreateAsync(AccessScope.LocalAdministrator(Actor), ConnectorTypes.PostgreSql, request, cancellationToken);
            logger.LogInformation("First-run setup: the PostgreSQL connection {Server} was saved under Database connections", $"{request.Host}:{request.Port}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "First-run setup: the PostgreSQL connection could not be saved under Database connections; enter it there");
        }
        finally
        {
            File.Delete(file);
        }
    }
}

/// <summary>
/// The bundled PostgreSQL server of an installation made with the Docker start files (<c>ContextIndex:Storage:BundledPostgres</c>):
/// at the first start it becomes the saved PostgreSQL connection and the default for new projects. Never changes anything once the
/// default was saved, and leaves a connection an administrator entered alone.
/// </summary>
public static class BundledPostgresRegistration
{
    public const string Actor = "start-file";

    public static async Task RegisterAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var bundled = services.GetRequiredService<ContextIndexOptions>().Storage.BundledPostgres;
        if (!bundled.Enabled || services.GetRequiredService<EffectiveDatabase>().Provider != DatabaseProvider.PostgreSql) return;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BundledPostgresRegistration));
        try
        {
            await using var scope = services.CreateAsyncScope();
            var settings = scope.ServiceProvider.GetRequiredService<ProjectStorageSettings>();
            if (await settings.HasSavedDefaultsAsync(cancellationToken)) return;
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var profile = await db.DatabaseConnectors.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ConnectorType == ConnectorTypes.PostgreSql, cancellationToken);
            if (profile is null)
            {
                var runtime = !string.IsNullOrEmpty(bundled.RuntimePassword);
                await scope.ServiceProvider.GetRequiredService<DatabaseConnectorService>().CreateAsync(
                    AccessScope.LocalAdministrator(Actor) with { DisplayName = Actor }, ConnectorTypes.PostgreSql, new DatabaseConnectorRequest
                    {
                        Name = "PostgreSQL", Host = bundled.Host, Port = bundled.Port, Username = bundled.Username, Password = bundled.Password,
                        RuntimeUsername = runtime ? bundled.RuntimeUsername : null, RuntimePassword = bundled.RuntimePassword,
                        // The server of the Compose network has no TLS and publishes no port.
                        SslMode = ConnectorSslModes.Disable, CertificateValidation = ConnectorCertificateValidation.None,
                    }, cancellationToken);
            }
            else if (profile.CreatedBy != Actor) return;
            await settings.SaveDefaultsAsync(new ProjectStorageDefaults { DefaultProvider = ProjectStorageProviders.PostgreSql }, Actor, cancellationToken);
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Actor = Actor, Action = "storage.defaults-updated", Target = ProjectStorageProviders.PostgreSql,
                Details = AuditChanges.Change("DefaultProvider", ProjectStorageProviders.Sqlite, ProjectStorageProviders.PostgreSql),
            }, cancellationToken);
            logger.LogInformation("New projects use the PostgreSQL server {Server}", $"{bundled.Host}:{bundled.Port}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The bundled PostgreSQL server could not be made the default for new projects; the next start tries again");
        }
    }
}

/// <summary>
/// Web host, once the management database is ready: imports the connection chosen in the first-run setup and registers the bundled
/// PostgreSQL server of a start-file installation.
/// </summary>
public sealed class FirstRunConnectorImport(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await FirstRunDatabaseSetup.ImportPendingConnectorAsync(services, cancellationToken);
        await BundledPostgresRegistration.RegisterAsync(services, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
