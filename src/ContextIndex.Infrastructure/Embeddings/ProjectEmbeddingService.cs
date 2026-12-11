// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Serialization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>What a choice of the embedding model picker assigns to a project.</summary>
public enum EmbeddingChoiceKind
{
    /// <summary>No own profile: the project follows the system default profile.</summary>
    Default = 0,
    /// <summary>An existing embedding profile.</summary>
    Profile = 1,
    /// <summary>An installed catalog model without a profile: its preset profile is created when it is chosen.</summary>
    CatalogModel = 2,
}

/// <summary>One choice of the embedding model picker (project creation, project settings, the projects tab, the API).</summary>
public sealed record EmbeddingModelChoice
{
    /// <summary>"default", "profile:&lt;id&gt;" or "model:&lt;catalog id&gt;".</summary>
    public required string Key { get; init; }
    public EmbeddingChoiceKind Kind { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>The profile assigned to the project (null: the default; catalog models: the preset profile that is created).</summary>
    public string? ProfileId { get; init; }
    /// <summary>The catalog model behind the choice (built-in ONNX provider), if any.</summary>
    public string? CatalogModelId { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    public string ModelKey { get; init; } = "";
    public int Dimensions { get; init; }
    /// <summary>The profile is enabled (catalog models: always).</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>The model files are installed (server providers: always true).</summary>
    public bool Installed { get; init; } = true;
    public bool Downloading { get; init; }
    /// <summary>The profile is the system default profile.</summary>
    public bool IsDefaultProfile { get; init; }
    /// <summary>Recommendation of the catalog model: None, Fast, BestQuality or Large.</summary>
    public string Recommendation { get; init; } = nameof(ModelRecommendation.None);
    /// <summary>Estimated passages per second on this machine (catalog models), null when unknown.</summary>
    public double? ChunksPerSecond { get; init; }
    /// <summary>The choice can be assigned now: catalog models must be installed, profiles enabled.</summary>
    public bool Selectable => Kind == EmbeddingChoiceKind.CatalogModel ? Installed && !Downloading : Enabled;

    [JsonIgnore]
    public CatalogModel? Catalog => CatalogModelId is null ? null : ModelCatalog.Find(CatalogModelId);
}

/// <summary>The embedding model of a project, its embedding progress and its last indexing.</summary>
public sealed record ProjectEmbeddingAssignment
{
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }
    public bool Enabled { get; init; }
    /// <summary>The project's own profile; null when it follows the system default.</summary>
    public string? ProfileId { get; init; }
    public bool InheritsDefault => ProfileId is null;
    /// <summary>The picker choice that matches the assignment ("default" or "profile:&lt;id&gt;").</summary>
    public string ChoiceKey => ProfileId is null ? EmbeddingChoiceKeys.Default : EmbeddingChoiceKeys.Profile(ProfileId);
    public string? EffectiveProfileId { get; init; }
    public string? EffectiveProfileName { get; init; }
    public string? Provider { get; init; }
    public string? Model { get; init; }
    public string? ModelKey { get; init; }
    public int Dimensions { get; init; }
    public bool ProfileEnabled { get; init; }
    public bool ModelInstalled { get; init; } = true;
    public string IndexingMode { get; init; } = "";
    public long Chunks { get; init; }
    public long PendingChunks { get; init; }
    public long EmbeddedChunks => Math.Max(0, Chunks - PendingChunks);
    /// <summary>Estimated time to embed the pending chunks (null: unknown, e.g. server providers).</summary>
    public double? EstimatedSeconds { get; init; }
    public DateTimeOffset? LastIndexedAt { get; init; }
    public string? LastRunStatus { get; init; }
    /// <summary>An indexing run is queued or running.</summary>
    public bool IndexingActive { get; init; }
}

/// <summary>Choices and the embedding assignments of all projects the caller can manage.</summary>
public sealed record ProjectEmbeddingOverview(string? DefaultProfileId, string? DefaultProfileName, IReadOnlyList<EmbeddingModelChoice> Choices,
    IReadOnlyList<ProjectEmbeddingAssignment> Projects);

/// <summary>
/// Changes the embedding model of projects. Exactly one target: <see cref="ProfileId"/>, <see cref="EmbeddingModel"/> (a catalog
/// model; its preset profile is created when none exists) or <see cref="UseDefault"/>. Projects: <see cref="ProjectIds"/> or
/// <see cref="AllProjects"/> (then <see cref="Confirmation"/> must be <see cref="ProjectEmbeddingService.ChangeAllConfirmation"/>).
/// </summary>
public sealed record ProjectEmbeddingChangeRequest
{
    public string? ProfileId { get; init; }
    public string? EmbeddingModel { get; init; }
    public bool UseDefault { get; init; }
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public bool AllProjects { get; init; }
    /// <summary>Projects with an own (other) profile keep it; only projects that follow the default are changed.</summary>
    public bool KeepOwnProfiles { get; init; }
    /// <summary>Queue indexing runs for the changed projects that have chunks without vectors of the new model.</summary>
    public bool Reembed { get; init; } = true;
    /// <summary>Second confirmation for <see cref="AllProjects"/>.</summary>
    public string? Confirmation { get; init; }

