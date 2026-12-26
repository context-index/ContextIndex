// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Portability;

/// <summary>Whether the bundled vectors can be used on this server.</summary>
public static class BundleModelStates
{
    /// <summary>The probe texts give the same vectors here: nothing is embedded again.</summary>
    public const string Compatible = "compatible";
    /// <summary>The bundle holds no vectors (no semantic search).</summary>
    public const string NoVectors = "no-vectors";
    /// <summary>The model is in the catalog and must be downloaded first (with its license accepted, when it asks for that).</summary>
    public const string DownloadRequired = "download-required";
    /// <summary>No profile of this server has the bundle's vector space and the model cannot be downloaded from the catalog.</summary>
    public const string Unavailable = "unavailable";
    /// <summary>The model is here but gives other vectors.</summary>
    public const string Mismatch = "mismatch";
    /// <summary>The vectors cannot be compared (no probe in the bundle, or the model does not run here).</summary>
    public const string Unverified = "unverified";

    public static bool VectorsUsable(string state) => state is Compatible or NoVectors;
}

public sealed record BundleFolderPlan(string Name, string SourcePath, SourceKind Kind, GitMode GitMode, string? MappedPath);

/// <summary>What importing a bundle would do (nothing is changed).</summary>
public sealed record ProjectImportPlan
{
    public required string ProjectId { get; init; }
    public required string Name { get; init; }
    public required string ProductVersion { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public bool ProjectExists { get; init; }
    public required string ModelState { get; init; }
    public string? ModelKey { get; init; }
    public string? CatalogModelId { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    public bool LicenseAcceptanceRequired { get; init; }
    public double? MinCosine { get; init; }
    public BundleCounts Counts { get; init; } = new(0, 0, 0, 0, 0, 0, "");
    public IReadOnlyList<BundleFolderPlan> Folders { get; init; } = [];
    public bool NeedsMapping => Folders.Any(f => f.MappedPath is null);
    /// <summary>Importable keeping the vectors (the project id is free and the vector space is confirmed).</summary>
    public bool Ready => !ProjectExists && BundleModelStates.VectorsUsable(ModelState);
}

public sealed record ProjectImportOptions
{
    /// <summary>The id of the imported project (default: the id in the bundle).</summary>
    public string? ProjectId { get; init; }
    /// <summary>Folder name → path of the folder on this server. Folders not named here stay disabled.</summary>
    public IReadOnlyDictionary<string, string> Folders { get; init; } = new Dictionary<string, string>();
    /// <summary>Leave the bundled vectors out and embed with this server's default model (when they cannot be used).</summary>
    public bool Reembed { get; init; }
}

public sealed record ProjectImportResult(string ProjectId, bool VectorsKept, IReadOnlyList<string> UnmappedFolders, long Documents, long Vectors);

/// <summary>A written bundle; the caller streams or moves the file and then disposes, which removes the working folder.</summary>
public sealed class ProjectExport(string file, string fileName, ProjectBundleManifest manifest, string directory) : IDisposable
{
    public string File { get; } = file;
    public string FileName { get; } = fileName;
    public ProjectBundleManifest Manifest { get; } = manifest;
    public void Dispose() => ProjectPortabilityService.Remove(directory);
}

/// <summary>
/// Moves a project to another ContextIndex server without indexing or embedding it again: export writes one project's knowledge into
/// a SQLite file (from a SQLite, PostgreSQL or shared database) with a manifest; import checks the manifest, confirms the vector space
/// with the probe texts and copies the rows into a new project database. A bundle is untrusted input. Administrators only, audited.
/// </summary>
public sealed class ProjectPortabilityService(
    ProjectService projects,
    IProjectsDb projectsDb,
    StorageCatalog catalog,
    KnowledgeStorePool pool,
    SharedKnowledgeStore shared,
    ProjectDatabaseLocator locator,
    ProjectStorageSettings storageSettings,
    IEmbeddingProfileStore profiles,
    IEnumerable<IEmbeddingProviderFactory> providers,
    ModelDownloadService downloads,
    EmbeddingHardwareStore hardware,
    DataPaths paths,
    IAuditLog audit,
    FeatureUsageCounters? usage = null,
    IPersonalProjectDirectory? personalProjects = null)
{
    private const int BatchSize = 200;

    private string Root => Path.Combine(paths.DataDirectory, "portability");

    /// <summary>A new empty working folder below the data directory.</summary>
    public string CreateWorkingDirectory()
    {
        var directory = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    internal static void Remove(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file still in use stays in the data folder's portability directory; it holds no more than the database beside it.
        }
    }

    private static void Require(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException("Project export and import are reserved for administrators.");
    }

    // ------------------------------------------------------------------ export

    public async Task<ProjectExport> ExportAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        Require(scope);
        projectId = projectId.Trim().ToLowerInvariant();
        var project = await projectsDb.Projects.AsNoTracking().Include(p => p.Folders).AsSplitQuery()
                          .FirstOrDefaultAsync(p => p.Id == projectId, cancellationToken)
                      ?? throw new NotFoundException($"Project '{projectId}' was not found.");
        if (await projects.IsBeingDeletedAsync(project.Id, cancellationToken))
            throw new ProjectBundleException(ProjectBundleException.NotExportable, "The project is being deleted.");
        if (personalProjects is not null && (await personalProjects.GetAsync(cancellationToken)).IsPersonal(project.Id))
            throw new ProjectBundleException(ProjectBundleException.NotExportable, "A personal project belongs to its owner and cannot be exported.");

        var directory = CreateWorkingDirectory();
        try
        {
            var profile = project.EmbeddingProfileId is { } id ? await profiles.GetAsync(id, cancellationToken) : await profiles.GetDefaultAsync(cancellationToken);
            if (profile is { Enabled: false }) profile = null;

            var database = Path.Combine(directory, ProjectBundleFile.DataEntry);
            var connectionString = ProjectDatabaseLocator.SqliteConnectionString(database);
            var analyzers = new HashSet<string>(StringComparer.Ordinal);
            KnowledgeCounts counts;
            var route = await catalog.RouteAsync(project.Id, cancellationToken);
            using (var lease = route.Database is null ? null : await pool.AcquireAsync(route.Database, cancellationToken))
            {
                var source = lease?.Store ?? shared.Store;
                await using var target = locator.Module(StorageProviderKind.Sqlite).CreateKnowledgeStore(connectionString, null, null);
                await target.InitializeAsync(cancellationToken);
                await foreach (var batch in source.ExportProjectAsync(project.Id, BatchSize, cancellationToken))
                {
                    foreach (var document in batch.Documents) analyzers.Add(document.AnalyzerFingerprint);
                    // Only the vectors of the model the project searches with; vectors of earlier models are not moved.
                    await target.ImportAsync(batch with { Embeddings = batch.Embeddings.Where(e => e.ModelKey == profile?.ModelKey).ToList() }, cancellationToken);
                }
                await target.CompleteImportAsync(cancellationToken);
                counts = await target.CountProjectAsync(project.Id, cancellationToken);
            }
            // Closing the last connection writes the journal into the database file.
            locator.ReleaseSqliteConnections(database);

            var manifest = new ProjectBundleManifest
            {
                ProductVersion = Core.Versioning.ProductInfo.Current.Version,
                CreatedAt = DateTimeOffset.UtcNow,
                KnowledgeSchemaVersion = KnowledgeSchemaVersion.Current,
                Project = new BundleProject(project.Id, project.Name, project.Description, project.Enabled, project.IndexingMode, project.IntervalMinutes,
                    project.MaxFileSizeKb, project.Folders.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => new BundleFolder(f.Id, f.Name, f.Path, f.Kind,
                        f.Enabled, f.IncludeExtensions, f.ExcludePatterns, f.GitMode, f.GitRef, f.RemoteUrl, f.Scope, f.RespectGitIgnore, f.MaxFileSizeKb)).ToList()),
                Embedding = profile is null ? null : await DescribeAsync(profile, cancellationToken),
                AnalyzerFingerprints = analyzers.Order(StringComparer.Ordinal).ToList(),
                Counts = new BundleCounts(counts.Documents, counts.Chunks, counts.Sections, counts.Entities, counts.Relations,
                    counts.EmbeddingsByModel.Values.Sum(), counts.DocumentFingerprint),
                DataBytes = new FileInfo(database).Length,
                DataSha256 = await ProjectBundleFile.HashAsync(database, cancellationToken),
            };
            var bundle = Path.Combine(directory, "bundle.zip");
            await ProjectBundleFile.WriteAsync(bundle, manifest, database, cancellationToken);
            File.Delete(database);

            await AuditAsync(scope, "project.exported", project.Id, true,
                $"{counts.Documents} documents, {counts.Chunks} chunks, {manifest.Counts.Vectors} vectors of {profile?.ModelKey ?? "(no model)"}", cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, "project-export");
            return new ProjectExport(bundle, project.Id + ProjectBundleFile.Extension, manifest, directory);
        }
        catch
        {
            Remove(directory);
            throw;
        }
    }

