// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Events;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// Local mode of the database infrastructure commands (connectors, the management database, project databases): the same services as the
/// administration pages, on the data directory. They stay available on the server when API keys may not change infrastructure
/// (ContextIndex:Api:AllowInfrastructureWithApiKeys is off by default). A running server on the same data directory is told about every
/// change (signals "storage" and "storage-job": it reloads the database routes and runs a queued database change).
/// </summary>
public static class InfrastructureCommands
{
    private static Core.Security.AccessScope Admin => CliIdentity.Administrator;

    /// <summary>The local implementation of an infrastructure command by name (the remote one stays as defined).</summary>
    private static readonly Dictionary<string, Func<CliContext, IServiceProvider, Task<object?>>> Local = new(StringComparer.Ordinal)
    {
        ["connectors list"] = async (_, sp) =>
        {
            var service = sp.GetRequiredService<DatabaseConnectorService>();
            var list = new List<object>();
            foreach (var type in ConnectorTypes.All)
                list.Add(new { type, supported = service.IsSupported(type), profile = service.IsSupported(type) ? await service.GetAsync(Admin, type, default) : null });
            return list;
        },
        ["connectors show"] = async (c, sp) => await sp.GetRequiredService<DatabaseConnectorService>().GetAsync(Admin, c.Argument(0, "type"), default)
                                               ?? throw new CliException("No connection profile exists for this connector."),
        ["connectors root-certificates"] = (_, sp) => Task.FromResult<object?>(sp.GetRequiredService<DatabaseConnectorService>().ListRootCertificates()),
        ["connectors save"] = async (c, sp) =>
        {
            var type = c.Argument(0, "type");
            var body = c.Value("file") is { } file ? Api.ReadJson(file) : throw new CliException("--file connector.json is required.");
            if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_PASSWORD") is { Length: > 0 } password) body["password"] = password;
            if (Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_RUNTIME_PASSWORD") is { Length: > 0 } runtime) body["runtimePassword"] = runtime;
            var request = body.Deserialize<DatabaseConnectorRequest>(CliOutput.Web) ?? throw new CliException("The connector file is empty.");
            var service = sp.GetRequiredService<DatabaseConnectorService>();
            var saved = await service.GetAsync(Admin, type, default) is null
                ? await service.CreateAsync(Admin, type, request, default)
                : await service.UpdateAsync(Admin, type, request, default);
            Signal(c, "connector");
            return saved;
        },
        ["connectors delete"] = async (c, sp) =>
        {
            var type = c.Argument(0, "type");
            c.Confirm($"Remove the {type} connector?");
            await sp.GetRequiredService<DatabaseConnectorService>().DeleteAsync(Admin, type, default);
            Signal(c, "connector");
            return null;
        },
        ["connectors test"] = async (c, sp) =>
        {
            c.Confirm(c.Has("probe") ? "Create and drop a test database on the server?" : "Test the connector?");
            return await sp.GetRequiredService<DatabaseConnectorService>().TestAsync(Admin, c.Argument(0, "type"),
                new DatabaseConnectorTestRequest { AllowProvisioningProbe = c.Has("probe") }, default);
        },
        ["database show"] = (_, sp) => Task.FromResult<object?>(sp.GetRequiredService<ManagementDatabaseService>().Get(Admin)),
        ["database test"] = async (c, sp) => await sp.GetRequiredService<ManagementDatabaseService>().TestAsync(Admin, DatabaseRequest(c), default),
        ["database select"] = async (c, sp) =>
        {
            var request = DatabaseRequest(c);
            c.Confirm("Select this management database? It takes effect after a restart and starts empty (nothing is moved).");
            return await sp.GetRequiredService<ManagementDatabaseService>().SaveAsync(Admin, request, default);
        },
        ["storage defaults"] = async (_, sp) =>
        {
            var options = sp.GetRequiredService<ContextIndexOptions>();
            return new { defaultProvider = (await sp.GetRequiredService<ProjectStorageSettings>().GetDefaultsAsync(default)).DefaultProvider, options.Storage.AllowSharedStorage };
        },
        ["storage set-default"] = async (c, sp) =>
        {
            var options = sp.GetRequiredService<ContextIndexOptions>();
            var provider = ProjectStorageProviders.Normalize(c.Argument(0, "provider")) ?? throw new CliException("Use sqlite, postgresql or shared.");
            if (provider == ProjectStorageProviders.Shared && !options.Storage.AllowSharedStorage)
                throw new CliException("The shared database can only be the default when compatibility mode is enabled.");
            if (provider == ProjectStorageProviders.PostgreSql)
                await sp.GetRequiredService<DatabaseConnectorService>().EnsureUsableForNewProjectsAsync(Admin, default);
            var settings = sp.GetRequiredService<ProjectStorageSettings>();
            var previous = (await settings.GetDefaultsAsync(default)).DefaultProvider;
            await settings.SaveDefaultsAsync(new ProjectStorageDefaults { DefaultProvider = provider }, Admin.DisplayName, default);
            await sp.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Action = "storage.defaults-updated", Target = provider, Details = AuditChanges.Change("DefaultProvider", previous, provider) ?? "no changes",
            });
            Signal(c, "defaults");
            return new { defaultProvider = provider };
        },
        ["storage databases"] = async (c, sp) => await sp.GetRequiredService<StorageJobService>().ListDatabasesAsync(Admin, c.Value("project"), default),
        ["storage database-delete"] = async (c, sp) =>
        {
            if (!Guid.TryParse(c.Argument(0, "database id"), out var id)) throw new CliException("The database id is a GUID (storage databases).");
            var typed = ProjectCommands.TypedConfirmation(c, c.Argument(1, "project id"));
            await sp.GetRequiredService<StorageJobService>().DeleteDatabaseAsync(Admin, id, typed, default);
            Signal(c, "database-deleted");
            return null;
        },
        ["storage jobs"] = async (_, sp) => await sp.GetRequiredService<StorageJobService>().ListJobsAsync(Admin, null, 50, default),
        ["storage job"] = async (c, sp) => Guid.TryParse(c.Argument(0, "job id"), out var id)
            ? await sp.GetRequiredService<StorageJobService>().GetJobAsync(Admin, id, default) : throw new CliException("The job id is a GUID."),
        ["storage connections"] = async (_, sp) => await sp.GetRequiredService<DatabaseConnectionsService>().GetAsync(Admin, default),
        ["projects storage show"] = async (c, sp) =>
            await sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(Admin, c.Argument(0, "project id"), check: false, default),
        ["projects storage check"] = async (c, sp) =>
            await sp.GetRequiredService<ProjectStorageStatusService>().GetAsync(Admin, c.Argument(0, "project id"), check: true, default),
        ["projects storage plan"] = async (c, sp) =>
            await sp.GetRequiredService<StorageJobService>().PlanAsync(Admin, c.Argument(0, "project id"), c.Value("target"), c.Value("method"), default),
        ["projects storage change"] = async (c, sp) =>
        {
            var project = c.Argument(0, "project id");
            var typed = ProjectCommands.TypedConfirmation(c, project);
            var job = await sp.GetRequiredService<StorageJobService>().StartAsync(Admin, project,
                new StorageChangeRequest { TargetProvider = c.Value("target"), Method = c.Value("method"), Confirmed = true, ConfirmProjectName = typed }, default);
            // The server runs the job (a running server at once, otherwise at its next start).
            ExternalChangeSignals.TryWrite(c.Services.GetRequiredService<IDataPaths>(), "storage-job", job.Id.ToString(), "queued");
            c.Error.WriteLine("note: the database change runs on the server; follow it with 'contextindex storage job " + job.Id + "'.");
            return job;
        },
        ["projects storage revert"] = async (c, sp) =>
        {
            var project = c.Argument(0, "project id");
            Guid? storage = c.Value("storage-id") is { } id ? Guid.Parse(id) : null;
            await sp.GetRequiredService<StorageJobService>().RevertAsync(Admin, project, storage, ProjectCommands.TypedConfirmation(c, project), default);
            Signal(c, "reverted");
            return null;
        },
        ["projects storage purge-shared-copy"] = async (c, sp) =>
        {
            var project = c.Argument(0, "project id");
            await sp.GetRequiredService<StorageJobService>().PurgeSharedCopyAsync(Admin, project, ProjectCommands.TypedConfirmation(c, project), default);
            Signal(c, "shared-copy-removed");
            return null;
        },
        ["projects storage engine-index show"] = async (c, sp) => await sp.GetRequiredService<EngineIndexService>().GetAsync(Admin, c.Argument(0, "project id"), default),
        ["projects storage engine-index rebuild"] = async (c, sp) =>
        {
            var job = await sp.GetRequiredService<EngineIndexService>().RebuildAsync(Admin, c.Argument(0, "project id"), default);
            ExternalChangeSignals.TryWrite(c.Services.GetRequiredService<IDataPaths>(), "storage-job", job.Id.ToString(), "queued");
            c.Error.WriteLine("note: the rebuild runs on the server; follow it with 'contextindex storage job " + job.Id + "'.");
            return job;
        },
        ["projects storage engine-index confirm"] = async (c, sp) =>
        {
            var project = c.Argument(0, "project id");
            c.Confirm($"Let searches of project {project} use the rebuilt search index?");
            return await sp.GetRequiredService<EngineIndexService>().ConfirmAsync(Admin, project, default);
        },
        ["projects storage engine-index revert"] = async (c, sp) =>
        {
            var project = c.Argument(0, "project id");
            c.Confirm($"Delete the search index of project {project} and search its own tables again?");
            return await sp.GetRequiredService<EngineIndexService>().RevertAsync(Admin, project, default);
        },
    };

    /// <summary>The names of the commands that also run locally.</summary>
    public static IReadOnlyCollection<string> LocalCommands => Local.Keys;

    /// <summary>Adds local mode to the infrastructure commands of <paramref name="commands"/>.</summary>
    public static IEnumerable<CliCommand> Localize(IEnumerable<CliCommand> commands) => commands.Select(command =>
        !Local.TryGetValue(command.Name, out var local) ? command : command with
        {
            Modes = CliModes.Both,
            Details = (command.Details is null ? "" : command.Details + " ") +
                      "Locally (on the server) it works without an API key; with --server it needs an admin key and ContextIndex:Api:AllowInfrastructureWithApiKeys.",
            Run = async c =>
            {
                if (c.IsRemote) return await command.Run(c);
                using var scope = c.CreateScope();
                var result = await local(c, scope.ServiceProvider);
                c.PrintNode(result is null ? null : JsonSerializer.SerializeToNode(result, CliOutput.Web));
                return 0;
            },
        });

    private static ManagementDatabaseRequest DatabaseRequest(CliContext c) => new()
    {
        Provider = c.Value("provider") ?? throw new CliException("--provider sqlite or postgresql is required."), UseSavedConnection = c.Has("use-connector"),
        DatabaseName = c.Value("database"),
        ConnectionString = c.Has("connection-string")
            ? Environment.GetEnvironmentVariable("CONTEXTINDEX_DB_CONNECTION_STRING") ?? throw new CliException("Set CONTEXTINDEX_DB_CONNECTION_STRING.")
            : null,
    };

    private static void Signal(CliContext c, string change) =>
        ExternalChangeSignals.TryWrite(c.Services.GetRequiredService<IDataPaths>(), "storage", "infrastructure", change);
}