    /// <summary>A request for a picker choice key.</summary>
    public static ProjectEmbeddingChangeRequest ForChoice(string choiceKey) => EmbeddingChoiceKeys.Parse(choiceKey) switch
    {
        (EmbeddingChoiceKind.Profile, var id) => new ProjectEmbeddingChangeRequest { ProfileId = id },
        (EmbeddingChoiceKind.CatalogModel, var id) => new ProjectEmbeddingChangeRequest { EmbeddingModel = id },
        _ => new ProjectEmbeddingChangeRequest { UseDefault = true },
    };
}

/// <summary>What a change would do (nothing is changed).</summary>
public sealed record ProjectEmbeddingChangePreview
{
    public required string TargetName { get; init; }
    /// <summary>The profile the projects get (null: the system default).</summary>
    public string? ProfileId { get; init; }
    /// <summary>The catalog model's preset profile does not exist yet and is created by the change.</summary>
    public bool ProfileWillBeCreated { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    public string ModelKey { get; init; } = "";
    public int Dimensions { get; init; }
    public bool ModelInstalled { get; init; } = true;
    /// <summary>Projects whose assignment changes.</summary>
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    /// <summary>Projects that already use the target.</summary>
    public int Unchanged { get; init; }
    /// <summary>Projects that keep their own profile (<see cref="ProjectEmbeddingChangeRequest.KeepOwnProfiles"/>).</summary>
    public int Kept { get; init; }
    /// <summary>Distinct chunk texts of the changed projects.</summary>
    public long Chunks { get; init; }
    /// <summary>Chunks of the changed projects without a vector of the target model (to re-embed).</summary>
    public long PendingChunks { get; init; }
    public double? EstimatedSeconds { get; init; }
    /// <summary>Approximate storage of the new vectors (old vectors stay until the maintenance removes unused ones).</summary>
    public long EstimatedVectorBytes { get; init; }
}

/// <summary>Result of a change.</summary>
public sealed record ProjectEmbeddingChangeResult(string? ProfileId, bool ProfileCreated, IReadOnlyList<string> ChangedProjectIds, int Unchanged, int Kept,
    long PendingChunks, int QueuedRuns);

/// <summary>Keys of <see cref="EmbeddingModelChoice"/>.</summary>
public static class EmbeddingChoiceKeys
{
    public const string Default = "default";
    private const string ProfilePrefix = "profile:";
    private const string ModelPrefix = "model:";

    public static string Profile(string profileId) => ProfilePrefix + profileId;
    public static string Model(string catalogModelId) => ModelPrefix + catalogModelId;

