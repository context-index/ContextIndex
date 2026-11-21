// Optional .NET Aspire orchestration for ContextIndex.
//  - Default ("sqlite" profile): runs the web host with SQLite and the Aspire dashboard. No Docker required.
//  - "postgres" profile (ContextIndex:UsePostgres=true): adds a PostgreSQL + pgvector container (requires Docker/Podman).
var builder = DistributedApplication.CreateBuilder(args);

// Registered by path (Aspire 17, Aspire.Hosting.Dotnet); the AppHost builds the web host when it starts.
var web = builder.AddDotnetProject("contextindex", Path.Combine(builder.AppHostDirectory, "..", "ContextIndex.Web", "ContextIndex.Web.csproj"))
    .WithEnvironment("ContextIndex__DataDirectory", Path.Combine(builder.AppHostDirectory, ".data"));

if (string.Equals(builder.Configuration["ContextIndex:UsePostgres"], "true", StringComparison.OrdinalIgnoreCase))
{
    var postgres = builder.AddPostgres("postgres")
        .WithImage("pgvector/pgvector", "pg17")
        .WithDataVolume("contextindex-postgres");
    var database = postgres.AddDatabase("contextindex-db", "contextindex");
    web.WithReference(database)
        .WaitFor(database)
        .WithEnvironment("ContextIndex__Database__Provider", "PostgreSql")
        .WithEnvironment("ContextIndex__Database__ConnectionString", database.Resource.ConnectionStringExpression);
}

builder.Build().Run();
