// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The source guard of the privacy boundary of personal projects (P1-03): the boundary lives in <c>AccessScope</c> (CanRead, CanManage,
/// FilterReadable, HiddenProjects) and is applied once in <c>AccessScopeResolver</c>. Code that reads "all projects" from a null
/// <c>ReadableProjects</c>, lets <c>IsAdministrator</c> stand for "every project", or builds its own scope outside the resolver bypasses it.
/// Each such line is listed here with the reason it is safe; a new one fails until it is reviewed (use <c>scope.CanRead</c>,
/// <c>scope.IsHidden</c> or <c>scope.ExplicitReadable</c> instead).
/// </summary>
public sealed partial class PersonalProjectGuardTests
{
    /// <summary>"path | trimmed line" → why it does not bypass the boundary.</summary>
    private static readonly IReadOnlyDictionary<string, string> Reviewed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The boundary itself.
        ["src/ContextIndex.Core/Security/AccessScope.cs | IsAuthenticated && !HiddenProjects.Contains(projectId) && (ReadableProjects is null || ReadableProjects.Contains(projectId));"] = "CanRead checks HiddenProjects first.",
        ["src/ContextIndex.Core/Security/AccessScope.cs | && (CanManageAll || ManageableProjects is null || ManageableProjects.Contains(projectId));"] = "CanManage checks HiddenProjects and OwnedPersonalProjects first.",
        ["src/ContextIndex.Core/Security/AccessScope.cs | !HasPersonalBoundary ? (CanManageAll ? null : ManageableProjects) : allProjectIds.Where(CanManage).ToHashSet(StringComparer.Ordinal);"] = "Null only without personal projects.",
        ["src/ContextIndex.Core/Security/AccessScope.cs | public static AccessScope LocalReader(string channel) => new()"] = "Definition (local processes, see below).",
        ["src/ContextIndex.Core/Security/AccessScope.cs | public static AccessScope LocalAdministrator(string channel) => new()"] = "Definition (local processes, see below).",
        ["src/ContextIndex.Modules.Identity/AccessScopeResolver.cs | return new UserAccess(new AccessScope"] = "The resolver: the boundary is applied to the result.",
        ["src/ContextIndex.Modules.Identity/AccessScopeResolver.cs | return new UserAccess(Combine(new AccessScope"] = "The resolver: the boundary is applied to the result.",
        ["src/ContextIndex.Modules.Identity/AccessScopeResolver.cs | var readable = scope.ReadableProjects is null ? null : new HashSet<string>(scope.ReadableProjects, StringComparer.Ordinal);"] = "Combine (grants), before the boundary.",
        ["src/ContextIndex.Modules.Identity/AccessScopeResolver.cs | var manageable = scope.ManageableProjects is null ? null : new HashSet<string>(scope.ManageableProjects, StringComparer.Ordinal);"] = "Combine (grants), before the boundary.",
        // Consumers that combine the set with the hidden set or with CanRead.
        ["src/ContextIndex.Infrastructure/Extensions/UiProjectStateReader.cs | if (!this.viewer.IsAuthenticated || this.viewer.ReadableProjects is { Count: 0 } || !this.isCurrent()) return [];"] = "Early exit only; rows are filtered by CanRead.",
        ["src/ContextIndex.Infrastructure/Extensions/UiProjectStateReader.cs | if (this.viewer.ReadableProjects is { } allowed)"] = "Pre-filter only; rows are filtered by CanRead.",
        ["src/ContextIndex.Infrastructure/Plugins/Data/PluginDataService.cs | else if (user?.ReadableProjects is { } readable)"] = "PluginDataUser comes from McpCaller, whose sets are explicit when personal projects exist (ExplicitReadable).",
        ["src/ContextIndex.Infrastructure/Plugins/Data/PluginDataService.cs | IReadOnlySet<string>? readable = scope.IsAdministrator ? null : scope.ReadableProjects ?? AllProjectsMarker;"] = "Visible() removes HiddenProjects.",
        ["src/ContextIndex.Modules.Notifications/Delivery/NotificationPublisher.cs | var recipient = new NotificationRecipient(candidate.Id, isAdministrator, isAdministrator ? null : readable ?? new HashSet<string>(), hidden);"] = "The recipient carries HiddenProjects (also for administrators).",
        ["src/ContextIndex.Modules.Notifications/SubscriptionResolver.cs | !IsHidden(projectId) && (IsAdministrator || ReadableProjects is null || ReadableProjects.Contains(projectId));"] = "Checks the hidden set first.",
        ["src/ContextIndex.Modules.Notifications/SubscriptionResolver.cs | new(scope.UserId ?? \"\", scope.IsAdministrator, scope.IsAdministrator ? null : scope.ReadableProjects ?? new HashSet<string>(), scope.HiddenProjects);"] = "Carries HiddenProjects.",
        ["src/ContextIndex.Plugins.Sdk/Plugins/Extensions/McpTools.cs | public bool CanRead(string projectId) => ReadableProjects is null || ReadableProjects.Contains(projectId);"] = "SDK record: the host passes explicit sets when personal projects exist.",
        ["src/ContextIndex.Plugins.Sdk/Plugins/Extensions/McpTools.cs | public bool CanManage(string projectId) => ManageableProjects is null || ManageableProjects.Contains(projectId);"] = "SDK record: the host passes explicit sets when personal projects exist.",
        ["src/ContextIndex.Plugins.Sdk/Plugins/PluginDataStore.cs | public bool CanRead(string projectId) => ReadableProjects is null || ReadableProjects.Contains(projectId);"] = "SDK record: built from McpCaller (explicit sets).",
        ["src/ContextIndex.Plugins.Sdk/Plugins/PluginDataStore.cs | public bool CanManage(string projectId) => ManageableProjects is null || ManageableProjects.Contains(projectId);"] = "SDK record: built from McpCaller (explicit sets).",
        ["src/ContextIndex.Web/Components/Pages/Account/ProfilePage.razor | @if (CurrentScope?.ReadableProjects is null)"] = "Shows the caller's own grant summary (\"all projects\"); reads no project.",
        ["src/ContextIndex.Modules.ClientSync/PersonalAreaAdministration.cs | await DeleteCoreAsync(area.OwnerUserId, AccessScope.LocalAdministrator(AuditChannels.System), \"offboarding retention ended\", cancellationToken);"] = "The daily offboarding deletion: the scope is only the audit actor; it deletes the owner's personal projects and reads nothing.",
        // Scopes built outside the resolver: local processes with access to the data directory (they can read the files anyway) and
        // unauthenticated scopes; none serves a remote user.
        ["src/ContextIndex.Cli/Commands/CoreCommands.cs | var all = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(Core.Security.AccessScope.LocalAdministrator(\"cli\"));"] = "Local CLI on the data directory.",
        ["src/ContextIndex.Cli/Commands/CoreCommands.cs | var local = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(Core.Security.AccessScope.LocalReader(\"cli\"), new SearchRequest"] = "Local CLI on the data directory.",
        ["src/ContextIndex.Cli/Commands/CoreCommands.cs | var projects = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(Core.Security.AccessScope.LocalAdministrator(\"cli\"));"] = "Local CLI on the data directory.",
        ["src/ContextIndex.Cli/Commands/ProjectCommands.cs | var result = await scope.ServiceProvider.GetRequiredService<ProjectStructureService>().GetAsync(Core.Security.AccessScope.LocalReader(\"cli\"),"] = "Local CLI on the data directory.",
        ["src/ContextIndex.Cli/CliErrors.cs | public static Core.Security.AccessScope Administrator => Core.Security.AccessScope.LocalAdministrator(\"cli\") with { DisplayName = ActorName };"] = "Local CLI on the data directory.",
        ["src/ContextIndex.Mcp/KnowledgeTools.cs | public Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalReader(\"mcp\"));"] = "Local stdio MCP of the server machine (Local mode); remote MCP resolves through the resolver.",
        ["src/ContextIndex.Infrastructure/Extensions/UiContributionService.cs | var themes = (await EntriesAsync(new AccessScope { IsAuthenticated = false, DisplayName = \"theme\" }, cancellationToken))"] = "Unauthenticated: reads nothing.",
        ["src/ContextIndex.Infrastructure/Extensions/UiContributionService.cs | var anonymous = new AccessScope { IsAuthenticated = false, DisplayName = \"theme\" };"] = "Unauthenticated: reads nothing.",
        ["src/ContextIndex.Infrastructure/Persistence/FirstRunDatabaseSetup.cs | .CreateAsync(AccessScope.LocalAdministrator(Actor), ConnectorTypes.PostgreSql, request, cancellationToken);"] = "Creates a database connector; reads no project.",
        ["src/ContextIndex.Infrastructure/Persistence/FirstRunDatabaseSetup.cs | AccessScope.LocalAdministrator(Actor) with { DisplayName = Actor }, ConnectorTypes.PostgreSql, new DatabaseConnectorRequest"] = "Creates the bundled server's database connector at startup; reads no project.",
        ["src/ContextIndex.Infrastructure/Search/SearchWarmupService.cs | var administrator = AccessScope.LocalAdministrator(\"warm-up\");"] = "Warms caches; returns nothing to a user.",
        ["src/ContextIndex.Modules.Monitoring/Notifications/AlertEvaluator.cs | .GetManyAsync(AccessScope.LocalAdministrator(\"monitoring\"), null, 0, cancellationToken);"] = "Raises notifications; recipients are filtered with their own boundary.",
        ["src/ContextIndex.Web/Observability/TelemetryGaugeRefresher.cs | var admin = AccessScope.LocalAdministrator(\"telemetry\");"] = "Gauges by project id (metadata only).",
        ["src/ContextIndex.Api/ClientSyncEndpoints.cs | return new AccessScope { IsAuthenticated = true, UserId = caller.OwnerUserId, DisplayName = string.IsNullOrEmpty(name) ? caller.OwnerUserId : name };"] =
            "The owner as the audit actor of what the client agent changes (personal projects it creates or deletes); empty readable and manageable sets: reads nothing.",
    };

    [GeneratedRegex(@"ReadableProjects\s*(is null|\?\?|is \{)|ManageableProjects\s*(is null|\?\?)|IsAdministrator\s*\?\s*null|CanManageAll\s*\?\s*null|\bLocalAdministrator\(|\bLocalReader\(|new AccessScope\b", RegexOptions.IgnoreCase)]
    private static partial Regex Bypass();

    [Fact]
    public void No_new_code_bypasses_the_privacy_boundary()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Where(l => Bypass().IsMatch(l))
                .Select(l => Path.GetRelativePath(root, f).Replace('\\', '/') + " | " + l.Trim()))
            .ToList();
        var unreviewed = found.Where(f => !Reviewed.ContainsKey(f)).ToList();
        Assert.True(unreviewed.Count == 0, "Code that may bypass the privacy boundary of personal projects (review it, then list it in Reviewed):\n" +
                                           string.Join("\n", unreviewed));
        var stale = Reviewed.Keys.Where(k => !found.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "Reviewed lines that no longer exist (remove them):\n" + string.Join("\n", stale));
    }
}
