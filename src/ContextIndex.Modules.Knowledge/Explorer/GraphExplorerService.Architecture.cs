// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Explorer;

public sealed partial class GraphExplorerService
{
    private const int AutoCollapseMembers = 25;

    /// <summary>Entity kinds that are architecture components by themselves.</summary>
    private static readonly string[] ComponentKinds =
    [
        EntityKinds.Application, EntityKinds.Module, EntityKinds.Service, EntityKinds.Feature, EntityKinds.Endpoint, EntityKinds.Package,
        EntityKinds.Database, EntityKinds.Schema, EntityKinds.Table, EntityKinds.View, EntityKinds.Procedure, EntityKinds.SqlFunction, EntityKinds.Trigger,
    ];

    /// <summary>Framework base types that identify a role (compiler-resolved full names and the short names of unresolved references).</summary>
    private static readonly (string Role, string[] Keys)[] RoleBaseTypes =
    [
        (ExplorerRoles.Worker, ["type:microsoft.extensions.hosting.backgroundservice", "type:backgroundservice", "type:microsoft.extensions.hosting.ihostedservice", "type:ihostedservice"]),
        (ExplorerRoles.DataAccess, ["type:microsoft.entityframeworkcore.dbcontext", "type:dbcontext", "type:microsoft.aspnetcore.identity.entityframeworkcore.identitydbcontext", "type:identitydbcontext"]),
        (ExplorerRoles.Api, ["type:microsoft.aspnetcore.mvc.controllerbase", "type:controllerbase", "type:microsoft.aspnetcore.mvc.controller", "type:controller"]),
        (ExplorerRoles.Realtime, ["type:microsoft.aspnetcore.signalr.hub", "type:hub"]),
    ];

    /// <summary>Naming conventions (inferred roles): class name suffix → role.</summary>
    private static readonly (string Suffix, string Role)[] RoleSuffixes =
    [
        ("Service", ExplorerRoles.Service), ("Repository", ExplorerRoles.DataAccess), ("Worker", ExplorerRoles.Worker), ("Controller", ExplorerRoles.Api),
        ("Handler", ExplorerRoles.Service), ("Client", ExplorerRoles.Client), ("Gateway", ExplorerRoles.Client), ("Api", ExplorerRoles.Client), ("Hub", ExplorerRoles.Realtime),
    ];

    private static readonly string[] TypeKindsForRoles = [EntityKinds.Class, EntityKinds.Record, EntityKinds.Struct];

    private sealed class Component
    {
        public required string Project { get; init; }
        public required EntitySummary Entity { get; init; }
        public required string Role { get; set; }
        public required Certainty RoleCertainty { get; set; }
        public string? Host { get; set; }
        public string Module { get; set; } = "";
        public string Id => EntityId(Project, Entity.Key);
    }