    private async Task<BundleEmbedding> DescribeAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
    {
        var model = EmbeddingEstimates.Catalog(profile);
        var probe = await ProbeAsync(profile, cancellationToken);
        return new BundleEmbedding
        {
            Provider = profile.Provider, Model = profile.Model, Revision = profile.Revision, ModelKey = profile.ModelKey,
            Dimensions = probe is { Count: > 0 } ? probe[0].Length : profile.Dimensions,
            CatalogModelId = model?.Id, Variant = model?.Variant, Precision = model?.Precision,
            ProbeVersion = EmbeddingConsistency.ProbeVersion,
            ProbeVectors = probe is null ? null : EmbeddingProbe.Encode(probe),
        };
    }

    /// <summary>
    /// The vectors of the probe texts of the vector-consistency check, one text per call and as queries (searching never waits for a
    /// vector space decision). Null when the model does not run here.
    /// </summary>
    private async Task<IReadOnlyList<float[]>?> ProbeAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
    {
        var factory = providers.FirstOrDefault(f => string.Equals(f.ProviderId, profile.Provider, StringComparison.OrdinalIgnoreCase));
        if (factory is null) return null;
        IEmbeddingProvider? provider = null;
        try
        {
            provider = factory.Create(profile, new EmbeddingProviderContext { ModelsDirectory = paths.ModelsDirectory });
            if (!(await provider.CheckAvailabilityAsync(cancellationToken)).Available) return null;
            var vectors = new List<float[]>();
            foreach (var text in EmbeddingConsistency.ProbeTexts)
                vectors.Add((await provider.EmbedAsync([text], EmbeddingPurpose.Query, cancellationToken))[0]);
            return vectors;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return null;
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
        }
    }

