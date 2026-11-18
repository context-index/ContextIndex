// Optional .NET Aspire developer orchestration. No Docker requirement for SQLite mode.
var builder = DistributedApplication.CreateBuilder(args);
builder.AddProject<Projects.ContextIndex_Web>("contextindex-web");
builder.Build().Run();
