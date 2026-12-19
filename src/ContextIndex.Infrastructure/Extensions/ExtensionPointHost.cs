// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>The administrators' selections of the extension points (document <c>extension-points.selections</c>).</summary>
public sealed class ExtensionSelections
{
    /// <summary>Point → selected contribution keys (global).</summary>
    public Dictionary<string, List<string>> Global { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Point → project id → selected contribution keys (project-scoped points only; overrides the global selection).</summary>
    public Dictionary<string, Dictionary<string, List<string>>> Projects { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>A contribution as the administration page and the API show it.</summary>
/// <param name="LicenseState">The plugin's reported licence state (<see cref="PluginLicenseStates"/>), "unlicensed-plugin" when the plugin has no licence check.</param>
/// <param name="Usable">The licence allows the contribution for this extension point.</param>
public sealed record ExtensionContributionInfo(string Key, string ExtensionId, string DisplayName, string PluginId, string PluginName, string Version,
    int ContractVersion, string LicenseState, bool Usable, string? LicenseProblem);

/// <summary>An extension point with its contributions and the selection.</summary>
/// <param name="Effective">The contributions in use now (empty: the built-in behaviour).</param>
public sealed record ExtensionPointInfo(string Name, int ContractVersion, string Cardinality, bool ProjectScoped, string LicenseFeature, string Default,
    IReadOnlyList<ExtensionContributionInfo> Contributions, IReadOnlyList<string> Selected, IReadOnlyDictionary<string, IReadOnlyList<string>> ProjectSelections,
    IReadOnlyList<string> Effective)
{
    /// <summary>
    /// Installed plugins that declare this point in their manifest but are not active (not approved yet, waiting for a restart, failed to
    /// load): listed greyed out with the way to approve them, never silently left out.
    /// </summary>
    public IReadOnlyList<PendingExtensionContribution> Pending { get; init; } = [];
}

/// <summary>An installed plugin whose manifest declares an extension point, while the plugin is not active.</summary>
/// <param name="Status"><c>not-approved</c> (not loaded: approve it, or decide its permissions), <c>requires-restart</c> or <c>failed</c>.</param>
public sealed record PendingExtensionContribution(string PluginId, string PluginName, string? Version, string Status)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Paid { get; init; }

    /// <summary>The package's assembly below the plugins directory.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PackagePath { get; init; }
}

/// <summary>A selection change (API, UI, CLI).</summary>
/// <param name="Keys">The contribution keys (empty: the built-in behaviour). Single points take at most one.</param>
/// <param name="ProjectId">For project-scoped points: the project whose selection changes (null: the global one).</param>
public sealed record ExtensionSelectionRequest(IReadOnlyList<string>? Keys, string? ProjectId);

/// <summary>
/// The extension points of plugin API 1.3 on the host side: the contributions of the active plugins, the administrators' selections and the
/// licence gate (<see cref="IExtensionPointResolver"/>). A contribution is used only while its plugin is active, it is selected and its licence
/// allows it: a plugin that reports a licence status must report a usable one, and a licence that lists features must list the point's
/// <see cref="PluginExtensionPoint.LicenseFeature"/>. Plugins without a licence check (third-party plugins an administrator approved) are
/// usable. Otherwise the modules get null and keep their built-in behaviour, silently.
/// </summary>
public sealed class ExtensionPointHost(PluginRuntime plugins, ExtensionStateStore state, IServiceScopeFactory scopes, ILogger<ExtensionPointHost> logger,
    FeatureUsageCounters? usage = null, TimeProvider? time = null) : IExtensionPointResolver
{
    public const string SelectionsDocument = "selections";
    public const string UnlicensedPlugin = "unlicensed-plugin";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateTimeOffset> fallbacks = new(StringComparer.Ordinal);

    public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension
    {
        var selections = state.GetCached<ExtensionSelections>(SelectionsDocument);
        var keys = Selected(selections, point, projectId);
        foreach (var key in keys)
            if (Active<T>(point, key) is { } active) return active;
        return null;
    }

    public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension
    {
        var selections = state.GetCached<ExtensionSelections>(SelectionsDocument);
        return Selected(selections, point, null).Select(k => Active<T>(point, k)).Where(a => a is not null).Select(a => a!).ToList();
    }

    public void ReportFallback(string point, string key, string reason)
    {
        var bucket = point + "|" + key + "|" + reason;
        var now = clock.GetUtcNow();
        usage?.Count(FeatureUsageKeys.Feature, "extension-point.fallback." + point);
        // Logged as a warning once an hour per contribution and reason like the audit entry (points called every few seconds, such as the
        // top bar's, would flood the log otherwise); the repetitions at debug level.
        if (fallbacks.TryGetValue(bucket, out var last) && now - last < TimeSpan.FromHours(1))
        {
            logger.LogDebug("Extension point {Point}: {Key} was not used ({Reason}); the built-in behaviour ran", point, key, reason);
            return;
        }
        logger.LogWarning("Extension point {Point}: {Key} was not used ({Reason}); the built-in behaviour ran", point, key, reason);
        fallbacks[bucket] = now;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                    await audit.WriteAsync(new AuditEvent
                    {
                        Actor = "system", Action = "extension-point.fell-back", Target = Clip(point + ":" + key, 512), Success = false, Details = Clip(reason, 1000),
                        Channel = AuditChannels.System,
                    });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "Auditing an extension-point fallback failed");
            }
        });
    }

    /// <summary>Every extension point with its contributions, licences and selections (administration page, API, CLI).</summary>
    public async Task<IReadOnlyList<ExtensionPointInfo>> DescribeAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var selections = await state.GetAsync<ExtensionSelections>(SelectionsDocument, cancellationToken);
        var pending = PendingPackages();
        return PluginExtensionPoints.All.Select(point =>
        {
            var contributions = plugins.ExtensionContributions.Where(c => c.Point == point.Name).Select(c => Describe(point, c)).ToList();
            var selected = selections.Global.GetValueOrDefault(point.Name) ?? [];
            var perProject = selections.Projects.GetValueOrDefault(point.Name)?.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.Ordinal)
                             ?? new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            var effective = selected.Where(k => contributions.Any(c => c.Key == k && c.Usable)).Take(point.Cardinality == ExtensionCardinality.Single ? 1 : int.MaxValue).ToList();
            return new ExtensionPointInfo(point.Name, point.ContractVersion, point.Cardinality == ExtensionCardinality.Single ? "single" : "multiple", point.ProjectScoped,
                point.LicenseFeature, point.Default, contributions, selected, perProject, effective)
            {
                Pending = pending.Where(p => p.Points.Contains(point.Name, StringComparer.Ordinal)).Select(p => p.Contribution).ToList(),
            };
        }).ToList();
    }

    /// <summary>
    /// The installed packages with a manifest whose plugin is not active (no version of it is), with the extension points their manifests
    /// declare. A plugin directory that cannot be read lists none.
    /// </summary>
    private List<(PendingExtensionContribution Contribution, IReadOnlyList<string> Points)> PendingPackages()
    {
        try
        {
            var running = plugins.Describe();
            var active = running.Where(r => r.State == PluginRuntimeState.Active && !r.RevokedPendingRestart).Select(r => r.PluginId).OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            return plugins.Scan().Packages
                .Where(p => p.Manifest is { Id: { Length: > 0 } } && !active.Contains(p.Manifest.Id))
                .Select(p =>
                {
                    var state = running.FirstOrDefault(r => r.Sha256 == p.Sha256)?.State;
                    var status = state switch
                    {
                        PluginRuntimeState.Failed => "failed",
                        PluginRuntimeState.PendingRestart => "requires-restart",
                        _ => "not-approved",
                    };
                    return (new PendingExtensionContribution(p.Manifest!.Id!, p.Manifest.Name ?? p.DisplayName ?? p.Manifest.Id!, p.Manifest.Version, status)
                        { Paid = p.Manifest.Pricing?.Model == PluginPricingModels.Paid, PackagePath = p.RelativePath },
                        (IReadOnlyList<string>)p.Manifest.Capabilities);
                })
                .GroupBy(p => p.Item1.PluginId, StringComparer.Ordinal).Select(g => g.First())
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogDebug(ex, "The installed plugin packages could not be read for the extension points");
            return [];
        }
    }

    /// <summary>Changes the selection of an extension point (administrators only; audited; empty keys: the built-in behaviour).</summary>
    public Task<ExtensionPointInfo> SelectAsync(AccessScope scope, string point, ExtensionSelectionRequest request, CancellationToken cancellationToken) =>
        SelectAsync(scope, point, request, null, cancellationToken);

    /// <summary>
    /// Changes the selection of an extension point like <see cref="SelectAsync(AccessScope, string, ExtensionSelectionRequest, CancellationToken)"/>;
    /// <paramref name="via"/> (<see cref="ExtensionSelectionSources"/>) names the place the change came from in the audit entry.
    /// </summary>
    public async Task<ExtensionPointInfo> SelectAsync(AccessScope scope, string point, ExtensionSelectionRequest request, string? via, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var descriptor = Descriptor(point);
        var keys = Keys(request.Keys);
        var projectId = ProjectOf(descriptor, request.ProjectId);
        Validate(descriptor, keys);
        return await ChangeAsync(scope, descriptor, projectId, _ => keys, via, cancellationToken);
    }

    /// <summary>
    /// Adds one contribution to the global selection (administrators only; audited): the change is made on the stored selection under the
    /// store's lock, so a selection another administrator made at the same time is kept. A single point gets this contribution instead of its
    /// current one. Nothing is written when it is selected already.
    /// </summary>
    public async Task<bool> AddToSelectionAsync(AccessScope scope, string point, string key, string? via, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var descriptor = Descriptor(point);
        var added = Keys([key]);
        if (added.Count == 0) throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["key"] = ["A contribution key is required."] });
        Validate(descriptor, added);
        bool changed = false;
        await ChangeAsync(scope, descriptor, null, current =>
        {
            changed = !current.Contains(added[0], StringComparer.Ordinal);
            if (descriptor.Cardinality == ExtensionCardinality.Single) return added;
            List<string> keys = current.Contains(added[0], StringComparer.Ordinal) ? [.. current] : [.. current, added[0]];
            Validate(descriptor, keys);
            return keys;
        }, via, cancellationToken);
        return changed;
    }

    /// <summary>
    /// Removes one contribution from the global selection (administrators only; audited; the Undo of <see cref="AddToSelectionAsync"/>): other
    /// contributions selected meanwhile stay selected. Nothing is written when it is not selected.
    /// </summary>
    public async Task<ExtensionPointInfo> RemoveFromSelectionAsync(AccessScope scope, string point, string key, string? via, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var descriptor = Descriptor(point);
        var removed = (key ?? "").Trim();
        return await ChangeAsync(scope, descriptor, null, current => current.Where(k => k != removed).ToList(), via, cancellationToken);
    }

    /// <summary>Applies the displayed change only if its affected choices still match what the administrator saw.</summary>
    public async Task<bool> TryChangeFeatureAsync(AccessScope scope, string point, IReadOnlyList<string> before,
        IReadOnlyList<string> after, CancellationToken cancellationToken, string via = ExtensionSelectionSources.Features)
    {
        PluginAccess.EnsureAdministrator(scope);
        var descriptor = Descriptor(point);
        var added = after.Except(before).ToArray();
        var removed = before.Except(after).ToArray();
        bool applied = false;
        await ChangeAsync(scope, descriptor, null, current =>
        {
            if (descriptor.Cardinality == ExtensionCardinality.Single && !current.SequenceEqual(before)
                || added.Any(current.Contains) || removed.Any(k => !current.Contains(k))) return current;
            var next = current.Except(removed).Concat(added).ToArray();
            Validate(descriptor, next);
            applied = true;
            return next;
        }, via, cancellationToken);
        return applied;
    }

    private static PluginExtensionPoint Descriptor(string point) =>
        PluginExtensionPoints.Find(point) ?? throw new NotFoundException($"Unknown extension point '{Clip(point ?? "", 80)}'.");

    private static List<string> Keys(IReadOnlyList<string>? keys) =>
        (keys ?? []).Select(k => (k ?? "").Trim()).Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).ToList();

    private static string? ProjectOf(PluginExtensionPoint descriptor, string? project)
    {
        var projectId = string.IsNullOrWhiteSpace(project) ? null : project.Trim().ToLowerInvariant();
        if (projectId is not null && !descriptor.ProjectScoped)
            throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["projectId"] = [$"'{descriptor.Name}' has one selection for all projects."],
            });
        return projectId;
    }

    private static void Validate(PluginExtensionPoint descriptor, IReadOnlyList<string> keys)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (descriptor.Cardinality == ExtensionCardinality.Single && keys.Count > 1) errors["keys"] = [$"'{descriptor.Name}' takes one contribution at most."];
        if (keys.Count > 20) errors["keys"] = ["At most 20 contributions can be selected."];
        if (keys.Any(k => k.Length > 200 || !k.Contains('/', StringComparison.Ordinal))) errors["keys"] = ["A contribution key is '<plugin id>/<extension id>'."];
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
    }

    /// <summary>
    /// Writes the selection <paramref name="change"/> computes from the stored one (under the store's lock), then audits the change with the old
    /// and new keys and its source, counts it and tells the listeners. A key of a plugin that is not active is allowed (the plugin may be
    /// installed later or activated after a restart).
    /// </summary>
    private async Task<ExtensionPointInfo> ChangeAsync(AccessScope scope, PluginExtensionPoint descriptor, string? projectId,
        Func<IReadOnlyList<string>, IReadOnlyList<string>> change, string? via, CancellationToken cancellationToken)
    {
        var point = descriptor.Name;
        IReadOnlyList<string> keys = [];
        var (before, _) = await state.UpdateAsync<ExtensionSelections>(SelectionsDocument, scope.DisplayName, selections =>
        {
            var current = Selected(selections, point, projectId, inherit: false);
            keys = change(current).ToList();
            if (current.SequenceEqual(keys, StringComparer.Ordinal)) return null;
            if (projectId is null)
            {
                if (keys.Count == 0) selections.Global.Remove(point);
                else selections.Global[point] = [.. keys];
            }
            else
            {
                if (!selections.Projects.TryGetValue(point, out var projects)) selections.Projects[point] = projects = new(StringComparer.Ordinal);
                if (keys.Count == 0) projects.Remove(projectId);
                else projects[projectId] = [.. keys];
                if (projects.Count == 0) selections.Projects.Remove(point);
            }
            return selections;
        }, cancellationToken);
        var old = Selected(Deserialize(before), point, projectId, inherit: false);
        if (!old.SequenceEqual(keys, StringComparer.Ordinal))
        {
            using var audit = scopes.CreateScope();
            var details = AuditChanges.Change("selection", old.Count == 0 ? "built-in" : string.Join(", ", old), keys.Count == 0 ? "built-in" : string.Join(", ", keys)) ?? "";
            if (ExtensionSelectionSources.IsKnown(via)) details += "; via: " + via;
            await PluginAccess.AuditAsync(audit.ServiceProvider.GetRequiredService<IAuditLog>(), scope, "extension-point.selection-changed",
                projectId is null ? point : point + " (project " + projectId + ")", true, details, cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, keys.Count == 0 ? "extension-point.built-in." + point : "extension-point.selected." + point);
            SelectionChanged?.Invoke(point, projectId);
            plugins.NotifyStateChanged(PluginChangeReasons.Selection);
        }
        return (await DescribeAsync(scope, cancellationToken)).First(p => p.Name == point);
    }

    /// <summary>Raised after a selection changed in this process (point, project or null).</summary>
    public event Action<string, string?>? SelectionChanged;

    /// <summary>The licence verdict of a contribution for its extension point (null: usable).</summary>
    public string? LicenseProblem(PluginExtensionContribution contribution)
    {
        // A free plugin (manifest pricing) needs no licence, even with a licence check; a paid one is refused with what to do.
        if (plugins.LicenseRefusal(contribution.PluginId) is { } refusal) return refusal;
        if (!plugins.RequiresLicense(contribution.PluginId)) return null;
        var status = plugins.LicenseStatus(contribution.PluginId)!;
        var point = PluginExtensionPoints.Find(contribution.Point);
        if (status.Features is { Count: > 0 } features && point is not null && !point.AllowsFeature(features))
            return $"The plugin's licence does not include '{point.LicenseFeature}'.";
        return ChatKindProblem(contribution.Extension, status.Features);
    }

    /// <summary>Images and files are licensed apart: each chat attachment handler needs the feature of its kind (null: allowed).</summary>
    public static string? ChatKindProblem(IPluginExtension extension, IReadOnlyList<string>? features)
    {
        if (extension is not IChatAttachmentHandler handler || features is not { Count: > 0 }) return null;
        string needed;
        try { needed = handler.Kind == ChatAttachmentKinds.Image ? PluginExtensionPoints.ChatImagesFeature : PluginExtensionPoints.ChatFilesFeature; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return "The plugin's attachment handler failed."; }
        return features.Contains(needed, StringComparer.Ordinal) ? null : $"The plugin's licence does not include '{needed}'.";
    }

    private ActiveExtension<T>? Active<T>(string point, string key) where T : class, IPluginExtension
    {
        var contribution = plugins.ExtensionContributions.FirstOrDefault(c => c.Point == point && c.Key == key);
        if (contribution?.Extension is not T extension) return null;
        if (LicenseProblem(contribution) is { } problem)
        {
            ReportFallback(point, key, problem);
            return null;
        }
        return new ActiveExtension<T>(key, contribution.PluginId, contribution.PluginName, contribution.Version, extension);
    }

    private ExtensionContributionInfo Describe(PluginExtensionPoint point, PluginExtensionContribution c)
    {
        var problem = LicenseProblem(c);
        var licence = plugins.HasLicenseCheck(c.PluginId) ? plugins.LicenseStatus(c.PluginId)?.State ?? PluginLicenseStates.Missing : UnlicensedPlugin;
        int version;
        try { version = c.Extension.ContractVersion; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { version = 0; }
        return new ExtensionContributionInfo(c.Key, c.Key[(c.Key.LastIndexOf('/') + 1)..], SafeName(c), c.PluginId, c.PluginName, c.Version, version, licence,
            problem is null, problem);
    }

    private static string SafeName(PluginExtensionContribution c)
    {
        try { return Clip(c.Extension.DisplayName ?? c.Key, 200); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return c.Key; }
    }

    private static IReadOnlyList<string> Selected(ExtensionSelections selections, string point, string? projectId, bool inherit = true)
    {
        if (projectId is not null && selections.Projects.TryGetValue(point, out var projects) && projects.TryGetValue(projectId, out var own)) return own;
        if (projectId is not null && !inherit) return [];
        return selections.Global.GetValueOrDefault(point) ?? (IReadOnlyList<string>)[];
    }

    private static ExtensionSelections Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ExtensionSelections();
        try { return System.Text.Json.JsonSerializer.Deserialize<ExtensionSelections>(json, ExtensionStateStore.Json) ?? new ExtensionSelections(); }
        catch (System.Text.Json.JsonException) { return new ExtensionSelections(); }
    }

    internal static string Clip(string value, int max) => value.Length > max ? value[..max] : value;
}