    // ------------------------------------------------------------------ inspect and import

    /// <summary>Checks a bundle against this server. Changes nothing; the outcome is audited.</summary>
    public async Task<ProjectImportPlan> InspectAsync(AccessScope scope, string bundleFile, ProjectImportOptions options, CancellationToken cancellationToken)
    {
        Require(scope);
        var directory = CreateWorkingDirectory();
        try
        {
            var (_, plan, _) = await AnalyzeAsync(bundleFile, directory, options, cancellationToken);
            await AuditAsync(scope, "project.import-checked", plan.ProjectId, true, Describe(plan), cancellationToken);
            return plan;
        }
        catch (ProjectBundleException ex)
        {
            await AuditAsync(scope, "project.import-checked", "bundle", false, ex.Code, cancellationToken);
            throw;
        }
        finally
        {
            Remove(directory);
        }
    }

    public async Task<ProjectImportResult> ImportAsync(AccessScope scope, string bundleFile, ProjectImportOptions options, CancellationToken cancellationToken)
    {
        Require(scope);
        var directory = CreateWorkingDirectory();
        var target = "bundle";
        try
        {
            var (manifest, plan, profile) = await AnalyzeAsync(bundleFile, directory, options, cancellationToken);
            target = plan.ProjectId;
            var keep = BundleModelStates.VectorsUsable(plan.ModelState) && !options.Reembed;
            if (plan.ProjectExists)
                throw new ProjectBundleException(ProjectBundleException.NotImportable, $"A project '{plan.ProjectId}' exists already: choose another id.");
            if (!keep && !options.Reembed)
                throw new ProjectBundleException(ProjectBundleException.NotImportable,
                    $"The bundled vectors cannot be used here ({plan.ModelState}). Provide the model, or import with re-embedding.");

            // Stores the profile of a catalog model that this server does not have yet.
            string? profileId = null;
            if (keep && profile is not null)
            {
                if (await profiles.GetAsync(profile.Id, cancellationToken) is null)
                {
                    await profiles.SaveAsync(profile, cancellationToken);
                    await AuditAsync(scope, "embedding-profile.created", profile.Id, true, $"{profile.ModelKey}, created by the import of project {plan.ProjectId}",
                        cancellationToken);
                }
                profileId = profile.IsDefault ? null : profile.Id;
            }

            var sources = manifest.Project.Folders.ToDictionary(f => f.Id, f => f.Id);
            var taken = await projectsDb.SourceFolders.AsNoTracking().Where(f => sources.Keys.Contains(f.Id)).Select(f => f.Id).ToListAsync(cancellationToken);
            foreach (var id in taken) sources[id] = Guid.NewGuid();

            var unmapped = new HashSet<Guid>();
            var project = BuildProject(manifest.Project, plan, options, sources, unmapped, profileId);
            // A dedicated database: the rows keep their ids, which a shared database could already use.
            var provider = (await storageSettings.GetDefaultsAsync(cancellationToken)).DefaultProvider == ProjectStorageProviders.Shared
                ? new ProjectStorageRequest { Provider = ProjectStorageProviders.Sqlite }
                : null;
            KnowledgeCounts counts = null!;
            await projects.CreateImportedAsync(scope, project, unmapped, provider, async () =>
            {
                counts = await CopyAsync(directory, manifest, project.Id, sources, keep ? profile?.ModelKey : null, cancellationToken);
            }, cancellationToken);

            var names = project.Folders.Where(f => unmapped.Contains(f.Id)).Select(f => f.Name).ToList();
            await AuditAsync(scope, "project.imported", project.Id, true,
                $"{Describe(plan)}; vectors {(keep ? "kept" : "left out (re-embedding)")}; unmapped folders: {(names.Count == 0 ? "none" : string.Join(", ", names))}",
                cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, keep ? "project-import" : "project-import.reembed");
            return new ProjectImportResult(project.Id, keep, names, counts.Documents, counts.EmbeddingsByModel.Values.Sum());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await AuditAsync(scope, "project.import-failed", target, false, ex is ProjectBundleException bundle ? bundle.Code : ex.GetType().Name, CancellationToken.None);
            usage?.Count(FeatureUsageKeys.Feature, "project-import.failed");
            throw;
        }
        finally
        {
            locator.ReleaseSqliteConnections(Path.Combine(directory, ProjectBundleFile.DataEntry));
            Remove(directory);
        }
    }

