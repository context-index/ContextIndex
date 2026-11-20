using ContextIndex.Core.Storage;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>
/// Startup check of the databases: management schema (<see cref="SchemaMigrator"/>, with the owner's migration rights), the
/// knowledge schema of the shared tables, and the role seed. Project databases are checked when they are first opened.
/// </summary>
public sealed class DatabaseInitializer(IServiceScopeFactory scopeFactory, SchemaMigrator migrator, ILogger<DatabaseInitializer> logger)
{
    /// <summary>Web host semantics (creates new databases, upgrades per <c>AutomaticUpgradeMode</c>).</summary>
    public Task InitializeAsync(CancellationToken cancellationToken) => InitializeAsync(SchemaOwner.WebHost, cancellationToken);

    public async Task<MigrationResult> InitializeAsync(SchemaOwner owner, CancellationToken cancellationToken, MigrationRequest? request = null)
    {
        var result = await migrator.EnsureAsync(request ?? new MigrationRequest(owner), cancellationToken);
        foreach (var warning in result.Warnings) logger.LogWarning("{Warning}", warning);
        using var scope = scopeFactory.CreateScope();
        var policy = owner == SchemaOwner.MigrateCommand
            ? new KnowledgeSchemaPolicy(AllowUpgrade: true, AllowUpgradeWithoutBackup: request?.BackupConfirmed == true)
            : scope.ServiceProvider.GetService<KnowledgeSchemaPolicy>() ?? KnowledgeSchemaPolicy.NoUpgrades;
        await scope.ServiceProvider.GetRequiredService<IKnowledgeSchemaInitializer>().EnsureSchemaAsync(policy, cancellationToken);
        if (owner == SchemaOwner.McpStdio) return result;
        var setup = scope.ServiceProvider.GetService<SetupService>();
        if (setup is not null)
        {
            await setup.EnsureRolesAsync();
            // The one-time setup token belongs to the web host process that serves the setup page.
            if (owner == SchemaOwner.WebHost && await setup.IsSetupRequiredAsync(cancellationToken))
            {
                var token = scope.ServiceProvider.GetRequiredService<SetupToken>();
                logger.LogWarning("ContextIndex has no users yet. Complete the first-run setup in the browser. " +
                                  "Setup from a non-local address requires this one-time token: {SetupToken}", token.Value);
            }
        }
        return result;
    }
}
