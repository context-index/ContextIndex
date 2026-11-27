using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Explorer;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Hierarchy;
using ContextIndex.Modules.Knowledge.Projects;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Knowledge;

public static class KnowledgeModule
{
    public static IServiceCollection AddKnowledgeModule(this IServiceCollection services)
    {
        services.TryAddScoped<ProjectScopeService>();
        services.TryAddScoped<SearchService>();
        services.TryAddScoped<DocumentService>();
        services.TryAddScoped<HierarchyService>();
        services.TryAddScoped<GraphService>();
        services.TryAddScoped<TableDetailsService>();
        services.TryAddScoped<ProjectInfoService>();
        services.TryAddScoped<ProjectStructureService>();
        services.AddMemoryCache();
        services.TryAddScoped<GraphExplorerService>();
        services.TryAddScoped<Attachments.AttachmentLookup>();
        services.TryAddScoped<Attachments.AttachmentService>();
        return services;
    }
}