    private static string Describe(ProjectImportPlan plan) =>
        $"model {plan.ModelKey ?? "(none)"}: {plan.ModelState}; {plan.Counts.Documents} documents; exported by {Core.Auditing.AuditChanges.RedactUrls(plan.ProductVersion)}";

    private static Project BuildProject(BundleProject source, ProjectImportPlan plan, ProjectImportOptions options, IReadOnlyDictionary<Guid, Guid> sources,
        HashSet<Guid> unmapped, string? profileId)
    {
        var mapped = plan.Folders.ToDictionary(f => f.Name, f => f.MappedPath, StringComparer.OrdinalIgnoreCase);
        var project = new Project
        {
            Id = plan.ProjectId, Name = source.Name, Description = source.Description, Enabled = source.Enabled, IndexingMode = source.IndexingMode,
            IntervalMinutes = source.IntervalMinutes, MaxFileSizeKb = source.MaxFileSizeKb, EmbeddingProfileId = profileId,
        };
        foreach (var f in source.Folders)
        {
            var path = mapped.GetValueOrDefault(f.Name);
            var folder = new SourceFolder
            {
                Id = sources[f.Id], Name = f.Name, Kind = f.Kind, Enabled = path is not null && f.Enabled, IncludeExtensions = [.. f.IncludeExtensions],
                ExcludePatterns = [.. f.ExcludePatterns], Scope = f.Scope, RespectGitIgnore = f.RespectGitIgnore, MaxFileSizeKb = f.MaxFileSizeKb,
                Path = path ?? f.Path,
                // A remote mirror from a bundle is never fetched by itself: mapping it turns it into a local folder.
                GitMode = path is null ? f.GitMode : f.GitMode == GitMode.RemoteMirror ? GitMode.Auto : f.GitMode,
                GitRef = f.GitRef, RemoteUrl = path is null ? f.RemoteUrl : null,
            };
            if (path is null) unmapped.Add(folder.Id);
            project.Folders.Add(folder);
        }
        return project;
    }

