// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
