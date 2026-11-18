using ContextIndex.Application;
using ContextIndex.Domain;
using Microsoft.Extensions.DependencyInjection;
namespace ContextIndex.Infrastructure;
public static class Services
{
    public static IServiceCollection AddContextIndex(this IServiceCollection services, string dbPath, string? storageProvider = null)
    {
        var full=Path.GetFullPath(dbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var builder=new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource=full,Mode=Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate };
        var model = Environment.GetEnvironmentVariable("CONTEXTINDEX_EMBEDDING_MODEL");
        if (!string.IsNullOrWhiteSpace(model))
            services.AddSingleton<IEmbeddingProvider>(_ => new OllamaEmbeddingProvider(model,
                Environment.GetEnvironmentVariable("CONTEXTINDEX_EMBEDDING_ENDPOINT") ?? "http://127.0.0.1:11434"));
        var providerType = storageProvider ?? Environment.GetEnvironmentVariable("CONTEXTINDEX_STORAGE") ?? "sqlite";
        if (providerType.Equals("postgres", StringComparison.OrdinalIgnoreCase))
        {
            var postgresConnection = Environment.GetEnvironmentVariable("CONTEXTINDEX_POSTGRES_CONNECTION")
                ?? throw new InvalidOperationException("CONTEXTINDEX_POSTGRES_CONNECTION is required when CONTEXTINDEX_STORAGE=postgres.");
            services.AddSingleton<IKnowledgeStore>(sp => new PostgresKnowledgeStore(postgresConnection,
                sp.GetService<IEmbeddingProvider>()));
        }
        else if (providerType.Equals("sqlite", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IKnowledgeStore>(sp => new SqliteKnowledgeStore(builder.ToString(),
                sp.GetService<IEmbeddingProvider>()));
        else throw new InvalidOperationException("Unknown CONTEXTINDEX_STORAGE provider.");
        services.AddSingleton(new IndexOptions());
        services.AddSingleton<IFileAnalyzer, StructuredMarkdownAnalyzer>();
        services.AddSingleton<IFileAnalyzer, SourceCodeAnalyzer>();
        services.AddSingleton<IIndexService,IndexService>();
        services.AddSingleton<RelationExplorer>();
        return services;
    }
}
