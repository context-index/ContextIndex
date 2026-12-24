// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Connector types. Exactly one profile may exist per type (unique index on <see cref="DatabaseConnectorProfile.ConnectorType"/>).</summary>
public static class ConnectorTypes
{
    public const string PostgreSql = "postgresql";

    public static readonly IReadOnlyList<string> All = [PostgreSql];
}

/// <summary>
/// The installation's single connection profile for an external database server type. It provisions any number of
/// project databases on that server. Passwords are stored encrypted with ASP.NET Core Data Protection and never leave
/// the server (API responses, logs and telemetry only carry <c>hasPassword</c>).
/// </summary>
public sealed class DatabaseConnectorProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary><see cref="ConnectorTypes"/> value; unique.</summary>
    public string ConnectorType { get; set; } = ConnectorTypes.PostgreSql;
    public string Name { get; set; } = "PostgreSQL";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 5432;
    /// <summary>Provisioning role: creates project databases and owns their schema (needs CREATEDB).</summary>
    public string Username { get; set; } = "";
    public string ProtectedPassword { get; set; } = "";
    /// <summary>Optional restricted runtime role (no CREATEDB) used for all reads and writes of project databases.</summary>
    public string? RuntimeUsername { get; set; }
    public string? ProtectedRuntimePassword { get; set; }
    /// <summary>disable | prefer | require.</summary>
    public string SslMode { get; set; } = ConnectorSslModes.Prefer;
    /// <summary>none | ca | full (CA and host name). Only applies when <see cref="SslMode"/> is require.</summary>
    public string CertificateValidation { get; set; } = ConnectorCertificateValidation.Full;
    /// <summary>File name of a trusted root certificate in the data directory's <c>certificates</c> folder; null = operating system store.</summary>
    public string? RootCertificateFile { get; set; }
    public int ConnectTimeoutSeconds { get; set; } = 15;
    public int CommandTimeoutSeconds { get; set; } = 120;
    /// <summary>Database used for server-level statements (CREATE DATABASE, privilege checks).</summary>
    public string MaintenanceDatabase { get; set; } = "postgres";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? LastTestedAt { get; set; }
    public bool? LastTestSucceeded { get; set; }
    /// <summary>JSON of the last <see cref="ConnectorTestReport"/> (check statuses and messages; never secrets).</summary>
    public string? LastTestJson { get; set; }
    /// <summary>Optimistic concurrency token.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}

public static class ConnectorSslModes
{
    public const string Disable = "disable";
    public const string Prefer = "prefer";
    public const string Require = "require";

    public static readonly IReadOnlyList<string> All = [Disable, Prefer, Require];
}

public static class ConnectorCertificateValidation
{
    public const string None = "none";
    public const string CertificateAuthority = "ca";
    public const string Full = "full";

    public static readonly IReadOnlyList<string> All = [None, CertificateAuthority, Full];
}

public static class ProjectDatabaseStates
{
    /// <summary>Being created for a new project: the project is unavailable until it becomes active.</summary>
    public const string Provisioning = "provisioning";
    /// <summary>Target of a running migration or reindexing: not used for routing; the current database stays active.</summary>
    public const string Preparing = "preparing";
    /// <summary>The project's knowledge database.</summary>
    public const string Active = "active";
    /// <summary>Previously active (after a migration or project deletion). Kept until an administrator removes it.</summary>
    public const string Retired = "retired";
    /// <summary>Provisioning or migration failed; the database was rolled back.</summary>
    public const string Failed = "failed";
    /// <summary>Removed by an administrator.</summary>
    public const string Deleted = "deleted";
}

/// <summary>
/// One knowledge database of a project: its provider, location and lifecycle. At most one row per project is
/// <see cref="ProjectDatabaseStates.Active"/>; a project without an active row uses the shared knowledge tables.
/// </summary>
public sealed class ProjectDatabase
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProjectId { get; set; } = "";
    /// <summary>Storage slot (1-8191): the high bits of the knowledge ids (documents, chunks, entities) served from this database.</summary>
    public int Slot { get; set; }
    public StorageProviderKind Provider { get; set; }
    public string State { get; set; } = ProjectDatabaseStates.Provisioning;
    /// <summary>The connector that provisioned it (PostgreSQL); null for SQLite.</summary>
    public Guid? ConnectorId { get; set; }
    /// <summary>SQLite: file name in the project database directory; PostgreSQL: database name. Never a connection string.</summary>
    public string Location { get; set; } = "";
    public string? FallbackReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
    public DateTimeOffset? RetiredAt { get; set; }
    public string? RetiredReason { get; set; }
    public DateTimeOffset? LastCheckedAt { get; set; }
    public bool? LastCheckHealthy { get; set; }
    public string? LastCheckMessage { get; set; }
    public int SchemaVersion { get; set; }
}

public static class StorageJobStatuses
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Validating = "validating";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string RolledBack = "rolled-back";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlyList<string> Open = [Queued, Running, Validating];
    public static bool IsOpen(string status) => Open.Contains(status);
}

public static class StorageJobMethods
{
    /// <summary>Method A: rebuild documents, chunks, embeddings and relationships from the original source folders.</summary>
    public const string Reindex = "reindex";
    /// <summary>Method B: copy the existing knowledge data (identifiers and relationships preserved).</summary>
    public const string Copy = "copy";

    /// <summary>
    /// Builds the search index of ContextIndex Engine beside the project's current database, which stays source and target
    /// (<see cref="ContextIndex.Infrastructure.Storage.EngineIndex.EngineIndexService"/>). Not a way to change the database, so not in <see cref="All"/>.
    /// </summary>
    public const string EngineIndex = "engine-index";

    public static readonly IReadOnlyList<string> All = [Reindex, Copy];
}

/// <summary>A background database migration or reindexing of one project into a new database.</summary>
public sealed class StorageJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProjectId { get; set; } = "";
    public string Method { get; set; } = StorageJobMethods.Copy;
    /// <summary>The project's database before the job; null = the shared knowledge tables.</summary>
    public Guid? SourceStorageId { get; set; }
    public Guid TargetStorageId { get; set; }
    public StorageProviderKind TargetProvider { get; set; }
    public string Status { get; set; } = StorageJobStatuses.Queued;
    /// <summary>0-100.</summary>
    public int Progress { get; set; }
    public string? Phase { get; set; }
    public string? Message { get; set; }
    public string? Error { get; set; }
    public string RequestedBy { get; set; } = "";
    public string? RequestedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    /// <summary>JSON of the estimate shown before the confirmations.</summary>
    public string? EstimateJson { get; set; }
    /// <summary>JSON of the validation report (record counts, relationships, search check).</summary>
    public string? ValidationJson { get; set; }
}
