// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.QuickSearch;

/// <summary>
/// Result groups of the global search in the top bar (docs/design-system.md, "Global search"), in display order. Each group
/// is authorized like the page it links to: administrator-only groups are never searched for other users.
/// </summary>
public static class QuickSearchGroups
{
    public const string Pages = "pages";
    public const string Actions = "actions";
    public const string Projects = "projects";
    public const string Code = "code";
    public const string Entities = "entities";
    public const string Conversations = "conversations";
    /// <summary>Indexing log entries (diagnostics and run errors) of the readable projects; they open the run's log page.</summary>
    public const string Logs = "logs";
    public const string Models = "models";
    public const string Plugins = "plugins";
    public const string Users = "users";
    public const string ApiKeys = "api-keys";
    public const string OAuthClients = "oauth-clients";
    public const string Audit = "audit";

    /// <summary>Display order.</summary>
    public static readonly IReadOnlyList<string> All = [Pages, Actions, Projects, Code, Entities, Conversations, Logs, Models, Plugins, Users, ApiKeys, OAuthClients, Audit];

    /// <summary>
    /// Groups whose pages only administrators may open. <see cref="Models"/> is not among them: administrators get every installed model,
    /// other signed-in users only the chat models they may choose in the chat (see <see cref="QuickSearchService"/>).
    /// </summary>
    public static readonly IReadOnlySet<string> AdministratorOnly = new HashSet<string>(StringComparer.Ordinal) { Plugins, Users, OAuthClients, Audit };

    /// <summary>In-memory groups (navigation catalog, settings and actions): computed on the circuit without database access.</summary>
    public static readonly IReadOnlySet<string> Catalog = new HashSet<string>(StringComparer.Ordinal) { Pages, Actions };

    /// <summary>Management-database groups: small, indexed or bounded queries (shown right after the catalog).</summary>
    public static readonly IReadOnlyList<string> Fast = [Projects, Conversations, Logs, Models, Plugins, Users, ApiKeys, OAuthClients, Audit];

    /// <summary>Knowledge-index groups, federated over every readable project (stream in after the fast groups).</summary>
    public static readonly IReadOnlyList<string> Knowledge = [Code, Entities];

    public static bool IsKnown(string group) => All.Contains(group, StringComparer.Ordinal);

    /// <summary>Resource key of the group heading.</summary>
    public static string LabelKey(string group) => group switch
    {
        Pages => "GsGroupPages",
        Actions => "GsGroupActions",
        Projects => "Projects",
        Code => "GsGroupCode",
        Entities => "GsGroupEntities",
        Conversations => "GsGroupConversations",
        Logs => "GsGroupLogs",
        Models => "GsGroupModels",
        Plugins => "Plugins",
        Users => "GsGroupUsers",
        ApiKeys => "ApiKeys",
        OAuthClients => "OAuthClients",
        Audit => "Audit",
        _ => group,
    };
}

/// <summary>The database-backed groups of the global search (<see cref="QuickSearchService"/>; replaced in component tests).</summary>
public interface IQuickSearchSource
{
    /// <summary>Searches the requested groups the caller may see; at most <paramref name="limit"/> items per group.</summary>
    Task<IReadOnlyList<QuickSearchGroupResult>> SearchAsync(Core.Security.AccessScope scope, string? query, IReadOnlyCollection<string> groups, int limit,
        CancellationToken cancellationToken);
}

/// <summary>One result of the global search. Never carries secrets (API keys are listed by name only).</summary>
public sealed record QuickSearchItem
{
    /// <summary>Stable id within the palette ("project:shop", "doc:42:17").</summary>
    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Title { get; init; }
    /// <summary>Plain-text second line (description, kind, project name).</summary>
    public string? Subtitle { get; init; }
    /// <summary>Monospace detail that stays left-to-right (path:line, entity key, model file).</summary>
    public string? Detail { get; init; }
    /// <summary>Code or text excerpt (code group).</summary>
    public string? Snippet { get; init; }
    /// <summary>Small state label (disabled project, revoked key, failed audit event).</summary>
    public string? Badge { get; init; }
    /// <summary>Icon path (<see cref="Components.UI.Icons"/>).</summary>
    public required string Icon { get; init; }
    /// <summary>Page to open (base-relative, starting with "/").</summary>
    public string? Href { get; init; }
    /// <summary>Element id that receives the focus once <see cref="Href"/> has rendered it (a setting's field).</summary>
    public string? FocusId { get; init; }
    /// <summary>Command run instead of a navigation ("index:&lt;project&gt;").</summary>
    public string? Command { get; init; }
    /// <summary>Relevance within the group (higher first).</summary>
    public double Score { get; init; }
}

/// <summary>The results of one group.</summary>
public sealed record QuickSearchGroupResult
{
    public required string Group { get; init; }
    public IReadOnlyList<QuickSearchItem> Items { get; init; } = [];
    /// <summary>More matches exist than <see cref="Items"/> holds ("Show all in …").</summary>
    public bool HasMore { get; init; }
    /// <summary>Server time of the group's query.</summary>
    public long ElapsedMs { get; init; }
    /// <summary>The group could not be searched (database unavailable, too many operations); the others are still shown.</summary>
    public bool Failed { get; init; }
}