    public static (EmbeddingChoiceKind Kind, string? Id) Parse(string? key) =>
        key is null || key == Default ? (EmbeddingChoiceKind.Default, null)
        : key.StartsWith(ProfilePrefix, StringComparison.Ordinal) ? (EmbeddingChoiceKind.Profile, key[ProfilePrefix.Length..])
        : key.StartsWith(ModelPrefix, StringComparison.Ordinal) ? (EmbeddingChoiceKind.CatalogModel, key[ModelPrefix.Length..])
        : (EmbeddingChoiceKind.Default, null);
}

/// <summary>
/// Per-project embedding models: the choices (default, profiles, installed catalog models), the assignments of all projects
/// with their embedding progress, previews (affected projects, chunks to re-embed, estimated time) and audited changes of one,
/// several or all projects. Re-embedding runs go through the indexing queue (coalesced, concurrency budget); old vectors are
/// kept until the maintenance removes vectors that no profile uses.
/// </summary>
public sealed class ProjectEmbeddingService(
    IEmbeddingProfileStore profiles,
    IProjectsDb projectsDb,
    IIndexingDb indexingDb,
    EmbeddingModelUsageService usage,
    ModelDownloadService downloads,
    IEmbeddingService embeddings,
    IAuditLog audit)
{
    /// <summary>The phrase that confirms changing all projects (UI second confirmation and API).</summary>
    public const string ChangeAllConfirmation = "CHANGE ALL";

    private const int MaxAuditDetails = 1900;

    /// <summary>
    /// The picker choices: the default (follow the system default), every profile and every catalog model that no profile uses
    /// yet (<paramref name="includeCatalogModels"/>: only administrators can add them; not installed ones are not selectable).
    /// </summary>
    public async Task<IReadOnlyList<EmbeddingModelChoice>> GetChoicesAsync(bool includeCatalogModels, CancellationToken cancellationToken)
    {
        var all = await profiles.ListAsync(cancellationToken);
        var defaultProfile = all.FirstOrDefault(p => p.IsDefault && p.Enabled);
        var choices = new List<EmbeddingModelChoice>
        {
            defaultProfile is null
                ? new EmbeddingModelChoice { Key = EmbeddingChoiceKeys.Default, Kind = EmbeddingChoiceKind.Default, DisplayName = "", Enabled = false }
                : FromProfile(defaultProfile, EmbeddingChoiceKeys.Default, EmbeddingChoiceKind.Default, null),
        };
        choices.AddRange(all.Select(p => FromProfile(p, EmbeddingChoiceKeys.Profile(p.Id), EmbeddingChoiceKind.Profile, p.Id)));
        if (!includeCatalogModels) return choices;
        // Installed models first (selectable), then the ones to download; catalog order otherwise.
        foreach (var (model, state) in ModelCatalog.Available.Select(m => (m, downloads.GetState(m.Id))).OrderByDescending(m => m.Item2.Installed))
        {
            if (all.Any(p => UsesModel(p, model))) continue;
            var preset = PresetProfile(model, all);
            choices.Add(new EmbeddingModelChoice
            {
                Key = EmbeddingChoiceKeys.Model(model.Id), Kind = EmbeddingChoiceKind.CatalogModel, DisplayName = model.DisplayName, ProfileId = preset.Id,
                CatalogModelId = model.Id, Provider = preset.Provider, Model = preset.Model, ModelKey = preset.ModelKey, Dimensions = preset.Dimensions,
                Installed = state.Installed, Downloading = state.Downloading, Recommendation = model.Recommendation.ToString(),
                ChunksPerSecond = model.ReferenceChunksPerSecond > 0 ? EmbeddingEstimates.ChunksPerSecond(model) : null,
            });
        }
        return choices;
    }

    /// <summary>Choices, and the assignments of the projects the caller can manage (optionally filtered by name, id or model).</summary>
    public async Task<ProjectEmbeddingOverview> GetOverviewAsync(AccessScope scope, string? search, CancellationToken cancellationToken)
    {
        var all = await profiles.ListAsync(cancellationToken);
        var defaultProfile = all.FirstOrDefault(p => p.IsDefault && p.Enabled);
        var choices = await GetChoicesAsync(scope.IsAdministrator, cancellationToken);
        var projects = (await projectsDb.Projects.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken))
            .Where(p => scope.CanManage(p.Id)).ToList();
        var ids = projects.Select(p => p.Id).ToList();
        var finished = await indexingDb.IndexRuns.AsNoTracking()
            .Where(r => ids.Contains(r.ProjectId) && r.Status != IndexRunStatus.Queued && r.Status != IndexRunStatus.Running)
            .Select(r => new { r.ProjectId, r.Status, r.FinishedAt, r.QueuedAt }).ToListAsync(cancellationToken);
        var lastRuns = finished.GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.FinishedAt ?? r.QueuedAt).First());
        var active = (await indexingDb.IndexRuns.AsNoTracking()
            .Where(r => ids.Contains(r.ProjectId) && (r.Status == IndexRunStatus.Queued || r.Status == IndexRunStatus.Running))
            .Select(r => r.ProjectId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);

        var rows = new List<ProjectEmbeddingAssignment>();
        foreach (var project in projects)
        {
            var effective = project.EmbeddingProfileId is null ? defaultProfile : all.FirstOrDefault(p => p.Id == project.EmbeddingProfileId);
            var catalog = effective is null ? null : EmbeddingEstimates.Catalog(effective);
            var chunks = await usage.CountChunksAsync([project.Id], cancellationToken);
            var pending = effective is null ? chunks : await usage.CountPendingAsync(effective.ModelKey, [project.Id], cancellationToken);
            var lastRun = lastRuns.GetValueOrDefault(project.Id);
            rows.Add(new ProjectEmbeddingAssignment
            {
                ProjectId = project.Id, ProjectName = project.Name, Enabled = project.Enabled, ProfileId = project.EmbeddingProfileId,
                EffectiveProfileId = effective?.Id, EffectiveProfileName = effective?.DisplayName, Provider = effective?.Provider, Model = effective?.Model,
                ModelKey = effective?.ModelKey, Dimensions = effective?.Dimensions ?? 0, ProfileEnabled = effective?.Enabled == true,
                ModelInstalled = catalog is null || downloads.GetState(catalog.Id).Installed,
                IndexingMode = project.IndexingMode.ToString().ToLowerInvariant(), Chunks = chunks, PendingChunks = pending,
                EstimatedSeconds = effective is null ? null : EmbeddingEstimates.Duration(effective, pending)?.TotalSeconds,
                LastIndexedAt = lastRun?.FinishedAt, LastRunStatus = lastRun?.Status.ToString(), IndexingActive = active.Contains(project.Id),
            });
        }
        if (!string.IsNullOrWhiteSpace(search)) rows = rows.Where(r => Matches(r, search.Trim())).ToList();
        return new ProjectEmbeddingOverview(defaultProfile?.Id, defaultProfile?.DisplayName, choices, rows);
    }