    private async Task<(ProjectBundleManifest Manifest, ProjectImportPlan Plan, EmbeddingProfile? Profile)> AnalyzeAsync(string bundleFile, string directory,
        ProjectImportOptions options, CancellationToken cancellationToken)
    {
        var manifest = await ProjectBundleFile.ReadAsync(bundleFile, Path.Combine(directory, ProjectBundleFile.DataEntry), cancellationToken);
        if (manifest.KnowledgeSchemaVersion > KnowledgeSchemaVersion.Current)
            throw new ProjectBundleException(ProjectBundleException.SchemaNewer, "The bundle was written by a newer ContextIndex version: update this server first.");
        if (manifest.KnowledgeSchemaVersion < 1)
            throw new ProjectBundleException(ProjectBundleException.Invalid, "The bundle has no knowledge schema version.");

        var id = (string.IsNullOrWhiteSpace(options.ProjectId) ? manifest.Project.Id : options.ProjectId).Trim().ToLowerInvariant();
        if (!ProjectValidation.IsValidSlug(id) || PersonalProjectIds.IsReserved(id))
            throw new ProjectBundleException(ProjectBundleException.NotImportable, "The project id is not valid: use lower-case letters, digits, '-' and '_'.");
        var folders = manifest.Project.Folders;
        if (folders.Count > ProjectValidation.MaxFolders || folders.Select(f => f.Name.ToLowerInvariant()).Distinct().Count() != folders.Count
            || folders.Select(f => f.Id).Distinct().Count() != folders.Count || folders.Any(f => !ProjectValidation.IsValidSlug(f.Name) || f.GitMode == GitMode.ClientSync))
            throw new ProjectBundleException(ProjectBundleException.Invalid, "The bundle's source folders are not valid.");
        var unknown = options.Folders.Keys.FirstOrDefault(k => folders.All(f => !string.Equals(f.Name, k, StringComparison.OrdinalIgnoreCase)));
        if (unknown is not null)
            throw new ProjectBundleException(ProjectBundleException.NotImportable, "A folder mapping names a folder the bundle does not have.");
        var mappings = new Dictionary<string, string>(options.Folders, StringComparer.OrdinalIgnoreCase);
        var exists = await projectsDb.Projects.AnyAsync(p => p.Id == id, cancellationToken) || await projects.IsBeingDeletedAsync(id, cancellationToken);

        var (state, profile, model, cosine) = await CheckModelAsync(manifest.Embedding, cancellationToken);
        return (manifest, new ProjectImportPlan
        {
            ProjectId = id, Name = manifest.Project.Name, ProductVersion = manifest.ProductVersion, CreatedAt = manifest.CreatedAt, ProjectExists = exists,
            ModelState = state, ModelKey = manifest.Embedding?.ModelKey, CatalogModelId = model?.Id, License = model?.License, LicenseUrl = model?.LicenseUrl,
            LicenseAcceptanceRequired = model?.RequiresLicenseAcceptance == true, MinCosine = cosine, Counts = manifest.Counts,
            Folders = folders.Select(f => new BundleFolderPlan(f.Name, f.Path, f.Kind, f.GitMode,
                mappings.GetValueOrDefault(f.Name) is { } p && !string.IsNullOrWhiteSpace(p) ? p.Trim() : null)).ToList(),
        }, profile);
    }

