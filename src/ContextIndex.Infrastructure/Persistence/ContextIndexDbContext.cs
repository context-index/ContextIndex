using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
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
    : IdentityDbContext<ApplicationUser>(options), IProjectsDb, IIndexingDb, IIdentityDb, IReportsDb
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<SourceFolder> SourceFolders => Set<SourceFolder>();
    public DbSet<ProjectLink> ProjectLinks => Set<ProjectLink>();
    public DbSet<IndexRun> IndexRuns => Set<IndexRun>();
    public DbSet<IndexDiagnostic> IndexDiagnostics => Set<IndexDiagnostic>();
    public DbSet<ProjectPermission> ProjectPermissions => Set<ProjectPermission>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<UsageEvent> UsageEvents => Set<UsageEvent>();
    public DbSet<SettingEntry> Settings => Set<SettingEntry>();
    public DbSet<EmbeddingProfile> EmbeddingProfiles => Set<EmbeddingProfile>();
    public DbSet<PluginApproval> PluginApprovals => Set<PluginApproval>();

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
            e.HasIndex(d => d.RunId);
            e.HasIndex(d => new { d.ProjectId, d.Id });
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
            e.HasIndex(u => u.Timestamp);
            e.HasIndex(u => new { u.Operation, u.Timestamp });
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
            e.Property(p => p.QueryPrefix).HasMaxLength(64);
            e.Property(p => p.PassagePrefix).HasMaxLength(64);
            e.Property(p => p.Revision).HasMaxLength(128);
            e.Ignore(p => p.ModelKey);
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
    }
}

/// <summary>Distinguishes cached EF models per provider (conventions differ between SQLite and PostgreSQL).</summary>
public sealed class ProviderAwareModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => (context.GetType(), context.Database.ProviderName, designTime);
}
