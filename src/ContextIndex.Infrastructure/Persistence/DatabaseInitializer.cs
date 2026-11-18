using ContextIndex.Core.Storage;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Applies migrations (schema versioning), initializes the knowledge store and seeds roles at startup.</summary>
public sealed class DatabaseInitializer(IServiceScopeFactory scopeFactory, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count > 0) logger.LogInformation("Applying {Count} database migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await db.Database.MigrateAsync(cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IKnowledgeSchemaInitializer>().InitializeAsync(cancellationToken);
        var setup = scope.ServiceProvider.GetService<SetupService>();
        if (setup is not null)
        {
            await setup.EnsureRolesAsync();
            if (await setup.IsSetupRequiredAsync(cancellationToken))
            {
                var token = scope.ServiceProvider.GetRequiredService<SetupToken>();
                logger.LogWarning("ContextIndex has no users yet. Complete the first-run setup in the browser. " +
                                  "Setup from a non-local address requires this one-time token: {SetupToken}", token.Value);
            }
        }
    }
}
