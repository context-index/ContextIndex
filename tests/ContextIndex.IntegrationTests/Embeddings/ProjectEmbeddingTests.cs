// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Per-project embedding models: the picker choices (default, profiles, installed catalog models), creating projects with the
/// default, an explicit profile or a catalog model (preset profile created on demand), changing one, several or all projects
/// (with and without keeping own profiles), the second confirmation, re-embedding runs, audit entries and authorization.
/// </summary>
public sealed class ProjectEmbeddingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A maintainer who can manage <paramref name="projects"/> only.</summary>
    private static AccessScope Maintainer(params string[] projects) => new()
    {
        IsAuthenticated = true, UserId = "maintainer", DisplayName = "maintainer",
        ReadableProjects = projects.ToHashSet(), ManageableProjects = projects.ToHashSet(),
    };

    private static async Task SaveProfileAsync(TestEnvironment env, string id, string model)
    {
        await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = id, DisplayName = "Hash " + id, Provider = HashEmbeddingProviderFactory.Id, Model = model, Dimensions = 64, Enabled = true,
            }, Ct);
            return 0;
        });
        env.Services.GetRequiredService<IEmbeddingService>().Invalidate();
    }

    /// <summary>Marks a catalog model as installed (its files exist; their content does not matter for these tests).</summary>
    private static void InstallFake(TestEnvironment env, string modelId)
    {
        var model = ModelCatalog.Find(modelId)!;
        var directory = Path.Combine(env.Services.GetRequiredService<IDataPaths>().ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
        Directory.CreateDirectory(directory);
        foreach (var file in model.Files) File.WriteAllText(Path.Combine(directory, file.LocalName), "x");
    }

    private static Task<T> WithServiceAsync<T>(TestEnvironment env, Func<ProjectEmbeddingService, Task<T>> action) =>
        env.WithScopeAsync(sp => action(sp.GetRequiredService<ProjectEmbeddingService>()));

    private static Task<Project?> ProjectAsync(TestEnvironment env, string id) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IProjectsDb>().Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, Ct));

    private static Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    private static Task<List<IndexRun>> QueuedAsync(TestEnvironment env) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().Where(r => r.Status == IndexRunStatus.Queued).ToListAsync(Ct));

    private static Task<Project> CreateAsync(TestEnvironment env, string id, string folder, string? profileId = null, string? catalogModel = null,
        AccessScope? scope = null) =>
        env.WithScopeAsync(async sp =>
        {
            var caller = scope ?? TestEnvironment.Admin;
            var resolved = await sp.GetRequiredService<ProjectEmbeddingService>().ResolveSelectionAsync(caller, profileId, catalogModel, Ct);
            return await sp.GetRequiredService<ProjectService>().CreateAsync(caller, new Project
            {
                Id = id, Name = id, IndexingMode = IndexingMode.Manual, EmbeddingProfileId = resolved,
                Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }, Ct);
        });

    private static string Docs(TestEnvironment env, string name, string text)
    {
        var folder = Path.Combine(env.Root, "sources", name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "guide.md"), $"# {name}\n\n{text}\n\n## Details\n\nThe {name} guide explains orders, invoices and shipments.\n");
        return folder;
    }

    [Fact]
    public async Task Choices_list_the_default_every_profile_and_installed_catalog_models_without_a_profile()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SaveProfileAsync(env, "hash-b", "hash-b");
        InstallFake(env, ModelCatalog.ArcticEmbedId);

        var choices = await WithServiceAsync(env, s => s.GetChoicesAsync(includeCatalogModels: true, Ct));
        var first = choices[0];
        Assert.Equal((EmbeddingChoiceKeys.Default, EmbeddingChoiceKind.Default, null), (first.Key, first.Kind, first.ProfileId));
        Assert.False(string.IsNullOrEmpty(first.DisplayName));
        Assert.Contains(choices, c => c.Key == EmbeddingChoiceKeys.Profile("default") && c.IsDefaultProfile);
        Assert.Contains(choices, c => c.Key == EmbeddingChoiceKeys.Profile("hash-b") && c.Selectable);

        // The default profile uses the hash provider in tests, so every catalog model is offered: installed ones are selectable.
        var arctic = Assert.Single(choices, c => c.Key == EmbeddingChoiceKeys.Model(ModelCatalog.ArcticEmbedId));
        Assert.True(arctic.Installed);
        Assert.True(arctic.Selectable);
        Assert.Equal("snowflake-arctic-embed-l-v2.0", arctic.ProfileId);
        Assert.Equal(1024, arctic.Dimensions);
        Assert.NotNull(arctic.ChunksPerSecond);
        var gemma = Assert.Single(choices, c => c.Key == EmbeddingChoiceKeys.Model(ModelCatalog.EmbeddingGemmaId));
        Assert.False(gemma.Installed);
        Assert.False(gemma.Selectable);
        Assert.Equal(nameof(ModelRecommendation.BestQuality), gemma.Recommendation);

        // Without catalog models (callers who cannot add profiles), and once a profile uses a model it is no longer offered twice.
        Assert.DoesNotContain(await WithServiceAsync(env, s => s.GetChoicesAsync(includeCatalogModels: false, Ct)), c => c.Kind == EmbeddingChoiceKind.CatalogModel);
        await WithServiceAsync(env, s => s.ResolveSelectionAsync(TestEnvironment.Admin, null, ModelCatalog.ArcticEmbedId, Ct));
        var after = await WithServiceAsync(env, s => s.GetChoicesAsync(includeCatalogModels: true, Ct));
        Assert.DoesNotContain(after, c => c.Key == EmbeddingChoiceKeys.Model(ModelCatalog.ArcticEmbedId));
        Assert.Contains(after, c => c.Key == EmbeddingChoiceKeys.Profile("snowflake-arctic-embed-l-v2.0"));
    }

    [Fact]
    public async Task Projects_are_created_with_the_default_an_explicit_profile_or_a_catalog_model()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SaveProfileAsync(env, "hash-b", "hash-b");
        InstallFake(env, ModelCatalog.ArcticEmbedId);

        Assert.Null((await CreateAsync(env, "plain", Docs(env, "plain", "Default model."))).EmbeddingProfileId);
        Assert.Equal("hash-b", (await CreateAsync(env, "explicit", Docs(env, "explicit", "Own profile."), profileId: "hash-b")).EmbeddingProfileId);

        // A catalog model without a profile: its preset profile is created once (audited) and reused afterwards.
        var catalog = await CreateAsync(env, "catalog", Docs(env, "catalog", "Catalog model."), catalogModel: ModelCatalog.ArcticEmbedId);
        Assert.Equal("snowflake-arctic-embed-l-v2.0", catalog.EmbeddingProfileId);
        var profile = await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetAsync("snowflake-arctic-embed-l-v2.0", Ct));
        Assert.NotNull(profile);
        Assert.Equal(("onnx", ModelCatalog.ArcticEmbedId, 1024, "query: "), (profile.Provider, profile.Model, profile.Dimensions, profile.QueryPrefix));
        Assert.False(profile.IsDefault);
        var second = await CreateAsync(env, "catalog-2", Docs(env, "catalog-2", "Catalog model again."), catalogModel: ModelCatalog.ArcticEmbedId);
        Assert.Equal("snowflake-arctic-embed-l-v2.0", second.EmbeddingProfileId);
        var created = Assert.Single(await AuditAsync(env, "embedding-profile.created"));
        Assert.Equal("snowflake-arctic-embed-l-v2.0", created.Target);
        Assert.Contains(await AuditAsync(env, "project.created"), a => a.Target == "catalog" && a.Details!.Contains("embedding profile: snowflake-arctic-embed-l-v2.0", StringComparison.Ordinal));

        // Validation: unknown profile, unknown or not installed model, both at once.
        var unknown = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(env, "bad-1", Docs(env, "bad-1", "x"), profileId: "nope"));
        Assert.Contains("'nope' does not exist", unknown.Errors["EmbeddingProfileId"][0], StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin,
            new Project { Id = "bad-2", Name = "bad-2", EmbeddingProfileId = "missing-profile" }, Ct)));
        var notInstalled = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(env, "bad-3", Docs(env, "bad-3", "x"), catalogModel: ModelCatalog.EmbeddingGemmaId));
        Assert.Contains("is not installed", notInstalled.Errors["EmbeddingModel"][0], StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(env, "bad-4", Docs(env, "bad-4", "x"), catalogModel: "no-such-model"));
        await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(env, "bad-5", Docs(env, "bad-5", "x"), profileId: "hash-b", catalogModel: ModelCatalog.ArcticEmbedId));
        Assert.Null(await ProjectAsync(env, "bad-1"));
        Assert.Null(await ProjectAsync(env, "bad-2"));

        // Only administrators create profiles; an existing profile of the model can be chosen by project maintainers.
        InstallFake(env, ModelCatalog.BgeM3Id);
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.ResolveSelectionAsync(Maintainer("plain"), null, ModelCatalog.BgeM3Id, Ct)));
        Assert.Equal("snowflake-arctic-embed-l-v2.0",
            await WithServiceAsync(env, s => s.ResolveSelectionAsync(Maintainer("plain"), null, ModelCatalog.ArcticEmbedId, Ct)));
    }

    /// <summary>Three indexed projects (hash embeddings of the default profile): alpha and beta follow the default, gamma uses hash-c.</summary>
    private static async Task<TestEnvironment> IndexedProjectsAsync()
    {
        var env = await TestEnvironment.CreateAsync();
        await SaveProfileAsync(env, "hash-b", "hash-b");
        await SaveProfileAsync(env, "hash-c", "hash-c");
        await CreateAsync(env, "alpha", Docs(env, "alpha", "Alpha explains the order process."));
        await CreateAsync(env, "beta", Docs(env, "beta", "Beta explains the invoice process."));
        await CreateAsync(env, "gamma", Docs(env, "gamma", "Gamma explains the shipment process."), profileId: "hash-c");
        foreach (var id in new[] { "alpha", "beta", "gamma" }) Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync(id)).Status);
        return env;
    }

    [Fact]
    public async Task Overview_lists_assignments_with_progress_and_search()
    {
        await using var env = await IndexedProjectsAsync();
        var overview = await WithServiceAsync(env, s => s.GetOverviewAsync(TestEnvironment.Admin, null, Ct));
        Assert.Equal("default", overview.DefaultProfileId);
        Assert.Equal(["alpha", "beta", "gamma"], overview.Projects.Select(p => p.ProjectId));
        var alpha = overview.Projects[0];
        Assert.True(alpha.InheritsDefault);
        Assert.Equal(("default", HashEmbeddingProviderFactory.Id, 64), (alpha.EffectiveProfileId, alpha.Provider, alpha.Dimensions));
        Assert.True(alpha.Chunks > 0);
        Assert.Equal(0, alpha.PendingChunks);
        Assert.Equal(alpha.Chunks, alpha.EmbeddedChunks);
        Assert.Equal("Succeeded", alpha.LastRunStatus);
        Assert.NotNull(alpha.LastIndexedAt);
        var gamma = overview.Projects[2];
        Assert.False(gamma.InheritsDefault);
        Assert.Equal(("hash-c", "profile:hash-c"), (gamma.EffectiveProfileId, gamma.ChoiceKey));

        Assert.Equal(["gamma"], (await WithServiceAsync(env, s => s.GetOverviewAsync(TestEnvironment.Admin, "hash-c", Ct))).Projects.Select(p => p.ProjectId));
        Assert.Equal(["beta"], (await WithServiceAsync(env, s => s.GetOverviewAsync(TestEnvironment.Admin, "BETA", Ct))).Projects.Select(p => p.ProjectId));
        // Maintainers see only the projects they manage.
        Assert.Equal(["beta"], (await WithServiceAsync(env, s => s.GetOverviewAsync(Maintainer("beta"), null, Ct))).Projects.Select(p => p.ProjectId));
    }

    [Fact]
    public async Task One_project_is_changed_with_a_preview_queued_re_embedding_and_an_audit_entry()
    {
        await using var env = await IndexedProjectsAsync();
        var preview = await WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", ProjectIds = ["alpha"] }, Ct));
        Assert.Equal(["alpha"], preview.ProjectIds);
        Assert.Equal((0, 0), (preview.Unchanged, preview.Kept));
        Assert.True(preview.Chunks > 0);
        Assert.Equal(preview.Chunks, preview.PendingChunks);
        Assert.Null(preview.EstimatedSeconds); // a server provider: no measured throughput
        Assert.Equal(preview.PendingChunks * 64 * sizeof(float), preview.EstimatedVectorBytes);
        Assert.Equal("alpha", (await ProjectAsync(env, "alpha"))!.Name);
        Assert.Null((await ProjectAsync(env, "alpha"))!.EmbeddingProfileId); // a preview changes nothing

        var result = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", ProjectIds = ["alpha"] }, Ct));
        Assert.Equal(["alpha"], result.ChangedProjectIds);
        Assert.Equal((1, preview.PendingChunks, false), (result.QueuedRuns, result.PendingChunks, result.ProfileCreated));
        Assert.Equal("hash-b", (await ProjectAsync(env, "alpha"))!.EmbeddingProfileId);
        var run = Assert.Single(await QueuedAsync(env));
        Assert.Equal(("alpha", IndexTrigger.ConfigurationChange), (run.ProjectId, run.Trigger));
        var audit = Assert.Single(await AuditAsync(env, "project.embedding-changed"));
        Assert.Equal("alpha", audit.Target);
        Assert.Contains("(default) -> hash-b", audit.Details, StringComparison.Ordinal);
        Assert.Contains($"pending chunks={preview.PendingChunks}", audit.Details, StringComparison.Ordinal);
        Assert.Empty(await AuditAsync(env, "project.embedding-bulk-changed"));

        // Back to the default: its vectors still exist (old vectors are kept), so nothing is queued.
        var back = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, new ProjectEmbeddingChangeRequest { UseDefault = true, ProjectIds = ["alpha"] }, Ct));
        Assert.Equal((0L, 0), (back.PendingChunks, back.QueuedRuns));
        Assert.Null((await ProjectAsync(env, "alpha"))!.EmbeddingProfileId);
        Assert.Single(await QueuedAsync(env));
    }

    [Fact]
    public async Task All_projects_change_only_with_the_confirmation_and_optionally_keep_own_profiles()
    {
        await using var env = await IndexedProjectsAsync();
        var keep = new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", AllProjects = true, KeepOwnProfiles = true };

        // The second confirmation is required; a wrong phrase changes nothing.
        foreach (var confirmation in new string?[] { null, "", "change all", "CHANGE" })
        {
            var error = await Assert.ThrowsAsync<ValidationException>(() => WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, keep with { Confirmation = confirmation }, Ct)));
            Assert.Contains("CHANGE ALL", error.Errors["Confirmation"][0], StringComparison.Ordinal);
        }
        Assert.Null((await ProjectAsync(env, "alpha"))!.EmbeddingProfileId);

        // Keep own profiles: only the projects that follow the default switch.
        var preview = await WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, keep, Ct));
        Assert.Equal(["alpha", "beta"], preview.ProjectIds);
        Assert.Equal((0, 1), (preview.Unchanged, preview.Kept));
        var kept = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, keep with { Confirmation = " CHANGE ALL ", Reembed = false }, Ct));
        Assert.Equal(["alpha", "beta"], kept.ChangedProjectIds);
        Assert.Equal((0, 1, 0), (kept.Unchanged, kept.Kept, kept.QueuedRuns));
        Assert.True(kept.PendingChunks > 0);
        Assert.Empty(await QueuedAsync(env)); // reembed=false: nothing queued
        Assert.Equal("hash-c", (await ProjectAsync(env, "gamma"))!.EmbeddingProfileId);
        var bulk = Assert.Single(await AuditAsync(env, "project.embedding-bulk-changed"));
        Assert.Equal("hash-b", bulk.Target);
        Assert.Contains("scope=all projects following the default", bulk.Details, StringComparison.Ordinal);
        Assert.Contains("changed=2; unchanged=0; kept=1", bulk.Details, StringComparison.Ordinal);
        Assert.Contains("queued runs=0", bulk.Details, StringComparison.Ordinal);
        Assert.Contains("projects=alpha, beta", bulk.Details, StringComparison.Ordinal);
        Assert.Equal(2, (await AuditAsync(env, "project.embedding-changed")).Count);

        // All projects: gamma switches too (alpha and beta already use the target); re-embedding is queued for it only.
        var all = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin,
            new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", AllProjects = true, Confirmation = ProjectEmbeddingService.ChangeAllConfirmation }, Ct));
        Assert.Equal(["gamma"], all.ChangedProjectIds);
        Assert.Equal((2, 0, 1), (all.Unchanged, all.Kept, all.QueuedRuns));
        Assert.Equal(["gamma"], (await QueuedAsync(env)).Select(r => r.ProjectId));
        Assert.Equal("hash-b", (await ProjectAsync(env, "gamma"))!.EmbeddingProfileId);
        Assert.Equal(2, (await AuditAsync(env, "project.embedding-bulk-changed")).Count);

        // Selected projects back to the default: a bulk entry with both projects. Alpha still has the default model's vectors (old
        // vectors are kept); gamma never had them, and its already queued run absorbs the request (coalesced).
        var selected = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin,
            new ProjectEmbeddingChangeRequest { UseDefault = true, ProjectIds = ["alpha", "gamma"] }, Ct));
        Assert.Equal(["alpha", "gamma"], selected.ChangedProjectIds);
        Assert.Equal(1, selected.QueuedRuns);
        Assert.Equal(["gamma"], (await QueuedAsync(env)).Select(r => r.ProjectId));
        Assert.Contains("scope=selected projects", (await AuditAsync(env, "project.embedding-bulk-changed")).Last().Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changing_to_a_catalog_model_creates_its_profile_once()
    {
        await using var env = await IndexedProjectsAsync();
        InstallFake(env, ModelCatalog.ArcticEmbedId);
        var request = new ProjectEmbeddingChangeRequest { EmbeddingModel = ModelCatalog.ArcticEmbedId, ProjectIds = ["alpha", "beta"], Reembed = false };
        var preview = await WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request, Ct));
        Assert.True(preview.ProfileWillBeCreated);
        Assert.Equal(("snowflake-arctic-embed-l-v2.0", 1024), (preview.ProfileId, preview.Dimensions));
        Assert.NotNull(preview.EstimatedSeconds); // measured catalog throughput
        Assert.Equal(preview.PendingChunks * 1024 * sizeof(float), preview.EstimatedVectorBytes);
        Assert.Null(await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingProfileStore>().GetAsync("snowflake-arctic-embed-l-v2.0", Ct)));

        var result = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, request, Ct));
        Assert.True(result.ProfileCreated);
        Assert.Equal("snowflake-arctic-embed-l-v2.0", (await ProjectAsync(env, "beta"))!.EmbeddingProfileId);
        var again = await WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin, request with { ProjectIds = ["gamma"] }, Ct));
        Assert.False(again.ProfileCreated);
        Assert.Single(await AuditAsync(env, "embedding-profile.created"));
    }

    [Fact]
    public async Task Changes_require_an_administrator_and_previews_manage_permission()
    {
        await using var env = await IndexedProjectsAsync();
        var request = new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", ProjectIds = ["alpha"] };
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.ChangeAsync(Maintainer("alpha"), request, Ct)));
        // API keys never change models, even an administrator's.
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.ChangeAsync(TestEnvironment.Admin with { ApiKeyId = "key" }, request, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.PreviewAsync(Maintainer("alpha"),
            new ProjectEmbeddingChangeRequest { ProfileId = "hash-b", AllProjects = true }, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.PreviewAsync(Maintainer("alpha"), request with { ProjectIds = ["beta"] }, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request with { ProjectIds = ["missing"] }, Ct)));
        Assert.Equal(["alpha"], (await WithServiceAsync(env, s => s.PreviewAsync(Maintainer("alpha"), request, Ct))).ProjectIds);

        // Invalid requests: no target, two targets, no projects, projects and all at once.
        await Assert.ThrowsAsync<ValidationException>(() => WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request with { ProfileId = null }, Ct)));
        await Assert.ThrowsAsync<ValidationException>(() => WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request with { UseDefault = true }, Ct)));
        await Assert.ThrowsAsync<ValidationException>(() => WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request with { ProjectIds = [] }, Ct)));
        await Assert.ThrowsAsync<ValidationException>(() => WithServiceAsync(env, s => s.PreviewAsync(TestEnvironment.Admin, request with { AllProjects = true }, Ct)));
        Assert.Null((await ProjectAsync(env, "alpha"))!.EmbeddingProfileId);
        Assert.Empty(await AuditAsync(env, "project.embedding-changed"));
    }

    [Fact]
    public async Task Saving_a_project_audits_its_embedding_profile_change()
    {
        await using var env = await IndexedProjectsAsync();
        await env.WithScopeAsync(async sp =>
        {
            var service = sp.GetRequiredService<ProjectService>();
            var project = (await service.GetAsync(TestEnvironment.Admin, "beta", Ct))!;
            project.EmbeddingProfileId = "hash-b";
            await service.UpdateAsync(TestEnvironment.Admin, project, Ct);
            project.EmbeddingProfileId = "unknown";
            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(TestEnvironment.Admin, project, Ct));
            return 0;
        });
        Assert.Contains(await AuditAsync(env, "project.updated"), a => a.Target == "beta" && a.Details!.Contains("EmbeddingProfile: (default) → hash-b", StringComparison.Ordinal));
    }
}