    /// <summary>
    /// Architecture map: per project, the components (applications, modules, services, workers, API controllers and their
    /// endpoints, entry points, data access, database objects, features) grouped by project and module (top-level folder),
    /// and the communication between them aggregated from the relations of their members. Roles say how they are known:
    /// verified (compiler-resolved base type), documented (declared in documentation) or inferred (naming convention).
    /// </summary>
    private async Task<ExplorerGraph> BuildArchitectureAsync(ExplorerContext context, CancellationToken cancellationToken)
    {
        var builder = new ExplorerGraphBuilder(ExplorerViews.Architecture, context.MaxNodes, context.MaxEdges);
        var components = new Dictionary<string, Component>(StringComparer.Ordinal);
        foreach (var project in context.ProjectIds)
        {
            var found = await ForProjectAsync(context, project, () => ComponentsAsync(context, builder, project, cancellationToken), cancellationToken);
            foreach (var component in found ?? []) components.TryAdd(component.Id, component);
        }
        var multiProject = context.ProjectIds.Count > 1;

        // Groups: projects (when several) → modules (top-level folder of the defining file, or the documentation module).
        var modules = components.Values.GroupBy(c => c.Module, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var expanded = new HashSet<string>(context.Request.Expand ?? [], StringComparer.Ordinal);
        var collapsed = modules.Where(m => m.Value.Count > AutoCollapseMembers && !expanded.Contains(m.Key)).Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        // Keep the map within the node limit: collapse the largest modules first.
        var shown = modules.Where(m => !collapsed.Contains(m.Key)).Sum(m => m.Value.Count) + modules.Count + (multiProject ? context.ProjectIds.Count : 0);
        foreach (var module in modules.OrderByDescending(m => m.Value.Count).ThenBy(m => m.Key, StringComparer.Ordinal))
        {
            if (shown <= context.MaxNodes) break;
            if (collapsed.Contains(module.Key) || expanded.Contains(module.Key)) continue;
            collapsed.Add(module.Key);
            shown -= module.Value.Count;
        }

        if (multiProject)
        {
            foreach (var project in context.ProjectIds)
                builder.TryAdd(new ExplorerNode
                {
                    Id = ProjectNodeId(project), Kind = "project", Category = ExplorerCategories.Project, Label = context.ProjectName(project), ProjectId = project,
                    IsGroup = true, Key = EntityKey.Application(project), Role = ExplorerRoles.Application, MemberCount = components.Values.Count(c => c.Project == project),
                    Counts = RoleCounts(components.Values.Where(c => c.Project == project)),
                });
        }
        foreach (var (id, members) in modules.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var project = members[0].Project;
            builder.TryAdd(new ExplorerNode
            {
                Id = id, Kind = "module", Category = ExplorerCategories.Module, Label = ModuleLabel(id), ProjectId = project, Parent = multiProject ? ProjectNodeId(project) : null,
                IsGroup = true, Collapsed = collapsed.Contains(id), Expandable = collapsed.Contains(id), MemberCount = members.Count, Counts = RoleCounts(members),
                Role = ExplorerRoles.Module, RoleCertainty = "inferred",
                Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["boundary"] = "folder", ["path"] = ModulePath(id) },
            });
        }
        string DisplayId(Component component) => collapsed.Contains(component.Module) ? component.Module : component.Id;
        foreach (var component in components.Values.OrderBy(c => RolePriority(c.Role)).ThenBy(c => c.Entity.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (collapsed.Contains(component.Module)) continue;
            var host = component.Host is not null && components.TryGetValue(EntityId(component.Project, component.Host), out var h) && !collapsed.Contains(h.Module) ? h.Id : null;
            builder.TryAdd(new ExplorerNode
            {
                Id = component.Id, Kind = component.Entity.Kind, Category = ExplorerCategories.Entity, Label = component.Entity.Name, Key = component.Entity.Key,
                ProjectId = component.Project, Parent = host ?? component.Module, Role = component.Role, RoleCertainty = component.RoleCertainty.ToWire(),
                Certainty = component.Entity.Certainty, Location = component.Entity.PrimaryLocation, Summary = component.Entity.QualifiedName,
                UncommittedOnly = component.Entity.UncommittedOnly, LocalOnly = component.Entity.LocalOnly, Expandable = true,
            });
        }
        // Hosts that contain endpoints are groups of their endpoints.
        foreach (var hosted in components.Values.Where(c => c.Host is not null).GroupBy(c => EntityId(c.Project, c.Host!), StringComparer.Ordinal))
            if (components.TryGetValue(hosted.Key, out var hostComponent) && builder.Contains(hostComponent.Id))
                builder.Update(hostComponent.Id, n => n with { IsGroup = true, MemberCount = hosted.Count() });

        // Communication between components (aggregated from member relations), within and across projects.
        var owners = new Dictionary<(string Project, string Key), string>();
        foreach (var component in components.Values) owners[(component.Project, component.Entity.Key)] = component.Id;
        foreach (var project in context.ProjectIds)
        {
            var own = components.Values.Where(c => c.Project == project).ToList();
            if (own.Count == 0) continue;
            await ForProjectAsync(context, project, async () =>
            {
                await AddMembersAsync(context, builder, project, own, owners, cancellationToken);
                return own;
            }, cancellationToken);
        }
        var byId = components.Values.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var project in context.ProjectIds)
        {
            var keys = owners.Where(o => o.Key.Project == project).Select(o => o.Key.Key).ToList();
            if (keys.Count == 0) continue;
            var rows = await ForProjectAsync(context, project, () => RelationsBatchedAsync(context, [project], keys, RelationDirection.Outgoing,
                context.RelationKinds?.ToList(), Certainty.Unknown, ExplorerLimits.MaxRelationsScanned, builder, cancellationToken), cancellationToken) ?? [];
            foreach (var relation in rows)
            {
                if (relation.Kind == RelationKinds.Contains) continue;
                if (!owners.TryGetValue((project, relation.FromKey), out var sourceId)) continue;
                if (IsUnresolved(relation)) continue;
                var targetProject = relation.ResolvedProjectId ?? relation.ProjectId;
                if (!owners.TryGetValue((targetProject, relation.TargetKey), out var targetId) || sourceId == targetId) continue;
                var certainty = EffectiveCertainty(relation);
                if (certainty > context.MaxCertainty)
                {
                    if (certainty == Certainty.Inferred) builder.ExcludedInferred++;
                    continue;
                }
                var source = DisplayId(byId[sourceId]);
                var target = DisplayId(byId[targetId]);
                // A host's "exposes" edge to its own endpoint is shown by nesting the endpoint inside the host.
                if (relation.Kind == RelationKinds.Exposes && byId[targetId].Host == byId[sourceId].Entity.Key && byId[targetId].Project == byId[sourceId].Project
                    && source == sourceId && target == targetId)
                    continue;
                var aggregated = relation.FromKey != byId[sourceId].Entity.Key || relation.TargetKey != byId[targetId].Entity.Key || source != sourceId || target != targetId;
                builder.AddRelation(source, target, relation, certainty, aggregated);
            }
        }
        // Contract matches: the same endpoint in two projects connected by a project link (inferred).
        foreach (var relation in await LinkedEndpointRelationsAsync(context, builder, context.ProjectIds, null, cancellationToken))
        {
            if (!components.TryGetValue(EntityId(relation.ProjectId, relation.FromKey), out var client)
                || !components.TryGetValue(EntityId(relation.ResolvedProjectId!, relation.TargetKey), out var server)) continue;
            builder.AddRelation(DisplayId(client), DisplayId(server), relation, Certainty.Inferred, aggregated: collapsed.Contains(client.Module) || collapsed.Contains(server.Module));
        }
        if (components.Count == 0) builder.Notes.Add("No architecture components were found: index code (C#, Dart, SQL, TypeScript, Python, Java, Go, ...) or documentation with front matter to populate the map.");
        builder.Notes.Add("Modules are derived from top-level folders (inferred boundaries); roles are verified (resolved base type), documented or inferred (naming convention) as labelled.");
        context.Projects = await DescribeProjectsAsync(context, context.ProjectIds, cancellationToken);
        var graph = builder.Build(context);

        // Cross-module communication: edges whose ends belong to different modules or projects.
        var moduleOf = graph.Nodes.ToDictionary(n => n.Id, n => byId.TryGetValue(n.Id, out var c) ? c.Module : n.Id, StringComparer.Ordinal);
        return graph with
        {
            Edges = graph.Edges.Select(e => e with { CrossBoundary = moduleOf.GetValueOrDefault(e.Source) != moduleOf.GetValueOrDefault(e.Target) }).ToList(),
        };
    }