    private async Task<(string State, EmbeddingProfile? Profile, CatalogModel? Model, double? MinCosine)> CheckModelAsync(BundleEmbedding? embedding,
        CancellationToken cancellationToken)
    {
        if (embedding is null) return (BundleModelStates.NoVectors, null, null, null);
        var all = await profiles.ListAsync(cancellationToken);
        var profile = all.FirstOrDefault(p => p.Enabled && p.ModelKey == embedding.ModelKey);
        var model = embedding.CatalogModelId is { } catalogId && ModelCatalog.IsBuiltIn(catalogId) ? ModelCatalog.Find(catalogId) : null;
        if (model is null && profile is not null) model = EmbeddingEstimates.Catalog(profile);
        if (model is not null && (profile is null || profile.Provider == "onnx") && !downloads.GetState(model.Id).Installed)
            return (BundleModelStates.DownloadRequired, profile, model, null);
        if (profile is null)
        {
            if (model is null) return (BundleModelStates.Unavailable, null, null, null);
            // The preset profile of the catalog model, with the bundle's revision: the same vector space only when the key agrees.
            var preset = ProjectEmbeddingService.PresetProfile(model, all);
            var revision = embedding.Revision;
            if (revision is not null && EmbeddingVectorSpaceMarker.BaseRevision(revision) == EmbeddingVectorSpaceMarker.BaseRevision(preset.Revision ?? "default"))
                preset.Revision = revision;
            if (preset.ModelKey != embedding.ModelKey) return (BundleModelStates.Unavailable, null, model, null);
            if (all.Any(p => p.Id == preset.Id)) preset.Id = $"{preset.Id}-{Guid.NewGuid().ToString("N")[..6]}";
            preset.IsDefault = false;
            profile = preset;
        }
        if (embedding.ProbeVectors is null || embedding.ProbeVersion != EmbeddingConsistency.ProbeVersion)
            return (BundleModelStates.Unverified, profile, model, null);
        float[][] recorded;
        try
        {
            recorded = new EmbeddingProbe { Model = "bundle", Device = EmbeddingDevices.Cpu, Dimensions = embedding.Dimensions, Vectors = embedding.ProbeVectors }.Decode();
        }
        catch (FormatException)
        {
            throw new ProjectBundleException(ProjectBundleException.Invalid, "The bundle's vector probe cannot be read.");
        }
        var here = await ProbeAsync(profile, cancellationToken);
        if (here is null) return (BundleModelStates.Unverified, profile, model, null);
        if (EmbeddingConsistency.Compare(recorded, here) is not { } cosine) return (BundleModelStates.Mismatch, profile, model, null);
        return (cosine.Min >= hardware.Current.Threshold ? BundleModelStates.Compatible : BundleModelStates.Mismatch, profile, model, cosine.Min);
    }

    private async Task<KnowledgeCounts> CopyAsync(string directory, ProjectBundleManifest manifest, string projectId, IReadOnlyDictionary<Guid, Guid> sources,
        string? modelKey, CancellationToken cancellationToken)
    {
        var from = manifest.Project.Id;
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.Database is null) throw new ProjectBundleException(ProjectBundleException.NotImportable, "The project has no own database.");
        using var lease = await pool.AcquireAsync(route.Database, cancellationToken);
        var connectionString = ProjectDatabaseLocator.SqliteConnectionString(Path.Combine(directory, ProjectBundleFile.DataEntry));
        await using var bundle = locator.Module(StorageProviderKind.Sqlite).CreateKnowledgeStore(connectionString, null, null);
        // A bundle of an older schema is upgraded in the working copy first (the bundle itself is the backup).
        await bundle.EnsureSchemaAsync(new KnowledgeSchemaPolicy(true, true), cancellationToken);
        await foreach (var batch in bundle.ExportProjectAsync(from, BatchSize, cancellationToken))
            await lease.Store.ImportAsync(BundleRows.Rewrite(batch, from, projectId, sources, modelKey, manifest.Embedding?.Dimensions ?? 0), cancellationToken);
        await lease.Store.CompleteImportAsync(cancellationToken);
        var counts = await lease.Store.CountProjectAsync(projectId, cancellationToken);
        if (counts.Documents != manifest.Counts.Documents || counts.Chunks != manifest.Counts.Chunks
            || modelKey is not null && counts.EmbeddingsByModel.Values.Sum() != manifest.Counts.Vectors)
            throw new ProjectBundleException(ProjectBundleException.Damaged, "The imported rows do not match the manifest.");
        return counts;
    }

    private Task AuditAsync(AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Success = success, Details = details,
        }, cancellationToken);
}