    /// <summary>Search over project name and id, profile name and id, provider and model.</summary>
    public static bool Matches(ProjectEmbeddingAssignment row, string search) =>
        new[] { row.ProjectName, row.ProjectId, row.EffectiveProfileName, row.EffectiveProfileId, row.Provider, row.Model }
            .Any(v => v is not null && v.Contains(search, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The profile id to store on a project for a selection: an existing profile (<paramref name="profileId"/>), a catalog model
    /// (<paramref name="catalogModelId"/>; an existing profile of the model, otherwise its preset profile is created – administrators
    /// only, model installed) or null (the system default). Used when creating or saving a project.
    /// </summary>
    public async Task<string?> ResolveSelectionAsync(AccessScope scope, string? profileId, string? catalogModelId, CancellationToken cancellationToken)
    {
        profileId = string.IsNullOrWhiteSpace(profileId) ? null : profileId.Trim();
        catalogModelId = string.IsNullOrWhiteSpace(catalogModelId) ? null : catalogModelId.Trim();
        if (profileId is not null && catalogModelId is not null)
            throw ValidationException.For(nameof(Project.EmbeddingProfileId), ServiceMessages.EmbeddingTargetAmbiguous);
        if (catalogModelId is null)
        {
            if (profileId is not null && await profiles.GetAsync(profileId, cancellationToken) is null)
                throw ValidationException.For(nameof(Project.EmbeddingProfileId), ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
            return profileId;
        }
        var target = await ResolveTargetAsync(new ProjectEmbeddingChangeRequest { EmbeddingModel = catalogModelId }, "EmbeddingModel", cancellationToken);
        if (target.Create)
        {
            if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingModelAdminOnly);
            await CreateProfileAsync(scope, target, cancellationToken);
        }
        return target.ProfileId;
    }

    /// <summary>What a change would do. Callers need manage permission on every named project (all projects: administrators).</summary>
    public async Task<ProjectEmbeddingChangePreview> PreviewAsync(AccessScope scope, ProjectEmbeddingChangeRequest request, CancellationToken cancellationToken)
    {
        if (request.AllProjects && !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.EmbeddingChangeAdminOnly);
        var target = await ResolveTargetAsync(request, "Target", cancellationToken);
        var plan = await PlanAsync(scope, request, target, cancellationToken);
        var chunks = await usage.CountChunksAsync(plan.Changing, cancellationToken);
        var pending = target.Profile is null ? chunks : await usage.CountPendingAsync(target.Profile.ModelKey, plan.Changing, cancellationToken);
        return new ProjectEmbeddingChangePreview
        {
            TargetName = target.Name, ProfileId = target.ProfileId, ProfileWillBeCreated = target.Create,
            Provider = target.Profile?.Provider ?? "", Model = target.Profile?.Model ?? "", ModelKey = target.Profile?.ModelKey ?? "",
            Dimensions = target.Profile?.Dimensions ?? 0, ModelInstalled = target.Installed,
            ProjectIds = plan.Changing, Unchanged = plan.Unchanged, Kept = plan.Kept, Chunks = chunks, PendingChunks = pending,
            EstimatedSeconds = target.Profile is null ? null : EmbeddingEstimates.Duration(target.Profile, pending)?.TotalSeconds,
            EstimatedVectorBytes = EmbeddingEstimates.VectorBytes(target.Profile?.Dimensions ?? 0, pending),
        };
    }

    /// <summary>
    /// Changes the embedding model of the requested projects (administrators with an interactive session). Changing all projects
    /// requires <see cref="ChangeAllConfirmation"/>. Every changed project and every bulk change is audited with its counts.
    /// </summary>
    public async Task<ProjectEmbeddingChangeResult> ChangeAsync(AccessScope scope, ProjectEmbeddingChangeRequest request, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException(ServiceMessages.EmbeddingChangeAdminOnly);
        if (request.AllProjects && !string.Equals(request.Confirmation?.Trim(), ChangeAllConfirmation, StringComparison.Ordinal))
            throw ValidationException.For(nameof(request.Confirmation), ServiceMessages.Format(ServiceMessages.EmbeddingChangeConfirmationRequired, ChangeAllConfirmation));
        var target = await ResolveTargetAsync(request, "Target", cancellationToken);
        var plan = await PlanAsync(scope, request, target, cancellationToken);
        var created = false;
        if (target.Create && plan.Changing.Count > 0)
        {
            await CreateProfileAsync(scope, target, cancellationToken);
            created = true;
        }

        var tracked = await projectsDb.Projects.Where(p => plan.Changing.Contains(p.Id)).ToListAsync(cancellationToken);
        var previous = tracked.ToDictionary(p => p.Id, p => p.EmbeddingProfileId, StringComparer.Ordinal);
        var now = DateTimeOffset.UtcNow;
        foreach (var project in tracked)
        {
            project.EmbeddingProfileId = target.ProfileId;
            project.UpdatedAt = now;
        }
        await projectsDb.SaveChangesAsync(cancellationToken);
        if (tracked.Count > 0) embeddings.Invalidate();

        // Re-embedding: one coalesced run per enabled project that has chunks without vectors of the new model.
        long pendingTotal = 0;
        var toQueue = new List<string>();
        var pendingByProject = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var project in tracked)
        {
            var pending = target.Profile is null ? 0 : await usage.CountPendingAsync(target.Profile.ModelKey, [project.Id], cancellationToken);
            pendingByProject[project.Id] = pending;
            pendingTotal += pending;
            if (request.Reembed && project.Enabled && pending > 0) toQueue.Add(project.Id);
        }
        var queued = toQueue.Count == 0 ? 0 : await usage.EnqueueAsync(toQueue, scope.DisplayName, cancellationToken);

        var targetLabel = target.ProfileId ?? "(default)";
        foreach (var project in tracked.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.embedding-changed", Target = project.Id,
                Details = $"embedding profile: {previous[project.Id] ?? "(default)"} -> {targetLabel}; pending chunks={pendingByProject[project.Id]}; " +
                          $"re-embedding queued={(toQueue.Contains(project.Id) ? "yes" : "no")}",
            }, cancellationToken);
        }
        if (request.AllProjects || (request.ProjectIds?.Count ?? 0) > 1)
        {
            var selection = request.AllProjects ? request.KeepOwnProfiles ? "all projects following the default" : "all projects" : "selected projects";
            var details = $"scope={selection}; target={targetLabel} ({target.Name}); changed={tracked.Count}; unchanged={plan.Unchanged}; kept={plan.Kept}; " +
                          $"pending chunks={pendingTotal}; queued runs={queued}; profile created={(created ? "yes" : "no")}; projects=" +
                          string.Join(", ", tracked.Select(p => p.Id).Order(StringComparer.Ordinal));
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "project.embedding-bulk-changed", Target = targetLabel,
                Details = details.Length > MaxAuditDetails ? details[..MaxAuditDetails] + " …" : details,
            }, cancellationToken);
        }
        return new ProjectEmbeddingChangeResult(target.ProfileId, created, tracked.Select(p => p.Id).Order(StringComparer.Ordinal).ToList(), plan.Unchanged,
            plan.Kept, pendingTotal, queued);
    }

    // ------------------------------------------------------------------ internals

    /// <summary>A resolved target: the profile id stored on the projects and the profile whose model they will use.</summary>
    private sealed record Target(string? ProfileId, EmbeddingProfile? Profile, bool Create, bool Installed, string Name);

    private sealed record Plan(List<string> Changing, int Unchanged, int Kept);

    private async Task<Target> ResolveTargetAsync(ProjectEmbeddingChangeRequest request, string field, CancellationToken cancellationToken)
    {
        var profileId = string.IsNullOrWhiteSpace(request.ProfileId) ? null : request.ProfileId.Trim();
        var modelId = string.IsNullOrWhiteSpace(request.EmbeddingModel) ? null : request.EmbeddingModel.Trim();
        if ((profileId is null ? 0 : 1) + (modelId is null ? 0 : 1) + (request.UseDefault ? 1 : 0) != 1)
            throw ValidationException.For(field, ServiceMessages.EmbeddingTargetAmbiguous);
        var all = await profiles.ListAsync(cancellationToken);
        if (request.UseDefault)
        {
            var defaultProfile = all.FirstOrDefault(p => p.IsDefault && p.Enabled);
            return new Target(null, defaultProfile, false, IsInstalled(defaultProfile), defaultProfile?.DisplayName ?? "(default)");
        }
        if (profileId is not null)
        {
            var profile = all.FirstOrDefault(p => p.Id == profileId)
                ?? throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.ProjectEmbeddingProfileUnknown, profileId));
            return new Target(profile.Id, profile, false, IsInstalled(profile), profile.DisplayName);
        }
        var model = ModelCatalog.Find(modelId!) ?? throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.EmbeddingModelUnknown, modelId));
        var state = downloads.GetState(model.Id);
        if (!state.Installed || state.Downloading)
            throw ValidationException.For(field, ServiceMessages.Format(ServiceMessages.EmbeddingModelNotInstalled, model.Id));
        // An existing profile of the model (the catalog preset first, otherwise one with the model's full vector size).
        var preset = PresetProfile(model, all);
        var existing = all.FirstOrDefault(p => p.Id == preset.Id && UsesModel(p, model))
                       ?? all.Where(p => UsesModel(p, model) && p.Dimensions == model.Dimensions).OrderByDescending(p => p.Enabled).FirstOrDefault();
        return existing is not null
            ? new Target(existing.Id, existing, false, true, existing.DisplayName)
            : new Target(preset.Id, preset, true, true, preset.DisplayName);
    }

    /// <summary>Which of the requested projects change, already use the target or keep their own profile.</summary>
    private async Task<Plan> PlanAsync(AccessScope scope, ProjectEmbeddingChangeRequest request, Target target, CancellationToken cancellationToken)
    {
        var named = request.ProjectIds?.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList() ?? [];
        if (request.AllProjects && named.Count > 0) throw ValidationException.For(nameof(request.ProjectIds), ServiceMessages.EmbeddingChangeSelectionConflict);
        if (!request.AllProjects && named.Count == 0) throw ValidationException.For(nameof(request.ProjectIds), ServiceMessages.EmbeddingChangeNoProjects);
        var projects = request.AllProjects
            ? (await projectsDb.Projects.AsNoTracking().Select(p => new { p.Id, p.EmbeddingProfileId }).ToListAsync(cancellationToken)).Where(p => scope.CanManage(p.Id)).ToList()
            : await projectsDb.Projects.AsNoTracking().Where(p => named.Contains(p.Id)).Select(p => new { p.Id, p.EmbeddingProfileId }).ToListAsync(cancellationToken);
        foreach (var id in named)
        {
            // Unknown and unmanageable projects produce the same answer (no probing for project ids).
            if (!scope.CanManage(id) || projects.All(p => p.Id != id))
                throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.ProjectCannotManage, id));
        }
        var changing = new List<string>();
        int unchanged = 0, kept = 0;
        foreach (var project in projects.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            if (string.Equals(project.EmbeddingProfileId, target.ProfileId, StringComparison.Ordinal)) unchanged++;
            else if (request.KeepOwnProfiles && project.EmbeddingProfileId is not null) kept++;
            else changing.Add(project.Id);
        }
        return new Plan(changing, unchanged, kept);
    }

    private async Task CreateProfileAsync(AccessScope scope, Target target, CancellationToken cancellationToken)
    {
        var profile = target.Profile!;
        await profiles.SaveAsync(profile, cancellationToken);
        embeddings.Invalidate();
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.created", Target = profile.Id,
            Details = $"{profile.ModelKey} (catalog preset)",
        }, cancellationToken);
    }

    private EmbeddingModelChoice FromProfile(EmbeddingProfile profile, string key, EmbeddingChoiceKind kind, string? profileId)
    {
        var catalog = EmbeddingEstimates.Catalog(profile);
        var state = catalog is null ? null : downloads.GetState(catalog.Id);
        return new EmbeddingModelChoice
        {
            Key = key, Kind = kind, DisplayName = profile.DisplayName, ProfileId = profileId, CatalogModelId = catalog?.Id, Provider = profile.Provider,
            Model = profile.Model, ModelKey = profile.ModelKey, Dimensions = profile.Dimensions, Enabled = profile.Enabled, IsDefaultProfile = profile.IsDefault,
            Installed = state?.Installed ?? true, Downloading = state?.Downloading ?? false,
            Recommendation = (catalog?.Recommendation ?? ModelRecommendation.None).ToString(),
            ChunksPerSecond = catalog is { ReferenceChunksPerSecond: > 0 } ? EmbeddingEstimates.ChunksPerSecond(catalog) : null,
        };
    }

    private bool IsInstalled(EmbeddingProfile? profile) => profile is null || EmbeddingEstimates.Catalog(profile) is not { } model || downloads.GetState(model.Id).Installed;

    private static bool UsesModel(EmbeddingProfile profile, CatalogModel model) =>
        string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase) && string.Equals(profile.Model, model.Id, StringComparison.OrdinalIgnoreCase);

    /// <summary>The catalog preset profile of a model (same id as "Use this model"; a free id if that one is taken by another model).</summary>
    private static EmbeddingProfile PresetProfile(CatalogModel model, IReadOnlyList<EmbeddingProfile> all)
    {
        var id = ModelCatalog.SafeDirectoryName(model.Id);
        if (all.Any(p => p.Id == id && !UsesModel(p, model))) id += "-catalog";
        return ModelCatalog.CreateProfile(model, id, model.DisplayName);
    }
}
