// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.QuickSearch;

/// <summary>
/// The database-backed groups of the global search in the top bar. Every group uses the same services and permission rules as
/// the page it links to: projects the caller can read (<see cref="AccessScope.CanRead"/>), the federated keyword search and the
/// entity lookup over those projects (<see cref="SearchService"/>, <see cref="GraphService"/>), the caller's own conversations
/// (<see cref="ChatService.SearchAsync"/>), the caller's own API keys (administrators: all keys; names only), the indexing log entries of
/// the readable projects (<see cref="IndexingLogService.SearchAsync"/>, server paths redacted unless the caller manages the project), the
/// models (administrators: every installed chat and embedding model; other signed-in users: only the chat models they may choose in the
/// chat), and for administrators only: approved plugins that are in effect, users, OAuth clients and recent audit entries. Every rule is
/// checked here on the server, not only in the UI. Groups the caller may not see are skipped, so their existence is not revealed. Results
/// are capped per group; nothing is loaded in full.
/// </summary>
/// <remarks>
/// One call runs its groups one after the other in the caller's DI scope (one DbContext); the UI runs the fast groups and each
/// knowledge group in their own scopes in parallel, so the knowledge groups stream in after the others. The code group is a
/// keyword search (the hybrid search stays on the search page): typeahead latency must not include a query embedding.
/// </remarks>
public sealed class QuickSearchService(IServiceProvider services, IStringLocalizer<SharedResource> localizer, ILogger<QuickSearchService> logger)
    : IQuickSearchSource
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 25;
    public const int MaxQueryLength = 200;
    /// <summary>Audit entries searched (the most recent ones); older entries are found on the audit page.</summary>
    public const int AuditWindow = 5000;
    /// <summary>Usage operation of the typeahead's keyword search (not counted as a search in the statistics).</summary>
    public const string UsageOperation = "quick_search";

    /// <summary>Entity kinds offered as symbols (no documents, sections, diagrams or columns).</summary>
    public static readonly IReadOnlyList<string> SymbolKinds =
    [
        EntityKinds.Application, EntityKinds.Feature, EntityKinds.Service, EntityKinds.Module, EntityKinds.Endpoint, EntityKinds.Class,
        EntityKinds.Interface, EntityKinds.Record, EntityKinds.Struct, EntityKinds.Enum, EntityKinds.Widget, EntityKinds.Mixin, EntityKinds.Extension,
        EntityKinds.Method, EntityKinds.Constructor, EntityKinds.Function, EntityKinds.Property, EntityKinds.Library, EntityKinds.Table, EntityKinds.View,
        EntityKinds.Trigger, EntityKinds.Procedure, EntityKinds.SqlFunction,
    ];

    /// <summary>The query as searched: trimmed, at most <see cref="MaxQueryLength"/> characters (empty: nothing to search).</summary>
    public static string Clean(string? query)
    {
        var text = (query ?? "").Trim();
        return text.Length > MaxQueryLength ? text[..MaxQueryLength].Trim() : text;
    }

    /// <summary>
    /// Searches the requested groups (in the order given) and returns one result per group the caller may see. Cancellation stops at
    /// once (SQLite reads are interrupted); a failing group is returned as <see cref="QuickSearchGroupResult.Failed"/>.
    /// </summary>
    public async Task<IReadOnlyList<QuickSearchGroupResult>> SearchAsync(AccessScope scope, string? query, IReadOnlyCollection<string> groups, int limit,
        CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Authentication is required.");
        var text = Clean(query);
        if (text.Length == 0) return [];
        limit = Math.Clamp(limit, 1, MaxLimit);
        var results = new List<QuickSearchGroupResult>();
        foreach (var group in groups.Distinct(StringComparer.Ordinal))
        {
            if (!QuickSearchGroups.IsKnown(group) || !MayView(scope, group)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var (items, hasMore) = await SearchGroupAsync(scope, group, text, limit, cancellationToken);
                if (items is null) continue;
                results.Add(new QuickSearchGroupResult { Group = group, Items = items, HasMore = hasMore, ElapsedMs = stopwatch.ElapsedMilliseconds });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // One unavailable group (a project database, the plugin table) must not hide the others.
                logger.LogWarning(ex, "Global search group {Group} failed", group);
                results.Add(new QuickSearchGroupResult { Group = group, Failed = true, ElapsedMs = stopwatch.ElapsedMilliseconds });
            }
        }
        return results;
    }

    /// <summary>Whether the caller may see the group at all (administrator-only groups; the chat needs a signed-in user, no API key).</summary>
    public static bool MayView(AccessScope scope, string group) => group switch
    {
        _ when QuickSearchGroups.AdministratorOnly.Contains(group) => scope.IsAdministrator && scope.ApiKeyId is null,
        QuickSearchGroups.Conversations or QuickSearchGroups.ApiKeys => !string.IsNullOrEmpty(scope.UserId) && scope.ApiKeyId is null,
        // Administrators: every model; other signed-in users: the chat models they may use (filtered in UsableChatModelsAsync).
        QuickSearchGroups.Models => scope.ApiKeyId is null && (scope.IsAdministrator || !string.IsNullOrEmpty(scope.UserId)),
        _ => scope.IsAuthenticated,
    };

    private Task<(IReadOnlyList<QuickSearchItem>? Items, bool HasMore)> SearchGroupAsync(AccessScope scope, string group, string query, int limit,
        CancellationToken cancellationToken) => group switch
    {
        QuickSearchGroups.Pages or QuickSearchGroups.Actions => CatalogAsync(scope, group, query, limit, cancellationToken),
        QuickSearchGroups.Projects => ProjectsAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Code => CodeAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Entities => EntitiesAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Conversations => ConversationsAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Logs => LogsAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Models => scope.IsAdministrator ? ModelsAsync(query, limit) : UsableChatModelsAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Plugins => PluginsAsync(query, limit, cancellationToken),
        QuickSearchGroups.Users => UsersAsync(query, limit, cancellationToken),
        QuickSearchGroups.ApiKeys => ApiKeysAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.OAuthClients => OAuthClientsAsync(scope, query, limit, cancellationToken),
        QuickSearchGroups.Audit => AuditAsync(query, limit, cancellationToken),
        _ => Task.FromResult<(IReadOnlyList<QuickSearchItem>?, bool)>((null, false)),
    };

    private static (IReadOnlyList<QuickSearchItem>, bool) Top(IEnumerable<QuickSearchItem> candidates, int limit)
    {
        var ranked = candidates.Where(c => c.Score > 0).OrderByDescending(c => c.Score).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        return (ranked.Take(limit).ToList(), ranked.Count > limit);
    }

    private string L(string key) => localizer[key].Value;

    private string L(string key, params object[] arguments) => localizer[key, arguments].Value;

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> CatalogAsync(AccessScope scope, string group, string query, int limit,
        CancellationToken cancellationToken)
    {
        var hidden = await Components.Layout.NavGates.HiddenAsync(services, services.GetRequiredService<Infrastructure.Configuration.ContextIndexOptions>(), scope, null, cancellationToken);
        var catalog = services.GetRequiredService<QuickSearchCatalog>().Search(scope, query, limit, hidden).First(g => g.Group == group);
        if (group != QuickSearchGroups.Actions) return (catalog.Items, catalog.HasMore);
        var index = await IndexActionsAsync(scope, query, limit, cancellationToken);
        var (items, more) = Top(catalog.Items.Concat(index), limit);
        return (items, more || catalog.HasMore);
    }

    // ---------------------------------------------------------------- projects

    private sealed record ProjectRow(string Id, string Name, string? Description, bool Enabled, DateTimeOffset? LastIndexedAt);

    private async Task<List<ProjectRow>> ReadableProjectsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        // Projects are few (the side navigation's switcher lists them all); the folders are not loaded.
        var rows = await services.GetRequiredService<IProjectsDb>().Projects.AsNoTracking()
            .Select(p => new ProjectRow(p.Id, p.Name, p.Description, p.Enabled, p.Folders.Max(f => f.LastIndexedAt)))
            .ToListAsync(cancellationToken);
        return rows.Where(p => scope.CanRead(p.Id)).ToList();
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> ProjectsAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        var projects = await ReadableProjectsAsync(scope, cancellationToken);
        return Top(projects.Select(p => new QuickSearchItem
        {
            Id = "project:" + p.Id, Group = QuickSearchGroups.Projects, Title = p.Name, Detail = p.Id,
            Subtitle = !string.IsNullOrWhiteSpace(p.Description) ? Ui.Truncate(p.Description, 140)
                : p.LastIndexedAt is { } at ? L("GsIndexedAt", Ui.Date(at)) : L("GsNotIndexed"),
            Badge = p.Enabled ? null : L("Disabled"), Icon = Icons.Folder, Href = Ui.ProjectUrl(p.Id),
            Score = QuickMatch.Score(query, [p.Name, p.Id], [p.Description]),
        }), limit);
    }

    /// <summary>"Index project X" for projects the caller may manage, when the query names the action (e.g. "index shop").</summary>
    private async Task<IReadOnlyList<QuickSearchItem>> IndexActionsAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        var verbs = QuickMatch.Tokens(L("GsActionIndexVerb") + " " + QuickSearchCatalog.InEnglish("GsActionIndexVerb")).Select(QuickMatch.Normalize).ToList();
        var tokens = QuickMatch.Tokens(query).Select(QuickMatch.Normalize).ToList();
        if (!tokens.Any(t => verbs.Any(v => v.StartsWith(t, StringComparison.Ordinal)))) return [];
        var projects = (await ReadableProjectsAsync(scope, cancellationToken)).Where(p => scope.CanManage(p.Id) && p.Enabled);
        var items = new List<QuickSearchItem>();
        foreach (var project in projects)
        {
            var title = L("GsActionIndexProject", project.Name);
            var score = QuickMatch.Score(query, [title, string.Format(CultureInfo.InvariantCulture, QuickSearchCatalog.InEnglish("GsActionIndexProject") ?? "{0}", project.Name),
                title + " " + project.Id]);
            if (score <= 0) continue;
            items.Add(new QuickSearchItem
            {
                Id = "index:" + project.Id, Group = QuickSearchGroups.Actions, Title = title, Subtitle = L("GsAction"), Detail = project.Id,
                Icon = Icons.Play, Command = "index:" + project.Id, Score = score,
            });
        }
        return items.OrderByDescending(i => i.Score).Take(limit + 1).ToList();
    }

    // ---------------------------------------------------------------- knowledge

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> CodeAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        var response = await services.GetRequiredService<SearchService>().SearchAsync(scope, new SearchRequest
        {
            Query = query, Mode = SearchModes.Keyword, PageSize = limit, GroupByDocument = true, IncludeRelatedEntities = false,
            UsageOperation = UsageOperation, Rerank = false,
        }, cancellationToken);
        var tokens = QuickMatch.Tokens(query);
        var items = response.Results.Select(r =>
        {
            var (line, text) = MatchingLine(r.Excerpt, r.ExcerptStartLine > 0 ? r.ExcerptStartLine : r.StartLine, tokens);
            return new QuickSearchItem
            {
                Id = $"doc:{r.DocumentId}:{r.ChunkId}", Group = QuickSearchGroups.Code, Title = FileName(r.Path),
                Subtitle = r.ProjectName ?? r.ProjectId, Detail = $"{r.Source}/{r.Path}:{line.ToString(CultureInfo.InvariantCulture)}",
                Snippet = text, Icon = KindIcons.For(r.Kind), Href = Ui.DocumentUrl(r.DocumentId, line), Score = r.Score,
            };
        }).ToList();
        return (items, response.HasMore);
    }

    private static string FileName(string path)
    {
        var index = path.LastIndexOf('/');
        return index >= 0 && index < path.Length - 1 ? path[(index + 1)..] : path;
    }

    /// <summary>The first excerpt line that contains a query word (else the first non-empty line), with its line number.</summary>
    internal static (int Line, string Text) MatchingLine(string excerpt, int firstLine, IReadOnlyList<string> tokens)
    {
        var lines = excerpt.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var index = Array.FindIndex(lines, l => tokens.Any(t => QuickMatch.Ranges(l, t).Count > 0));
        if (index < 0) index = Math.Max(0, Array.FindIndex(lines, l => l.Trim().Length > 0));
        var text = lines.Length == 0 ? "" : lines[index].Trim();
        return (Math.Max(1, firstLine) + index, text.Length > 200 ? text[..199] + "…" : text);
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> EntitiesAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        // The entity lookup matches one name: multi-word queries use their longest word, the others must occur in the name.
        var tokens = QuickMatch.Tokens(query);
        var name = tokens.OrderByDescending(t => t.Length).First();
        if (name.Length < 2) return ([], false);
        var (entities, hasMore) = await services.GetRequiredService<GraphService>().FindEntitiesAsync(scope, new EntitySearchRequest
        {
            Name = name, Kinds = SymbolKinds, PageSize = tokens.Count > 1 ? Math.Min(100, limit * 4) : limit,
        }, cancellationToken);
        var matching = entities
            .Where(e => tokens.Count == 1 || tokens.All(t => QuickMatch.Ranges(e.QualifiedName ?? e.Name, t).Count > 0 || QuickMatch.Ranges(e.Name, t).Count > 0))
            .ToList();
        // The lookup returned readable projects only; their display names as in the code group.
        IReadOnlyDictionary<string, string> names = matching.Count == 0 ? new Dictionary<string, string>()
            : await services.GetRequiredService<ProjectScopeService>().GetNamesAsync(matching.SelectMany(e => e.Projects).Distinct().ToList(), cancellationToken);
        var items = matching
            .Select(e => new QuickSearchItem
            {
                Id = "entity:" + e.Key, Group = QuickSearchGroups.Entities, Title = e.Name,
                Subtitle = string.Join(", ", e.Projects.Select(p => names.GetValueOrDefault(p) ?? p)), Badge = e.Kind,
                Detail = $"{e.PrimaryLocation.Source}/{e.PrimaryLocation.Path}:{e.PrimaryLocation.StartLine.ToString(CultureInfo.InvariantCulture)}",
                Icon = KindIcons.For(e.Kind), Href = Ui.IsTableKind(e.Kind) ? Ui.TableUrl(e.Key) : Ui.EntityUrl(e.Key),
                Score = QuickMatch.Score(query, [e.Name, e.QualifiedName]),
            }).ToList();
        return (items.Take(limit).ToList(), hasMore || items.Count > limit);
    }

    // ---------------------------------------------------------------- the caller's own data

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> ConversationsAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        if (services.GetService<ChatService>() is not { } chat) return (null, false);
        var matches = await chat.SearchAsync(scope, query, limit + 1, cancellationToken);
        var items = matches.Take(limit).Select(m => new QuickSearchItem
        {
            Id = "chat:" + m.Id.ToString("N"), Group = QuickSearchGroups.Conversations,
            Title = string.IsNullOrWhiteSpace(m.Title) ? L("ChatUntitled") : m.Title,
            Subtitle = m.Excerpt ?? L("GsUpdatedAt", Ui.Date(m.UpdatedAt)), Icon = Icons.Chat, Href = "/chat/" + m.Id.ToString("D"),
            Score = 1,
        }).ToList();
        return (items, matches.Count > limit);
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> ApiKeysAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        var needle = query.ToLowerInvariant();
        var keys = services.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking();
        // The same rule as the API keys page: the caller's own keys; administrators see every key. Never the hash.
        if (!scope.IsAdministrator) keys = keys.Where(k => k.OwnerUserId == scope.UserId);
        var rows = await keys.Where(k => k.Name.ToLower().Contains(needle) || k.Prefix.ToLower().Contains(needle))
            .OrderByDescending(k => k.CreatedAt).Take(limit + 1)
            .Select(k => new { k.Id, k.Name, k.Prefix, k.CreatedAt, k.ExpiresAt, k.RevokedAt, Own = k.OwnerUserId == scope.UserId })
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var items = rows.Take(limit).Select(k => new QuickSearchItem
        {
            Id = "key:" + k.Id.ToString("N"), Group = QuickSearchGroups.ApiKeys, Title = k.Name, Detail = k.Prefix + "…",
            Subtitle = L("GsCreatedAt", Ui.Date(k.CreatedAt)),
            Badge = k.RevokedAt is not null ? L("Revoked") : k.ExpiresAt is { } expires && expires <= now ? L("Expired") : null,
            Icon = Icons.Key, Href = "/account/api-keys", Score = QuickMatch.Score(query, [k.Name, k.Prefix]) + (k.Own ? 1 : 0),
        }).OrderByDescending(i => i.Score).ToList();
        return (items, rows.Count > limit);
    }

    /// <summary>
    /// Indexing log entries of the readable projects (the same rule as the run pages); each opens its run's log, filtered to its file.
    /// </summary>
    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> LogsAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        if (services.GetService<IndexingLogService>() is not { } logs) return (null, false);
        var (hits, hasMore) = await logs.SearchAsync(scope, query, limit, cancellationToken);
        IReadOnlyDictionary<string, string> names = hits.Count == 0 ? new Dictionary<string, string>()
            : await services.GetRequiredService<ProjectScopeService>().GetNamesAsync(hits.Select(h => h.ProjectId).Distinct().ToList(), cancellationToken);
        var items = hits.Select(h => new QuickSearchItem
        {
            Id = h.DiagnosticId is { } id ? "log:" + id.ToString(CultureInfo.InvariantCulture) : "log-run:" + h.RunId.ToString("N"), Group = QuickSearchGroups.Logs,
            Title = Ui.Truncate(h.Message.ReplaceLineEndings(" "), 160),
            Subtitle = (names.GetValueOrDefault(h.ProjectId) ?? h.ProjectId) + " · " + Ui.Date(h.Timestamp),
            Detail = h.Path is null ? null : h.Line is { } line ? h.Path + ":" + line.ToString(CultureInfo.InvariantCulture) : h.Path,
            Badge = L("LogLevel_" + h.Level), Icon = h.Level is LogLevels.Error or LogLevels.Warning ? Icons.Warning : Icons.Info,
            Href = $"/indexing/runs/{h.RunId:D}" + (h.Path is null ? "" : "?file=" + Uri.EscapeDataString(h.Path)),
            Score = 1,
        }).ToList();
        return (items, hasMore);
    }

    /// <summary>
    /// The chat models a signed-in user who is not an administrator may choose in the chat: the default model, the activated models and the
    /// models of projects the user can read, only while the chat is allowed and enabled, and only models that are installed (local) or
    /// whose endpoint is enabled. Display names only: no file names, sizes or repositories (those are for administrators).
    /// </summary>
    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> UsableChatModelsAsync(AccessScope scope, string query, int limit,
        CancellationToken cancellationToken)
    {
        if (services.GetService<ChatOptions>() is not { Allowed: true } || services.GetService<IChatSettingsStore>() is not { } store) return ([], false);
        var settings = await store.GetAsync(cancellationToken);
        if (!settings.Enabled) return ([], false);
        var installed = services.GetService<IChatModelStore>();
        var refs = new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.DefaultModel)) refs.Add(settings.DefaultModel);
        refs.AddRange(settings.ActiveModels);
        refs.AddRange(settings.ProjectModels.Where(p => scope.CanRead(p.Key)).Select(p => p.Value));
        var candidates = new List<QuickSearchItem>();
        foreach (var value in refs.Distinct(StringComparer.Ordinal))
        {
            if (!ChatModelRef.TryParse(value, out var model)) continue;
            var name = model.Provider switch
            {
                "local" => installed?.Find(model.Name)?.DisplayName,
                "ollama" => settings.Ollama.Enabled ? model.Name : null,
                "openai" => settings.OpenAiCompatible.Enabled ? model.Name : null,
                _ => null,
            };
            if (name is null) continue;
            candidates.Add(new QuickSearchItem
            {
                Id = "chat-model:" + value, Group = QuickSearchGroups.Models, Title = name, Subtitle = L("GsChatModel"), Icon = Icons.Sparkle, Href = "/chat",
                Score = QuickMatch.Score(query, [name, model.Name]),
            });
        }
        return Top(candidates, limit);
    }

    // ---------------------------------------------------------------- administrators

    private Task<(IReadOnlyList<QuickSearchItem>?, bool)> ModelsAsync(string query, int limit)
    {
        var candidates = new List<QuickSearchItem>();
        if (services.GetService<IChatModelStore>() is { } chatModels)
        {
            foreach (var model in chatModels.List())
                candidates.Add(new QuickSearchItem
                {
                    Id = "chat-model:" + model.Id, Group = QuickSearchGroups.Models, Title = model.DisplayName, Detail = model.FileName,
                    Subtitle = L("GsChatModel") + (model.Quantization is { Length: > 0 } q ? " · " + q : "") + " · " + Ui.Bytes(model.SizeBytes),
                    Icon = Icons.Sparkle, Href = "/admin/ai-models",
                    Score = QuickMatch.Score(query, [model.DisplayName, model.Id, model.FileName], [model.Repository, model.Quantization]),
                });
        }
        if (services.GetService<ModelDownloadService>() is { } downloads)
        {
            foreach (var model in ModelCatalog.Models)
            {
                var state = downloads.GetState(model.Id);
                if (!state.Installed) continue;
                candidates.Add(new QuickSearchItem
                {
                    Id = "embedding-model:" + model.Id, Group = QuickSearchGroups.Models, Title = model.DisplayName, Detail = model.Id,
                    Subtitle = L("GsEmbeddingModel") + " · " + Ui.Bytes(state.InstalledBytes), Icon = Icons.Chip, Href = "/admin/models",
                    Score = QuickMatch.Score(query, [model.DisplayName, model.Id], [model.Repository, model.Description]),
                });
            }
        }
        return Task.FromResult<(IReadOnlyList<QuickSearchItem>?, bool)>(Top(candidates, limit));
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> PluginsAsync(string query, int limit, CancellationToken cancellationToken)
    {
        if (services.GetService<ContextIndexDbContext>() is not { } db || services.GetService<PluginRuntime>() is not { } runtime) return (null, false);
        // Only plugins that are approved and trusted: the plugin page also lists discovered packages that are not approved, changed since
        // their approval, failed to load or were revoked; the search does not offer those.
        var approved = await db.PluginApprovals.AsNoTracking().Where(a => a.RevokedAt == null).Select(a => a.Sha256).Take(5000).ToListAsync(cancellationToken);
        var plugins = TrustedPlugins(runtime.Describe(), approved.ToHashSet(StringComparer.Ordinal), runtime.ConfigurationApprovals);
        return Top(plugins.Select(p => new QuickSearchItem
        {
            Id = $"plugin:{p.PluginId}:{p.Version}", Group = QuickSearchGroups.Plugins, Title = p.DisplayName ?? p.PluginId!, Detail = p.PluginId,
            Subtitle = p.Version is null ? null : L("GsVersion", p.Version), Icon = Icons.Plug, Href = ContextIndex.Infrastructure.Extensions.PluginStoreLinks.Installed(p.PluginId!),
            Score = QuickMatch.Score(query, [p.DisplayName, p.PluginId]),
        }), limit);
    }

    /// <summary>
    /// Plugins the search may offer: loaded from a package that is approved (an active database approval or the configuration) and unchanged
    /// since then - the runtime loads nothing else - and in effect (active, or approved and waiting for a restart). Revoked, failed, unloaded
    /// and unapproved packages are left out. One entry per plugin id and version.
    /// </summary>
    internal static IReadOnlyList<PluginRuntimeInfo> TrustedPlugins(IEnumerable<PluginRuntimeInfo> runtime, IReadOnlySet<string> databaseApprovals,
        IReadOnlySet<string> configurationApprovals) =>
        runtime.Where(p => p.State is PluginRuntimeState.Active or PluginRuntimeState.PendingRestart && !p.RevokedPendingRestart && !p.UnloadPending
                           && !string.IsNullOrEmpty(p.PluginId) && (databaseApprovals.Contains(p.Sha256) || configurationApprovals.Contains(p.Sha256)))
            .DistinctBy(p => (p.PluginId, p.Version)).OrderBy(p => p.PluginId, StringComparer.Ordinal).ToList();

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> UsersAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var needle = query.ToLowerInvariant();
        var db = services.GetRequiredService<IIdentityDb>();
        var rows = await db.Users.AsNoTracking()
            .Where(u => (u.UserName != null && u.UserName.ToLower().Contains(needle)) || u.DisplayName.ToLower().Contains(needle)
                        || (u.Email != null && u.Email.ToLower().Contains(needle)))
            .OrderBy(u => u.UserName).Take(limit + 1)
            .Select(u => new { u.Id, u.UserName, u.DisplayName, u.Email, u.IsEnabled })
            .ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToList();
        var roles = await (from ur in db.UserRoles.AsNoTracking() join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ids.Contains(ur.UserId) select new { ur.UserId, r.Name }).ToListAsync(cancellationToken);
        var items = rows.Take(limit).Select(u => new QuickSearchItem
        {
            Id = "user:" + u.Id, Group = QuickSearchGroups.Users, Title = string.IsNullOrWhiteSpace(u.DisplayName) ? u.UserName ?? u.Id : u.DisplayName,
            Detail = u.UserName, Subtitle = string.Join(", ", roles.Where(r => r.UserId == u.Id && r.Name is not null).Select(r => L("Role_" + r.Name))),
            Badge = u.IsEnabled ? null : L("Disabled"), Icon = Icons.User, Href = "/admin/users",
            Score = QuickMatch.Score(query, [u.UserName, u.DisplayName], [u.Email]),
        }).OrderByDescending(i => i.Score).ToList();
        return (items, rows.Count > limit);
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> OAuthClientsAsync(AccessScope scope, string query, int limit, CancellationToken cancellationToken)
    {
        if (services.GetService<OAuthClientService>() is not { } oauth) return (null, false);
        var clients = await oauth.ListAsync(scope, cancellationToken);
        return Top(clients.Select(c => new QuickSearchItem
        {
            Id = "oauth:" + c.ClientId, Group = QuickSearchGroups.OAuthClients, Title = c.DisplayName, Detail = c.ClientId,
            Subtitle = c.Dynamic ? L("GsOAuthDynamic") : c.CreatedBy, Icon = Icons.Key, Href = "/admin/oauth-clients",
            Score = QuickMatch.Score(query, [c.DisplayName, c.ClientId], c.RedirectUris),
        }), limit);
    }

    private async Task<(IReadOnlyList<QuickSearchItem>?, bool)> AuditAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var needle = query.ToLowerInvariant();
        // Bounded: only the most recent entries are scanned (the audit page filters the whole log).
        var rows = await services.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .OrderByDescending(e => e.Id).Take(AuditWindow)
            .Where(e => e.Action.ToLower().Contains(needle) || e.Actor.ToLower().Contains(needle) || (e.Target != null && e.Target.ToLower().Contains(needle)))
            .OrderByDescending(e => e.Id).Take(limit + 1)
            .Select(e => new { e.Id, e.Action, e.Actor, e.Target, e.Success, e.Timestamp })
            .ToListAsync(cancellationToken);
        // Entries about a personal project show its id only, and a match in the path after it does not count (privacy boundary).
        var personal = await services.GetRequiredService<IPersonalProjectDirectory>().GetAsync(cancellationToken);
        rows = rows.Where(e => Infrastructure.Auditing.AuditLogQuery.PersonalProjectOf(e.Target, personal) is not { } id
                               || e.Action.ToLower().Contains(needle) || e.Actor.ToLower().Contains(needle) || id.Contains(needle, StringComparison.Ordinal)).ToList();
        var items = rows.Take(limit).Select(e => new QuickSearchItem
        {
            Id = "audit:" + e.Id.ToString(CultureInfo.InvariantCulture), Group = QuickSearchGroups.Audit, Title = e.Action,
            Detail = Infrastructure.Auditing.AuditLogQuery.PersonalProjectOf(e.Target, personal) ?? e.Target,
            Subtitle = e.Actor + " · " + Ui.Date(e.Timestamp), Badge = e.Success ? null : L("GsFailed"), Icon = Icons.Shield, Href = "/admin/audit",
            Score = 1,
        }).ToList();
        return (items, rows.Count > limit);
    }
}