    /// <summary>Components of one project.</summary>
    private async Task<List<Component>> ComponentsAsync(ExplorerContext context, ExplorerGraphBuilder builder, string project, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, Component>(StringComparer.Ordinal);
        void Add(EntitySummary entity, string role, Certainty certainty)
        {
            if (result.TryGetValue(entity.Key, out var existing))
            {
                // A stronger role (verified over inferred) replaces a weaker one.
                if (certainty < existing.RoleCertainty) { existing.Role = role; existing.RoleCertainty = certainty; }
                return;
            }
            if (result.Count >= ExplorerLimits.MaxComponentsPerProject)
            {
                builder.ScanLimitReached = true;
                return;
            }
            result[entity.Key] = new Component { Project = project, Entity = entity, Role = role, RoleCertainty = certainty, Module = ModuleId(project, entity) };
        }

        // 1. Entities that are components by kind (documented or verified definitions).
        var records = await reader.FindEntitiesAsync(new EntityQuery
        {
            ProjectIds = [project], Kinds = ComponentKinds, Evidence = context.Evidence, Limit = ExplorerLimits.MaxComponentsPerProject * 3,
        }, cancellationToken);
        foreach (var entity in Mapping.Summarize(records).OrderBy(e => RolePriority(RoleOfKind(e.Kind))).ThenBy(e => e.Key, StringComparer.Ordinal))
            Add(entity, RoleOfKind(entity.Kind), ParseCertainty(entity.Certainty));

        // 2. Roles from framework base types (verified when the compiler resolved them).
        var roleKeys = RoleBaseTypes.SelectMany(r => r.Keys).ToList();
        var inheritance = await RelationsAsync(context.Scope, new RelationQuery
        {
            ProjectIds = [project], Keys = roleKeys, Direction = RelationDirection.Incoming, Kinds = [RelationKinds.Inherits, RelationKinds.Implements],
            MaxCertainty = Certainty.Unknown, Evidence = context.Evidence, Limit = 2000,
        }, cancellationToken);
        var typed = inheritance.Select(r => (Relation: r, Role: RoleBaseTypes.First(b => b.Keys.Contains(r.TargetKey)).Role)).ToList();
        var typeSummaries = await SummariesAsync([project], typed.Select(t => t.Relation.FromKey), context.Evidence, cancellationToken);
        foreach (var (relation, role) in typed.OrderBy(t => t.Relation.Certainty))
            if (typeSummaries.TryGetValue(relation.FromKey, out var type)) Add(type, role, relation.Certainty);

        // 3. API hosts: the types whose actions expose endpoints.
        var endpoints = result.Values.Where(c => c.Entity.Kind == EntityKinds.Endpoint).Select(c => c.Entity.Key).ToList();
        if (endpoints.Count > 0)
        {
            var exposes = await RelationsBatchedAsync(context, [project], endpoints, RelationDirection.Incoming, [RelationKinds.Exposes], Certainty.Unknown, 5000, builder, cancellationToken);
            var owners = exposes.Where(r => r.ProjectId == project).Select(r => r.FromKey).Distinct(StringComparer.Ordinal).ToList();
            var containers = await RelationsBatchedAsync(context, [project], owners, RelationDirection.Incoming, [RelationKinds.Contains], Certainty.Unknown, 5000, builder, cancellationToken);
            var typeOf = containers.Where(r => EntityKey.KindPrefix(r.FromKey) == "type").GroupBy(r => r.TargetKey, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().FromKey, StringComparer.Ordinal);
            var hostKeys = owners.Select(o => EntityKey.KindPrefix(o) == "type" ? o : typeOf.GetValueOrDefault(o)).Where(k => k is not null).Distinct(StringComparer.Ordinal).ToList();
            var hosts = await SummariesAsync([project], hostKeys!, context.Evidence, cancellationToken);
            foreach (var relation in exposes.OrderBy(r => r.Certainty))
            {
                var hostKey = EntityKey.KindPrefix(relation.FromKey) == "type" ? relation.FromKey : typeOf.GetValueOrDefault(relation.FromKey);
                if (hostKey is null || !hosts.TryGetValue(hostKey, out var host)) continue;
                Add(host, ExplorerRoles.Api, relation.Certainty);
                if (result.TryGetValue(relation.TargetKey, out var endpoint) && endpoint.Host is null && result.ContainsKey(hostKey)) endpoint.Host = hostKey;
            }
        }

        // 4. Entry points (conventional names) and naming-convention roles (inferred).
        foreach (var (name, kinds) in new[] { ("Program", TypeKindsForRoles), ("main", new[] { EntityKinds.Function, EntityKinds.Method }) })
        {
            var entries = await reader.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], ExactName = name, Kinds = kinds, Evidence = context.Evidence, Limit = 50 }, cancellationToken);
            foreach (var entry in Mapping.Summarize(entries).Where(e => string.Equals(e.Name, name, StringComparison.Ordinal)))
                Add(entry, ExplorerRoles.EntryPoint, Certainty.Inferred);
        }
        foreach (var (suffix, role) in RoleSuffixes)
        {
            var named = await reader.FindEntitiesAsync(new EntityQuery
            {
                ProjectIds = [project], NameContains = suffix, NameContainsMatchesKeys = false, Kinds = TypeKindsForRoles, Evidence = context.Evidence, Limit = 300,
            }, cancellationToken);
            foreach (var entity in Mapping.Summarize(named).Where(e => e.Name.Length > suffix.Length && e.Name.EndsWith(suffix, StringComparison.Ordinal)))
                Add(entity, role, Certainty.Inferred);
        }
        return result.Values.ToList();
    }

    /// <summary>Maps the members of components (methods, properties, columns) to their component, for edge aggregation.</summary>
    private async Task AddMembersAsync(ExplorerContext context, ExplorerGraphBuilder builder, string project, IReadOnlyList<Component> components,
        Dictionary<(string Project, string Key), string> owners, CancellationToken cancellationToken)
    {
        var frontier = components.Select(c => (Key: c.Entity.Key, Owner: c.Id)).ToList();
        for (var level = 0; level < 2 && frontier.Count > 0; level++)
        {
            var ownerOf = frontier.GroupBy(f => f.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Owner, StringComparer.Ordinal);
            var rows = await RelationsBatchedAsync(context, [project], ownerOf.Keys, RelationDirection.Outgoing, [RelationKinds.Contains], Certainty.Unknown,
                ExplorerLimits.MaxKeysScanned, builder, cancellationToken);
            frontier = [];
            foreach (var relation in rows)
            {
                if (!ownerOf.TryGetValue(relation.FromKey, out var owner) || owners.ContainsKey((project, relation.TargetKey))) continue;
                if (owners.Count >= ExplorerLimits.MaxKeysScanned) { builder.ScanLimitReached = true; return; }
                owners[(project, relation.TargetKey)] = owner;
                frontier.Add((relation.TargetKey, owner));
            }
        }
    }

    private static string ModuleId(string project, EntitySummary entity)
    {
        var location = entity.PrimaryLocation;
        var segments = location.Path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length > 1 ? $"m:{project}/{location.Source}/{segments[0]}" : $"m:{project}/{location.Source}";
    }

    private static string ModulePath(string moduleId)
    {
        var slash = moduleId.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? moduleId : moduleId[(slash + 1)..];
    }

    private static string ModuleLabel(string moduleId)
    {
        var path = ModulePath(moduleId);
        var slash = path.LastIndexOf('/');
        return slash < 0 ? path : path[(slash + 1)..];
    }

    private static string RoleOfKind(string kind) => kind switch
    {
        EntityKinds.Application => ExplorerRoles.Application,
        EntityKinds.Module => ExplorerRoles.Module,
        EntityKinds.Service => ExplorerRoles.Service,
        EntityKinds.Feature => ExplorerRoles.Feature,
        EntityKinds.Endpoint => ExplorerRoles.Endpoint,
        EntityKinds.Package => ExplorerRoles.Module,
        _ => ExplorerRoles.Database,
    };

    private static int RolePriority(string role) => role switch
    {
        ExplorerRoles.Application => 0,
        ExplorerRoles.EntryPoint => 1,
        ExplorerRoles.Worker => 2,
        ExplorerRoles.Api => 3,
        ExplorerRoles.Service => 4,
        ExplorerRoles.Realtime => 5,
        ExplorerRoles.DataAccess => 6,
        ExplorerRoles.Client => 7,
        ExplorerRoles.Module => 8,
        ExplorerRoles.Feature => 9,
        ExplorerRoles.Endpoint => 10,
        _ => 11,
    };

    private static Dictionary<string, int> RoleCounts(IEnumerable<Component> components) =>
        components.GroupBy(c => c.Role, StringComparer.Ordinal).OrderBy(g => RolePriority(g.Key)).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    private static Certainty ParseCertainty(string value) => CertaintyExtensions.TryParse(value, out var c) ? c : Certainty.Unknown;
}
