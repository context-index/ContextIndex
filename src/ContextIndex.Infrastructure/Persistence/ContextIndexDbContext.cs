// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// Shared EF Core context for application configuration and management data (projects, users, permissions,
/// API keys, OpenIddict, indexing history, audit and usage). Knowledge tables (documents, chunks, entities,
/// relations, vectors, full-text indexes) are created by provider-specific SQL in the migrations and accessed
/// through the provider knowledge stores.
/// </summary>
public sealed class ContextIndexDbContext(DbContextOptions<ContextIndexDbContext> options)
    : IdentityDbContext<ApplicationUser>(options), IProjectsDb, IIndexingDb, IIdentityDb, IReportsDb, IMonitoringDb, IChatDb, INotificationsDb, IClientSyncDb
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<SourceFolder> SourceFolders => Set<SourceFolder>();
    public DbSet<ProjectLink> ProjectLinks => Set<ProjectLink>();
    public DbSet<ProjectDeletion> ProjectDeletions => Set<ProjectDeletion>();
    public DbSet<IndexRun> IndexRuns => Set<IndexRun>();
    public DbSet<IndexDiagnostic> IndexDiagnostics => Set<IndexDiagnostic>();
    public DbSet<ProjectPermission> ProjectPermissions => Set<ProjectPermission>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();
    public DbSet<UserSignInMethod> SignInMethods => Set<UserSignInMethod>();
    DbSet<IdentityUserPasskey<string>> IIdentityDb.UserPasskeys => UserPasskeys;
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<UsageEvent> UsageEvents => Set<UsageEvent>();
    public DbSet<SettingEntry> Settings => Set<SettingEntry>();
    public DbSet<EmbeddingProfile> EmbeddingProfiles => Set<EmbeddingProfile>();
    public DbSet<PluginApproval> PluginApprovals => Set<PluginApproval>();
    public DbSet<PluginPublisherKey> PluginPublisherKeys => Set<PluginPublisherKey>();
    public DbSet<PluginLicenseFile> PluginLicenses => Set<PluginLicenseFile>();
    public DbSet<PluginProtectedEntry> PluginProtectedValues => Set<PluginProtectedEntry>();
    public DbSet<Plugins.Data.PluginDataRecord> PluginData => Set<Plugins.Data.PluginDataRecord>();
    public DbSet<Plugins.Data.PluginDataQuota> PluginDataQuotas => Set<Plugins.Data.PluginDataQuota>();
    public DbSet<Plugins.Data.PluginDataCollection> PluginDataCollections => Set<Plugins.Data.PluginDataCollection>();
    public DbSet<PluginPermissionGrant> PluginPermissionGrants => Set<PluginPermissionGrant>();
    public DbSet<PluginCredentialEntry> PluginCredentials => Set<PluginCredentialEntry>();
    public DbSet<MetricSample> MetricSamples => Set<MetricSample>();
    public DbSet<RequestMetric> RequestMetrics => Set<RequestMetric>();
    public DbSet<MonitoringNotification> Notifications => Set<MonitoringNotification>();
    public DbSet<ReferenceQuery> ReferenceQueries => Set<ReferenceQuery>();
    public DbSet<SearchQualityRollup> SearchQualityRollups => Set<SearchQualityRollup>();
    public DbSet<DatabaseConnectorProfile> DatabaseConnectors => Set<DatabaseConnectorProfile>();
    public DbSet<ProjectDatabase> ProjectDatabases => Set<ProjectDatabase>();
    public DbSet<StorageJob> StorageJobs => Set<StorageJob>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatUserSettings> ChatUserSettings => Set<ChatUserSettings>();
    public DbSet<ChatUsageRecord> ChatUsage => Set<ChatUsageRecord>();
    public DbSet<TokenAnalytics.TokenUsageRecord> TokenUsage => Set<TokenAnalytics.TokenUsageRecord>();
    public DbSet<TokenAnalytics.TokenUsageDaily> TokenUsageDaily => Set<TokenAnalytics.TokenUsageDaily>();
    public DbSet<ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord> ChatModelEvents => Set<ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();
    public DbSet<NotificationWebhook> NotificationWebhooks => Set<NotificationWebhook>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<NotificationUserSettings> NotificationUserSettings => Set<NotificationUserSettings>();
    public DbSet<UsageStatistics.UsageBucket> UsageBuckets => Set<UsageStatistics.UsageBucket>();
    public DbSet<UsageStatistics.FeatureUsageCount> FeatureUsage => Set<UsageStatistics.FeatureUsageCount>();
    public DbSet<UsageStatistics.UsageSentReport> UsageSentReports => Set<UsageStatistics.UsageSentReport>();
    public DbSet<AgentDevice> AgentDevices => Set<AgentDevice>();
    public DbSet<AgentEnrollmentCode> AgentEnrollmentCodes => Set<AgentEnrollmentCode>();
    public DbSet<AgentConnectRequest> AgentConnectRequests => Set<AgentConnectRequest>();
    public DbSet<PersonalProject> PersonalProjects => Set<PersonalProject>();
    public DbSet<ClientSource> ClientSources => Set<ClientSource>();
    public DbSet<ClientSyncSession> ClientSyncSessions => Set<ClientSyncSession>();
    public DbSet<ClientStorageUsage> ClientStorage => Set<ClientStorageUsage>();

    Task<bool> IMonitoringDb.CanConnectAsync(CancellationToken cancellationToken) => Database.CanConnectAsync(cancellationToken);

    /// <summary>
    /// Inserts <paramref name="row"/> unless a row with its primary key exists (<c>INSERT ... ON CONFLICT DO NOTHING</c>, atomic on SQLite and
    /// PostgreSQL); true when this call inserted it. For "get or create" of per-user and per-key rows: insert if missing, then read.
    /// </summary>
    public Task<bool> InsertIfMissingAsync<TEntity>(TEntity row, CancellationToken cancellationToken = default) where TEntity : class =>
        KeyedInsert.InsertIfMissingAsync(this, row, cancellationToken);

    DbSet<ApplicationUser> IIdentityDb.Users => Users;
    DbSet<IdentityRole> IIdentityDb.Roles => Roles;
    DbSet<IdentityUserRole<string>> IIdentityDb.UserRoles => UserRoles;

    private bool IsSqlite => Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        if (IsSqlite)
        {
            // SQLite cannot order/compare DateTimeOffset values stored as text; store UTC ticks instead.
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
            configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.UseOpenIddict();

        builder.Entity<Project>(e =>
        {
            e.ToTable("ci_projects");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).HasMaxLength(63);
            e.Property(p => p.Name).HasMaxLength(120).IsRequired();
            e.Property(p => p.Description).HasMaxLength(2000);
            e.Property(p => p.EmbeddingProfileId).HasMaxLength(64);
            e.Property(p => p.IndexingMode).HasConversion<string>().HasMaxLength(16);
            e.HasMany(p => p.Folders).WithOne().HasForeignKey(f => f.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Links).WithOne().HasForeignKey(l => l.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<SourceFolder>(e =>
        {
            e.ToTable("ci_source_folders");
            e.HasKey(f => f.Id);
            e.Property(f => f.ProjectId).HasMaxLength(63);
            e.Property(f => f.Name).HasMaxLength(63).IsRequired();
            e.Property(f => f.Path).HasMaxLength(1024);
            e.Property(f => f.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(f => f.GitMode).HasConversion<string>().HasMaxLength(16);
            e.Property(f => f.Scope).HasConversion<string>().HasMaxLength(16);
            e.Property(f => f.GitRef).HasMaxLength(200);
            e.Property(f => f.RemoteUrl).HasMaxLength(1024);
            e.Property(f => f.LastIndexedCommit).HasMaxLength(64);
            e.Property(f => f.LastIndexedBranch).HasMaxLength(200);
            e.HasIndex(f => new { f.ProjectId, f.Name }).IsUnique();
        });
        builder.Entity<ProjectLink>(e =>
        {
            e.ToTable("ci_project_links");
            e.HasKey(l => new { l.ProjectId, l.LinkedProjectId, l.Kind });
            e.Property(l => l.ProjectId).HasMaxLength(63);
            e.Property(l => l.LinkedProjectId).HasMaxLength(63);
            e.Property(l => l.Kind).HasConversion<string>().HasMaxLength(24);
            e.HasIndex(l => l.LinkedProjectId);
        });
        builder.Entity<ProjectDeletion>(e =>
        {
            // No foreign key to ci_projects: the journal outlives the project row (it is removed last) and records the outcome.
            e.ToTable("ci_project_deletions");
            e.HasKey(d => d.ProjectId);
            e.Property(d => d.ProjectId).HasMaxLength(63);
            e.Property(d => d.ProjectName).HasMaxLength(120);
            e.Property(d => d.State).HasMaxLength(16);
            e.Property(d => d.RequestedBy).HasMaxLength(256);
            e.Property(d => d.RequestedById).HasMaxLength(450);
            e.Property(d => d.RequestedChannel).HasMaxLength(16);
            e.Property(d => d.RequestedCredential).HasMaxLength(200);
            e.Property(d => d.Error).HasMaxLength(2000);
            e.Property(d => d.Summary).HasMaxLength(4000);
            e.HasIndex(d => d.State);
        });
        builder.Entity<IndexRun>(e =>
        {
            e.ToTable("ci_index_runs");
            e.HasKey(r => r.Id);
            e.Property(r => r.ProjectId).HasMaxLength(63);
            e.Property(r => r.Trigger).HasConversion<string>().HasMaxLength(24);
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(24);
            e.Property(r => r.RequestedBy).HasMaxLength(256);
            e.Property(r => r.Error).HasMaxLength(4000);
            e.Property(r => r.Summary).HasMaxLength(2000);
            e.Ignore(r => r.Duration);
            e.HasIndex(r => new { r.ProjectId, r.QueuedAt });
            e.HasIndex(r => r.Status);
        });
        builder.Entity<IndexDiagnostic>(e =>
        {
            e.ToTable("ci_index_diagnostics");
            e.HasKey(d => d.Id);
            e.Property(d => d.ProjectId).HasMaxLength(63);
            e.Property(d => d.Path).HasMaxLength(1024);
            e.Property(d => d.Stage).HasMaxLength(32);
            e.Property(d => d.Component).HasMaxLength(128);
            e.Property(d => d.Severity).HasConversion<string>().HasMaxLength(16);
            e.Property(d => d.Message).HasMaxLength(2000);
            e.Property(d => d.Reason).HasMaxLength(16);
            e.HasIndex(d => d.RunId);
            e.HasIndex(d => new { d.ProjectId, d.Id });
            // The Indexing page and the project status count and list warnings and errors per project: without the severity in an index
            // every info entry of the projects was read (a run of a large project writes about 100 000 of them).
            e.HasIndex(d => new { d.ProjectId, d.Severity, d.Id });
        });
        builder.Entity<ProjectPermission>(e =>
        {
            e.ToTable("ci_project_permissions");
            e.HasKey(p => p.Id);
            e.Property(p => p.ProjectId).HasMaxLength(63);
            e.Property(p => p.PrincipalId).HasMaxLength(256);
            e.Property(p => p.PrincipalType).HasConversion<string>().HasMaxLength(16);
            e.Property(p => p.Level).HasConversion<string>().HasMaxLength(16);
            e.Property(p => p.CreatedBy).HasMaxLength(450);
            e.HasIndex(p => new { p.ProjectId, p.PrincipalType, p.PrincipalId }).IsUnique();
            e.HasIndex(p => new { p.PrincipalType, p.PrincipalId });
        });
        builder.Entity<ApiKey>(e =>
        {
            e.ToTable("ci_api_keys");
            e.HasKey(k => k.Id);
            e.Property(k => k.Name).HasMaxLength(100);
            e.Property(k => k.Prefix).HasMaxLength(16);
            e.Property(k => k.Hash).HasMaxLength(64);
            e.Property(k => k.OwnerUserId).HasMaxLength(450);
            e.Property(k => k.CreatedBy).HasMaxLength(450);
            e.HasIndex(k => k.Prefix);
            e.HasIndex(k => k.OwnerUserId);
        });
        // Passkeys (ASP.NET Core Identity): the table of Identity schema version 3, configured as version 3 configures it. The rest of the
        // Identity schema stays at version 1 (version 3 would also shorten existing key columns).
        builder.Entity<IdentityUserPasskey<string>>(e =>
        {
            e.ToTable("AspNetUserPasskeys");
            e.HasKey(p => p.CredentialId);
            e.Property(p => p.CredentialId).HasMaxLength(1024);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.ComplexProperty(p => p.Data, d => d.ToJson());
        });
        builder.Entity<UserSignInMethod>(e =>
        {
            e.ToTable("ci_user_sign_in_methods");
            e.HasKey(m => m.Id);
            e.Property(m => m.UserId).HasMaxLength(450).IsRequired();
            e.Property(m => m.Kind).HasMaxLength(16).IsRequired();
            e.Property(m => m.Name).HasMaxLength(64).IsRequired();
            e.Property(m => m.ProtectedSecret).HasMaxLength(1024);
            e.Property(m => m.Target).HasMaxLength(256);
            e.HasIndex(m => new { m.UserId, m.Kind });
        });
        builder.Entity<RecoveryCode>(e =>
        {
            e.ToTable("ci_recovery_codes");
            e.HasKey(c => c.Id);
            e.Property(c => c.UserId).HasMaxLength(450).IsRequired();
            e.Property(c => c.Hash).HasMaxLength(256).IsRequired();
            e.Property(c => c.BatchId).HasMaxLength(32).IsRequired();
            e.HasIndex(c => c.UserId);
        });
        builder.Entity<AuditEvent>(e =>
        {
            e.ToTable("ci_audit_events");
            e.HasKey(a => a.Id);
            e.Property(a => a.Actor).HasMaxLength(256);
            e.Property(a => a.ActorId).HasMaxLength(450);
            e.Property(a => a.Action).HasMaxLength(64);
            e.Property(a => a.Target).HasMaxLength(512);
            e.Property(a => a.IpAddress).HasMaxLength(64);
            e.Property(a => a.Details).HasMaxLength(2000);
            e.Property(a => a.Channel).HasMaxLength(16);
            e.Property(a => a.Credential).HasMaxLength(128);
            e.HasIndex(a => a.Timestamp);
            e.HasIndex(a => a.Action);
        });
        builder.Entity<UsageEvent>(e =>
        {
            e.ToTable("ci_usage_events");
            e.HasKey(u => u.Id);
            e.Property(u => u.Channel).HasMaxLength(16);
            e.Property(u => u.Operation).HasMaxLength(64);
            e.Property(u => u.ProjectId).HasMaxLength(63);
            e.Property(u => u.UserId).HasMaxLength(450);
            e.Property(u => u.Detail).HasMaxLength(500);
            e.Property(u => u.Mode).HasMaxLength(16);
            e.HasIndex(u => u.Timestamp);
            // Covering indexes for the dashboard aggregation (UsageAggregation): every column the GROUP BY queries read, including
            // the scope filter (project, user), is in the index, so 1M events are counted without a table lookup per event.
            // Requests by channel and operation: read in index order (no sort of the period's events).
            e.HasIndex(u => new { u.Channel, u.Operation, u.Timestamp, u.ProjectId, u.UserId }).HasDatabaseName("IX_ci_usage_events_channel_operation");
            // Search latency histogram: GROUP BY DurationMs in index order (no sort of the period's searches; SQLite has no hash
            // aggregation). Also serves searches per day and the search-quality page (Operation = 'search').
            e.HasIndex(u => new { u.Operation, u.DurationMs, u.Timestamp, u.ProjectId, u.UserId }).HasDatabaseName("IX_ci_usage_events_operation_duration");
            // Search quality over long ranges (SearchQualityService): searches of a period with every column its GROUP BY queries read,
            // so a year of searches is aggregated from the index alone.
            e.HasIndex(u => new { u.Operation, u.Timestamp, u.Channel, u.Mode, u.Success, u.ResultCount, u.LowConfidence, u.Degraded, u.DurationMs })
                .HasDatabaseName("IX_ci_usage_events_search_quality");
            // The most frequent zero-result queries: only events with recorded query text (off by default, cleared after the
            // query-text retention), so a year of searches is not read to find the few that have one.
            e.HasIndex(u => new { u.Operation, u.Timestamp, u.Channel, u.Success, u.ResultCount, u.Detail })
                .HasDatabaseName("IX_ci_usage_events_query_text").HasFilter("\"Detail\" IS NOT NULL");
        });
        builder.Entity<SearchQualityRollup>(e =>
        {
            e.ToTable("ci_search_quality_days");
            e.HasKey(r => r.Id);
            e.Property(r => r.Channel).HasMaxLength(16).IsRequired();
            e.Property(r => r.Mode).HasMaxLength(16).IsRequired();
            e.Property(r => r.Durations).IsRequired();
            // One row per day and combination (also when several hosts run the rollup); the day leads, so a range reads one key range.
            e.HasIndex(r => new { r.Day, r.Channel, r.Mode, r.Success, r.ZeroResults, r.LowConfidence, r.Degraded }).IsUnique();
        });
        builder.Entity<MetricSample>(e =>
        {
            e.ToTable("ci_metric_samples");
            e.HasKey(m => m.Id);
            e.Property(m => m.Metric).HasMaxLength(64).IsRequired();
            e.Property(m => m.Instance).HasMaxLength(128).IsRequired();
            e.HasIndex(m => new { m.ResolutionMinutes, m.Instance, m.BucketStart, m.Metric }).IsUnique();
            e.HasIndex(m => new { m.ResolutionMinutes, m.BucketStart });
        });
        // Anonymous usage statistics: one hash-chained row per sealed hour (counters only), marked when sent.
        builder.Entity<UsageStatistics.UsageBucket>(e =>
        {
            e.ToTable("ci_usage_buckets");
            e.HasKey(b => b.Id);
            e.Property(b => b.Counters).IsRequired();
            e.Property(b => b.PreviousHash).HasMaxLength(UsageStatistics.UsageBucket.HashLength).IsRequired();
            e.Property(b => b.Hash).HasMaxLength(UsageStatistics.UsageBucket.HashLength).IsRequired();
            e.Property(b => b.Mac).HasMaxLength(UsageStatistics.UsageBucket.HashLength).IsRequired();
            e.Property(b => b.BatchId).HasMaxLength(UsageStatistics.UsageBucket.BatchIdLength);
            e.HasIndex(b => b.Sequence).IsUnique();
            e.HasIndex(b => new { b.SentAt, b.Sequence });
        });
        // The last reports actually sent to the usage statistics receiver (exact body and answer), kept locally only, never sent.
        builder.Entity<UsageStatistics.UsageSentReport>(e =>
        {
            e.ToTable("ci_usage_sent_reports");
            e.HasKey(r => r.Id);
            e.Property(r => r.BatchId).HasMaxLength(UsageStatistics.UsageSentReport.BatchIdLength).IsRequired();
            e.Property(r => r.Payload).IsRequired();
            e.Property(r => r.Outcome).HasMaxLength(UsageStatistics.UsageSentReport.OutcomeLength).IsRequired();
            e.Property(r => r.Code).HasMaxLength(UsageStatistics.UsageSentReport.CodeLength);
            e.Property(r => r.Channel).HasMaxLength(UsageStatistics.UsageSentReport.ChannelLength).IsRequired();
            e.HasIndex(r => r.SentAt);
        });
        // Feature usage counts of the anonymous usage statistics: one row per allow-listed key, added to atomically, removed once reported.
        builder.Entity<UsageStatistics.FeatureUsageCount>(e =>
        {
            e.ToTable("ci_feature_usage");
            e.HasKey(f => f.Key);
            e.Property(f => f.Key).HasMaxLength(UsageStatistics.FeatureUsageCount.KeyLength);
        });
        builder.Entity<RequestMetric>(e =>
        {
            e.ToTable("ci_request_metrics");
            e.HasKey(r => r.Id);
            e.Property(r => r.Instance).HasMaxLength(128).IsRequired();
            e.Property(r => r.Channel).HasMaxLength(16).IsRequired();
            e.Property(r => r.Transport).HasMaxLength(16).IsRequired();
            e.Property(r => r.Operation).HasMaxLength(128).IsRequired();
            e.Property(r => r.ProjectId).HasMaxLength(63);
            e.Property(r => r.UserId).HasMaxLength(450);
            e.Property(r => r.ApiKeyId).HasMaxLength(64);
            e.Property(r => r.ClientId).HasMaxLength(128);
            e.Property(r => r.ClientLabel).HasMaxLength(64);
            e.Property(r => r.AuthMethod).HasMaxLength(16);
            e.Property(r => r.Histogram).HasMaxLength(400).IsRequired();
            e.HasIndex(r => new { r.ResolutionMinutes, r.BucketStart, r.Channel });
            e.HasIndex(r => new { r.ResolutionMinutes, r.Instance, r.BucketStart });
            e.HasIndex(r => new { r.ProjectId, r.ResolutionMinutes, r.BucketStart });
        });
        builder.Entity<MonitoringNotification>(e =>
        {
            e.ToTable("ci_notifications");
            e.HasKey(n => n.Id);
            e.Property(n => n.Key).HasMaxLength(200).IsRequired();
            e.Property(n => n.Kind).HasMaxLength(64).IsRequired();
            e.Property(n => n.Severity).HasMaxLength(16).IsRequired();
            e.Property(n => n.Title).HasMaxLength(200).IsRequired();
            e.Property(n => n.Message).HasMaxLength(1000).IsRequired();
            e.Property(n => n.ProjectId).HasMaxLength(63);
            e.Property(n => n.AcknowledgedBy).HasMaxLength(256);
            e.Property(n => n.UserId).HasMaxLength(450);
            e.Property(n => n.Link).HasMaxLength(500);
            e.HasIndex(n => new { n.Key, n.ResolvedAt });
            e.HasIndex(n => n.UpdatedAt);
            e.HasIndex(n => new { n.UserId, n.UpdatedAt });
        });
        builder.Entity<ReferenceQuery>(e =>
        {
            e.ToTable("ci_reference_queries");
            e.HasKey(q => q.Id);
            e.Property(q => q.Query).HasMaxLength(500).IsRequired();
            e.Property(q => q.ProjectId).HasMaxLength(63);
            e.Property(q => q.ExpectedPath).HasMaxLength(512).IsRequired();
            e.Property(q => q.Mode).HasMaxLength(16).IsRequired();
            e.Property(q => q.CreatedBy).HasMaxLength(256);
        });
        builder.Entity<SettingEntry>(e =>
        {
            e.ToTable("ci_settings");
            e.HasKey(s => s.Key);
            e.Property(s => s.Key).HasMaxLength(128);
            e.Property(s => s.UpdatedBy).HasMaxLength(256);
        });
        builder.Entity<EmbeddingProfile>(e =>
        {
            e.ToTable("ci_embedding_profiles");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).HasMaxLength(64);
            e.Property(p => p.DisplayName).HasMaxLength(120);
            e.Property(p => p.Provider).HasMaxLength(64);
            e.Property(p => p.Model).HasMaxLength(256);
            e.Property(p => p.Endpoint).HasMaxLength(512);
            e.Property(p => p.QueryPrefix).HasMaxLength(256);
            e.Property(p => p.PassagePrefix).HasMaxLength(256);
            e.Property(p => p.Revision).HasMaxLength(128);
            e.Ignore(p => p.ModelKey);
        });
        builder.Entity<DatabaseConnectorProfile>(e =>
        {
            e.ToTable("ci_database_connectors");
            e.HasKey(c => c.Id);
            e.Property(c => c.ConnectorType).HasMaxLength(32).IsRequired();
            e.Property(c => c.Name).HasMaxLength(100).IsRequired();
            e.Property(c => c.Host).HasMaxLength(255).IsRequired();
            e.Property(c => c.Username).HasMaxLength(63).IsRequired();
            e.Property(c => c.ProtectedPassword).IsRequired();
            e.Property(c => c.RuntimeUsername).HasMaxLength(63);
            e.Property(c => c.SslMode).HasMaxLength(16).IsRequired();
            e.Property(c => c.CertificateValidation).HasMaxLength(16).IsRequired();
            e.Property(c => c.RootCertificateFile).HasMaxLength(255);
            e.Property(c => c.MaintenanceDatabase).HasMaxLength(63).IsRequired();
            e.Property(c => c.CreatedBy).HasMaxLength(256);
            e.Property(c => c.UpdatedBy).HasMaxLength(256);
            e.Property(c => c.Version).IsConcurrencyToken();
            // One profile per connector type, enforced by the database (also under concurrent requests).
            e.HasIndex(c => c.ConnectorType).IsUnique();
        });
        builder.Entity<ProjectDatabase>(e =>
        {
            e.ToTable("ci_project_databases");
            e.HasKey(d => d.Id);
            e.Property(d => d.ProjectId).HasMaxLength(63).IsRequired();
            e.Property(d => d.Provider).HasConversion<string>().HasMaxLength(16);
            e.Property(d => d.State).HasMaxLength(16).IsRequired();
            e.Property(d => d.Location).HasMaxLength(255).IsRequired();
            e.Property(d => d.FallbackReason).HasMaxLength(1000);
            e.Property(d => d.CreatedBy).HasMaxLength(256);
            e.Property(d => d.RetiredReason).HasMaxLength(500);
            e.Property(d => d.LastCheckMessage).HasMaxLength(1000);
            e.HasIndex(d => d.Slot).IsUnique();
            e.HasIndex(d => new { d.Provider, d.Location }).IsUnique();
            e.HasIndex(d => d.ProjectId);
            // At most one active database per project: the mapping switch is atomic and cannot produce split-brain storage.
            e.HasIndex(d => d.ProjectId, "IX_ci_project_databases_ProjectId_Active").IsUnique().HasFilter("\"State\" = 'active'");
        });
        builder.Entity<StorageJob>(e =>
        {
            e.ToTable("ci_storage_jobs");
            e.HasKey(j => j.Id);
            e.Property(j => j.ProjectId).HasMaxLength(63).IsRequired();
            e.Property(j => j.Method).HasMaxLength(16).IsRequired();
            e.Property(j => j.TargetProvider).HasConversion<string>().HasMaxLength(16);
            e.Property(j => j.Status).HasMaxLength(16).IsRequired();
            e.Property(j => j.Phase).HasMaxLength(64);
            e.Property(j => j.Message).HasMaxLength(2000);
            e.Property(j => j.Error).HasMaxLength(4000);
            e.Property(j => j.RequestedBy).HasMaxLength(256).IsRequired();
            e.Property(j => j.RequestedById).HasMaxLength(450);
            e.HasIndex(j => new { j.ProjectId, j.CreatedAt });
            // At most one open (queued, running or validating) job per project.
            e.HasIndex(j => j.ProjectId, "IX_ci_storage_jobs_ProjectId_Open").IsUnique().HasFilter("\"Status\" IN ('queued', 'running', 'validating')");
        });
        // AI chat (management database; conversations are private to their user).
        builder.Entity<ChatConversation>(e =>
        {
            e.ToTable("ci_chat_conversations");
            e.HasKey(c => c.Id);
            e.Property(c => c.UserId).HasMaxLength(450).IsRequired();
            e.Property(c => c.Title).HasMaxLength(200).IsRequired();
            e.Property(c => c.Model).HasMaxLength(300);
            e.Property(c => c.ScopeMode).HasMaxLength(16).IsRequired();
            e.Property(c => c.ProjectIdsJson).IsRequired();
            e.Property(c => c.ProjectSearch).IsRequired();
            e.Property(c => c.WebSearch).IsRequired();
            e.Property(c => c.DocumentationOnly).IsRequired();
            e.Property(c => c.MemoryEnabled).IsRequired();
            e.Property(c => c.ShowReasoning).IsRequired();
            e.Property(c => c.LastAnswerStatus).HasMaxLength(16);
            e.HasMany(c => c.Messages).WithOne().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.UserId, c.UpdatedAt });
            e.HasIndex(c => c.UpdatedAt);
        });
        builder.Entity<ChatMessage>(e =>
        {
            e.ToTable("ci_chat_messages");
            e.HasKey(m => m.Id);
            e.Property(m => m.Role).HasMaxLength(16).IsRequired();
            e.Property(m => m.Content).IsRequired();
            e.Property(m => m.Status).HasMaxLength(16).IsRequired();
            e.Property(m => m.Error).HasMaxLength(2000);
            e.Property(m => m.Model).HasMaxLength(300);
            e.Property(m => m.MemoryProposal).HasMaxLength(4000);
            e.Property(m => m.Feedback).HasMaxLength(16);
            e.Property(m => m.Accelerator).HasMaxLength(200);
            e.HasIndex(m => new { m.ConversationId, m.Id });
        });
        builder.Entity<ChatUsageRecord>(e =>
        {
            e.ToTable("ci_chat_usage");
            e.HasKey(u => u.Id);
            e.Property(u => u.UserId).HasMaxLength(450).IsRequired();
            e.Property(u => u.Model).HasMaxLength(300).IsRequired();
            e.Property(u => u.Channel).HasMaxLength(16).IsRequired();
            e.Property(u => u.Status).HasMaxLength(16).IsRequired();
            e.Property(u => u.Feedback).HasMaxLength(16);
            e.HasIndex(u => u.Timestamp);
            e.HasIndex(u => new { u.UserId, u.Timestamp });
            e.HasIndex(u => u.MessageId);
        });
        // Token analytics: counts per measured request (no content), and their daily rollups (kept after the raw retention).
        builder.Entity<TokenAnalytics.TokenUsageRecord>(e =>
        {
            e.ToTable("ci_token_usage");
            e.HasKey(u => u.Id);
            e.Property(u => u.Channel).HasMaxLength(TokenAnalytics.TokenUsageRecord.ChannelLength).IsRequired();
            e.Property(u => u.Operation).HasMaxLength(TokenAnalytics.TokenUsageRecord.OperationLength).IsRequired();
            e.Property(u => u.ProjectId).HasMaxLength(TokenAnalytics.TokenUsageRecord.ProjectLength);
            e.Property(u => u.UserId).HasMaxLength(TokenAnalytics.TokenUsageRecord.UserLength);
            e.Property(u => u.ClientKind).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientKindLength).IsRequired();
            e.Property(u => u.ClientId).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientIdLength);
            e.Property(u => u.ClientName).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientNameLength);
            e.Property(u => u.EstimationMethod).HasMaxLength(TokenAnalytics.TokenUsageRecord.MethodLength).IsRequired();
            e.Property(u => u.CountingMethod).HasMaxLength(TokenAnalytics.TokenUsageRecord.MethodLength).IsRequired();
            // The day leads: the rollup, the retention and every period read one key range.
            e.HasIndex(u => new { u.Day, u.Id });
            e.HasIndex(u => new { u.UserId, u.Day });
        });
        builder.Entity<TokenAnalytics.TokenUsageDaily>(e =>
        {
            e.ToTable("ci_token_usage_daily");
            e.HasKey(d => d.Id);
            e.Property(d => d.Channel).HasMaxLength(TokenAnalytics.TokenUsageRecord.ChannelLength).IsRequired();
            e.Property(d => d.Operation).HasMaxLength(TokenAnalytics.TokenUsageRecord.OperationLength).IsRequired();
            e.Property(d => d.ProjectId).HasMaxLength(TokenAnalytics.TokenUsageRecord.ProjectLength).IsRequired();
            e.Property(d => d.UserId).HasMaxLength(TokenAnalytics.TokenUsageRecord.UserLength).IsRequired();
            e.Property(d => d.ClientKind).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientKindLength).IsRequired();
            e.Property(d => d.ClientId).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientIdLength).IsRequired();
            e.Property(d => d.ClientName).HasMaxLength(TokenAnalytics.TokenUsageRecord.ClientNameLength).IsRequired();
            e.Property(d => d.CountingMethod).HasMaxLength(TokenAnalytics.TokenUsageRecord.MethodLength).IsRequired();
            e.HasIndex(d => d.Day);
            e.HasIndex(d => new { d.UserId, d.Day });
        });
        // The model runtime's events, kept for the audit until the chat settings' retention deletes them (never by default).
        builder.Entity<ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord>(e =>
        {
            e.ToTable("ci_chat_model_events");
            e.HasKey(m => m.Id);
            e.Property(m => m.Model).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ModelLength).IsRequired();
            e.Property(m => m.Kind).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.KindLength).IsRequired();
            e.Property(m => m.Actor).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ActorLength);
            e.Property(m => m.Reason).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ReasonLength);
            e.Property(m => m.Detail).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.DetailLength);
            e.Property(m => m.Schedule).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ScheduleLength);
            e.Property(m => m.ForModel).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ModelLength);
            e.Property(m => m.InstanceId).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.InstanceLength);
            e.Property(m => m.LoadOutcome).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ClassLength);
            e.Property(m => m.LoadChoice).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ClassLength);
            e.Property(m => m.LoadGpuFit).HasMaxLength(ContextIndex.Modules.Chat.Runtime.ChatModelEventRecord.ClassLength);
            e.HasIndex(m => m.At);
            e.HasIndex(m => new { m.Model, m.At });
            e.HasIndex(m => new { m.Kind, m.At });
        });
        builder.Entity<ChatUserSettings>(e =>
        {
            e.ToTable("ci_chat_user_settings");
            e.HasKey(u => u.UserId);
            e.Property(u => u.UserId).HasMaxLength(450);
            e.Property(u => u.LastModel).HasMaxLength(300);
        });
        // Notifications (docs/NOTIFICATIONS.md): the outbox / delivery log, webhooks (URL and secrets encrypted), subscriptions and targets.
        builder.Entity<NotificationDelivery>(e =>
        {
            e.ToTable("ci_notification_deliveries");
            e.HasKey(d => d.Id);
            e.Property(d => d.EventType).HasMaxLength(64).IsRequired();
            e.Property(d => d.Severity).HasMaxLength(16).IsRequired();
            e.Property(d => d.Channel).HasMaxLength(16).IsRequired();
            e.Property(d => d.UserId).HasMaxLength(450);
            e.Property(d => d.Target).HasMaxLength(320).IsRequired();
            e.Property(d => d.Culture).HasMaxLength(8).IsRequired();
            e.Property(d => d.Title).HasMaxLength(300).IsRequired();
            e.Property(d => d.Body).HasMaxLength(1000).IsRequired();
            e.Property(d => d.Link).HasMaxLength(500);
            e.Property(d => d.ProjectId).HasMaxLength(63);
            e.Property(d => d.DedupKey).HasMaxLength(300).IsRequired();
            e.Property(d => d.Status).HasMaxLength(16).IsRequired();
            e.Property(d => d.LastError).HasMaxLength(500);
            e.HasIndex(d => new { d.Status, d.NextAttemptAt });
            e.HasIndex(d => new { d.DedupKey, d.CreatedAt });
            e.HasIndex(d => new { d.UserId, d.CreatedAt });
            e.HasIndex(d => new { d.WebhookId, d.CreatedAt });
            e.HasIndex(d => d.CreatedAt);
        });
        builder.Entity<NotificationWebhook>(e =>
        {
            e.ToTable("ci_notification_webhooks");
            e.HasKey(w => w.Id);
            e.Property(w => w.OwnerUserId).HasMaxLength(450);
            e.Property(w => w.Name).HasMaxLength(100).IsRequired();
            e.Property(w => w.ProtectedUrl).IsRequired();
            e.Property(w => w.Display).HasMaxLength(300).IsRequired();
            e.Property(w => w.Format).HasMaxLength(16).IsRequired();
            e.Property(w => w.SecretHeaderName).HasMaxLength(100);
            e.Property(w => w.EventTypesJson).IsRequired();
            e.Property(w => w.MinSeverity).HasMaxLength(16).IsRequired();
            e.Property(w => w.Language).HasMaxLength(8).IsRequired();
            e.Property(w => w.CreatedBy).HasMaxLength(256);
            e.Property(w => w.LastError).HasMaxLength(500);
            e.HasIndex(w => w.OwnerUserId);
        });
        builder.Entity<NotificationPreference>(e =>
        {
            e.ToTable("ci_notification_preferences");
            e.HasKey(p => new { p.UserId, p.EventType, p.Channel });
            e.Property(p => p.UserId).HasMaxLength(450);
            e.Property(p => p.EventType).HasMaxLength(64);
            e.Property(p => p.Channel).HasMaxLength(16);
            e.HasIndex(p => p.EventType);
        });
        builder.Entity<NotificationUserSettings>(e =>
        {
            e.ToTable("ci_notification_user_settings");
            e.HasKey(u => u.UserId);
            e.Property(u => u.UserId).HasMaxLength(450);
            e.Property(u => u.Language).HasMaxLength(8);
            e.Property(u => u.TelegramChatId).HasMaxLength(64);
            e.Property(u => u.TelegramVerifiedBy).HasMaxLength(256);
            e.Property(u => u.TelegramCodeHash).HasMaxLength(64);
            e.Property(u => u.TimeZoneId).HasMaxLength(64);
        });
        builder.Entity<PluginApproval>(e =>
        {
            e.ToTable("ci_plugin_approvals");
            e.HasKey(a => a.Id);
            e.Property(a => a.PluginId).HasMaxLength(200).IsRequired();
            e.Property(a => a.DisplayName).HasMaxLength(200);
            e.Property(a => a.Version).HasMaxLength(200);
            e.Property(a => a.AssemblyName).HasMaxLength(256);
            e.Property(a => a.RelativePath).HasMaxLength(1024).IsRequired();
            e.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
            e.Property(a => a.ManifestSha256).HasMaxLength(64).IsRequired();
            e.Property(a => a.DependenciesJson).IsRequired();
            e.Property(a => a.ApprovedBy).HasMaxLength(256).IsRequired();
            e.Property(a => a.ApprovedById).HasMaxLength(450);
            e.Property(a => a.Note).HasMaxLength(1000);
            e.Property(a => a.RevokedBy).HasMaxLength(300);
            e.Ignore(a => a.Dependencies);
            e.Ignore(a => a.IsActive);
            e.HasIndex(a => a.Sha256);
            e.HasIndex(a => a.RevokedAt);
        });
        builder.Entity<PluginPublisherKey>(e =>
        {
            e.ToTable("ci_plugin_publisher_keys");
            e.HasKey(k => k.Id);
            e.Property(k => k.Name).HasMaxLength(200).IsRequired();
            e.Property(k => k.Fingerprint).HasMaxLength(64).IsRequired();
            e.Property(k => k.PublicKey).HasMaxLength(1024).IsRequired();
            e.Property(k => k.Algorithm).HasMaxLength(32).IsRequired();
            e.Property(k => k.AddedBy).HasMaxLength(256).IsRequired();
            e.Property(k => k.AddedById).HasMaxLength(450);
            e.Property(k => k.Note).HasMaxLength(1000);
            e.Property(k => k.RemovedBy).HasMaxLength(256);
            e.HasIndex(k => k.Fingerprint);
        });
        builder.Entity<PluginLicenseFile>(e =>
        {
            e.ToTable("ci_plugin_licenses");
            e.HasKey(l => l.Id);
            e.Property(l => l.PluginId).HasMaxLength(100).IsRequired();
            e.Property(l => l.Content).IsRequired();
            e.Property(l => l.Sha256).HasMaxLength(64).IsRequired();
            e.Property(l => l.FileName).HasMaxLength(256);
            e.Property(l => l.LicenseId).HasMaxLength(100);
            e.Property(l => l.Licensee).HasMaxLength(200);
            e.Property(l => l.UploadedBy).HasMaxLength(256).IsRequired();
            e.Property(l => l.UploadedById).HasMaxLength(450);
            e.Property(l => l.RemovedBy).HasMaxLength(256);
            e.HasIndex(l => new { l.PluginId, l.RemovedAt });
        });
        builder.Entity<PluginProtectedEntry>(e =>
        {
            e.ToTable("ci_plugin_protected_values");
            e.HasKey(v => new { v.PluginId, v.Key });
            e.Property(v => v.PluginId).HasMaxLength(100);
            e.Property(v => v.Key).HasMaxLength(64);
            e.Property(v => v.Value).IsRequired();
        });
        builder.Entity<Plugins.Data.PluginDataRecord>(e =>
        {
            e.ToTable("ci_plugin_data");
            e.HasKey(d => d.Id);
            e.Property(d => d.PluginId).HasMaxLength(100).IsRequired();
            e.Property(d => d.ProjectId).HasMaxLength(63).IsRequired();
            e.Property(d => d.Collection).HasMaxLength(64).IsRequired();
            e.Property(d => d.Key).HasMaxLength(256).IsRequired();
            e.Property(d => d.Kind).HasMaxLength(8).IsRequired();
            e.Property(d => d.ContentType).HasMaxLength(100);
            e.Property(d => d.Value).IsRequired();
            e.Property(d => d.Sha256).HasMaxLength(64).IsRequired();
            e.Property(d => d.Version).IsConcurrencyToken();
            e.Property(d => d.Tags).HasMaxLength(1100).IsRequired();
            e.Property(d => d.CreatedBy).HasMaxLength(256).IsRequired();
            e.Property(d => d.UpdatedBy).HasMaxLength(256).IsRequired();
            e.HasIndex(d => new { d.PluginId, d.ProjectId, d.Collection, d.Key }).IsUnique();
            e.HasIndex(d => d.ProjectId);
            e.HasIndex(d => d.ExpiresAt);
        });
        builder.Entity<Plugins.Data.PluginDataQuota>(e =>
        {
            e.ToTable("ci_plugin_data_quotas");
            e.HasKey(q => q.PluginId);
            e.Property(q => q.PluginId).HasMaxLength(100);
            e.Property(q => q.UpdatedBy).HasMaxLength(256).IsRequired();
        });
        builder.Entity<Plugins.Data.PluginDataCollection>(e =>
        {
            e.ToTable("ci_plugin_data_collections");
            e.HasKey(c => new { c.PluginId, c.Collection });
            e.Property(c => c.PluginId).HasMaxLength(100);
            e.Property(c => c.Collection).HasMaxLength(64);
        });
        builder.Entity<PluginPermissionGrant>(e =>
        {
            e.ToTable("ci_plugin_permission_grants");
            e.HasKey(g => new { g.PluginId, g.PermissionId });
            e.Property(g => g.PluginId).HasMaxLength(100);
            e.Property(g => g.PermissionId).HasMaxLength(300);
            e.Property(g => g.Scope).HasMaxLength(400).IsRequired();
            e.Property(g => g.PluginVersion).HasMaxLength(64);
            e.Property(g => g.DecidedBy).HasMaxLength(256).IsRequired();
            e.Property(g => g.DecidedById).HasMaxLength(450);
        });
        builder.Entity<PluginCredentialEntry>(e =>
        {
            e.ToTable("ci_plugin_credentials");
            e.HasKey(c => new { c.PluginId, c.Name });
            e.Property(c => c.PluginId).HasMaxLength(100);
            e.Property(c => c.Name).HasMaxLength(64);
            e.Property(c => c.ProtectedValue).IsRequired();
            e.Property(c => c.UpdatedBy).HasMaxLength(256).IsRequired();
            e.Property(c => c.UpdatedById).HasMaxLength(450);
        });
        ConfigureClientSync(builder);
        UsageDbFunctionTranslations.Register(builder, IsSqlite);
    }

    /// <summary>
    /// The client agent tables (Modules.ClientSync): devices and their token hashes, enrollment code hashes, the ownership of personal projects,
    /// synced folders with their manifest pointer and counters, sync sessions and the storage used per user. No paths and no content.
    /// </summary>
    private static void ConfigureClientSync(ModelBuilder builder)
    {
        builder.Entity<AgentDevice>(e =>
        {
            e.ToTable("ci_agent_devices");
            e.HasKey(d => d.Id);
            e.Property(d => d.OwnerUserId).HasMaxLength(ClientSyncLimits.UserIdLength).IsRequired();
            e.Property(d => d.Name).HasMaxLength(ClientSyncLimits.DeviceNameLength).IsRequired();
            e.Property(d => d.Platform).HasMaxLength(ClientSyncLimits.PlatformLength).IsRequired();
            e.Property(d => d.OsDescription).HasMaxLength(ClientSyncLimits.OsDescriptionLength);
            e.Property(d => d.AgentVersion).HasMaxLength(ClientSyncLimits.AgentVersionLength);
            e.Property(d => d.EnrolledVia).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            e.Property(d => d.LastSeenIp).HasMaxLength(ClientSyncLimits.IpAddressLength);
            e.Property(d => d.TokenPrefix).HasMaxLength(ClientSyncLimits.TokenPrefixLength).IsRequired();
            e.Property(d => d.TokenHash).HasMaxLength(ClientSyncLimits.HashLength).IsRequired();
            e.Property(d => d.PreviousTokenHash).HasMaxLength(ClientSyncLimits.HashLength);
            e.Property(d => d.RevokedBy).HasMaxLength(ClientSyncLimits.ActorLength);
            e.Property(d => d.RevokedReason).HasMaxLength(ClientSyncLimits.ReasonLength);
            e.Property(d => d.PublicKey).HasMaxLength(ClientSyncLimits.PublicKeyLength);
            e.HasIndex(d => d.OwnerUserId);
            e.HasIndex(d => d.TokenPrefix);
        });
        builder.Entity<AgentEnrollmentCode>(e =>
        {
            e.ToTable("ci_agent_enrollment_codes");
            e.HasKey(c => c.Id);
            e.Property(c => c.OwnerUserId).HasMaxLength(ClientSyncLimits.UserIdLength).IsRequired();
            e.Property(c => c.CodeHash).HasMaxLength(ClientSyncLimits.HashLength).IsRequired();
            e.Property(c => c.Purpose).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            e.Property(c => c.CreatedBy).HasMaxLength(ClientSyncLimits.ActorLength).IsRequired();
            e.HasIndex(c => c.CodeHash).IsUnique();
            e.HasIndex(c => c.OwnerUserId);
        });
        builder.Entity<AgentConnectRequest>(e =>
        {
            e.ToTable("ci_agent_connect_requests");
            e.HasKey(r => r.Id);
            e.Property(r => r.DeviceCodeHash).HasMaxLength(ClientSyncLimits.HashLength).IsRequired();
            e.Property(r => r.UserCodeHash).HasMaxLength(ClientSyncLimits.HashLength).IsRequired();
            e.Property(r => r.DeviceName).HasMaxLength(ClientSyncLimits.DeviceNameLength).IsRequired();
            e.Property(r => r.Platform).HasMaxLength(ClientSyncLimits.PlatformLength).IsRequired();
            e.Property(r => r.OsDescription).HasMaxLength(ClientSyncLimits.OsDescriptionLength);
            e.Property(r => r.AgentVersion).HasMaxLength(ClientSyncLimits.AgentVersionLength);
            e.Property(r => r.RequestIp).HasMaxLength(ClientSyncLimits.IpAddressLength);
            e.Property(r => r.State).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            e.Property(r => r.DecidedByUserId).HasMaxLength(ClientSyncLimits.UserIdLength);
            e.HasIndex(r => r.DeviceCodeHash).IsUnique();
            e.HasIndex(r => r.UserCodeHash).IsUnique();
            e.HasIndex(r => r.ExpiresAt);
        });
        builder.Entity<PersonalProject>(e =>
        {
            e.ToTable("ci_personal_projects");
            e.HasKey(p => p.ProjectId);
            e.Property(p => p.ProjectId).HasMaxLength(63);
            e.Property(p => p.OwnerUserId).HasMaxLength(ClientSyncLimits.UserIdLength).IsRequired();
            e.Property(p => p.SuspendedBy).HasMaxLength(ClientSyncLimits.ActorLength);
            // Deleting the project (the normal project deletion) removes its ownership row.
            e.HasOne<Project>().WithMany().HasForeignKey(p => p.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.OwnerUserId);
        });
        builder.Entity<ClientSource>(e =>
        {
            e.ToTable("ci_client_sources");
            e.HasKey(s => s.FolderId);
            e.Property(s => s.ProjectId).HasMaxLength(63).IsRequired();
            e.Property(s => s.OwnerUserId).HasMaxLength(ClientSyncLimits.UserIdLength).IsRequired();
            e.Property(s => s.DisplayName).HasMaxLength(ClientSyncLimits.DisplayNameLength).IsRequired();
            e.Property(s => s.GitRemote).HasMaxLength(ClientSyncLimits.GitRemoteLength);
            e.Property(s => s.ManifestHash).HasMaxLength(ClientSyncLimits.HashLength);
            e.Property(s => s.State).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            // A synced folder is a source folder of its project: removing the folder (or deleting the project) removes the row.
            e.HasOne<SourceFolder>().WithMany().HasForeignKey(s => s.FolderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(s => new { s.DeviceId, s.RootId }).IsUnique();
            e.HasIndex(s => s.OwnerUserId);
            e.HasIndex(s => s.ProjectId);
        });
        builder.Entity<ClientSyncSession>(e =>
        {
            e.ToTable("ci_client_sync_sessions");
            e.HasKey(s => s.Id);
            e.Property(s => s.Mode).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            e.Property(s => s.State).HasMaxLength(ClientSyncLimits.StateLength).IsRequired();
            e.Property(s => s.Error).HasMaxLength(ClientSyncLimits.ErrorLength);
            e.HasOne<ClientSource>().WithMany().HasForeignKey(s => s.SourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(s => new { s.SourceId, s.State });
        });
        builder.Entity<ClientStorageUsage>(e =>
        {
            e.ToTable("ci_client_storage");
            e.HasKey(s => s.OwnerUserId);
            e.Property(s => s.OwnerUserId).HasMaxLength(ClientSyncLimits.UserIdLength);
            e.Property(s => s.SuspendedBy).HasMaxLength(ClientSyncLimits.ActorLength);
            e.Property(s => s.SuspensionReason).HasMaxLength(ClientSyncLimits.StateLength);
            e.Property(s => s.Groups).HasMaxLength(ClientSyncLimits.GroupsLength);
            e.HasIndex(s => s.DeletionDueAt);
        });
    }
}

/// <summary>Distinguishes cached EF models per provider (conventions differ between SQLite and PostgreSQL).</summary>
public sealed class ProviderAwareModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), context.Database.ProviderName, designTime);
}
