// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Web.Components.Shared;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Embedding models → Projects and the embedding model picker: search and model filter, row selection, the change dialog for
/// one or the selected projects, and the "change all projects" flow behind a second confirmation that requires the typed phrase.
/// </summary>
public sealed class ProjectEmbeddingUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly List<ProjectEmbeddingChangeRequest> previews = [];
    private readonly List<ProjectEmbeddingChangeRequest> applied = [];

    public ProjectEmbeddingUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private static readonly IReadOnlyList<EmbeddingModelChoice> Choices =
    [
        new() { Key = "default", Kind = EmbeddingChoiceKind.Default, DisplayName = "Local multilingual (default)", Provider = "onnx", Model = "multilingual-e5-small",
            Dimensions = 384, CatalogModelId = "multilingual-e5-small", Recommendation = "Fast", ChunksPerSecond = 60 },
        new() { Key = "profile:default", Kind = EmbeddingChoiceKind.Profile, ProfileId = "default", DisplayName = "Local multilingual (default)", Provider = "onnx",
            Model = "multilingual-e5-small", Dimensions = 384, IsDefaultProfile = true, CatalogModelId = "multilingual-e5-small", Recommendation = "Fast", ChunksPerSecond = 60 },
        new() { Key = "profile:ollama", Kind = EmbeddingChoiceKind.Profile, ProfileId = "ollama", DisplayName = "Ollama BGE", Provider = "ollama", Model = "bge-m3", Dimensions = 1024 },
        new() { Key = "model:embeddinggemma-300m", Kind = EmbeddingChoiceKind.CatalogModel, ProfileId = "embeddinggemma-300m", CatalogModelId = "embeddinggemma-300m",
            DisplayName = "EmbeddingGemma 300M (4-bit, 768 dimensions)", Provider = "onnx", Model = "embeddinggemma-300m", Dimensions = 768, Installed = true,
            Recommendation = "BestQuality", ChunksPerSecond = 15 },
        new() { Key = "model:bge-m3", Kind = EmbeddingChoiceKind.CatalogModel, ProfileId = "bge-m3", CatalogModelId = "bge-m3", DisplayName = "BGE-M3 (fp32, 1024 dimensions)",
            Provider = "onnx", Model = "bge-m3", Dimensions = 1024, Installed = false, Recommendation = "Large", ChunksPerSecond = 3 },
    ];

    private static ProjectEmbeddingAssignment Row(string id, string name, string? profileId, string profileName, long chunks = 100, long pending = 0) => new()
    {
        ProjectId = id, ProjectName = name, Enabled = true, ProfileId = profileId, EffectiveProfileId = profileId ?? "default", EffectiveProfileName = profileName,
        Provider = profileId == "ollama" ? "ollama" : "onnx", Model = profileId == "ollama" ? "bge-m3" : "multilingual-e5-small", Dimensions = profileId == "ollama" ? 1024 : 384,
        ProfileEnabled = true, Chunks = chunks, PendingChunks = pending, EstimatedSeconds = pending > 0 ? 90 : 0, LastRunStatus = "Succeeded",
        LastIndexedAt = DateTimeOffset.UtcNow.AddHours(-2),
    };

    private static readonly IReadOnlyList<ProjectEmbeddingAssignment> Rows =
    [
        Row("shop", "Shop", null, "Local multilingual (default)"),
        Row("billing", "Billing", null, "Local multilingual (default)", pending: 20),
        Row("legacy", "Legacy docs", "ollama", "Ollama BGE", chunks: 0),
    ];

    private IRenderedComponent<ProjectEmbeddingsPanel> Render(string? search = null, string? filter = null, Func<ProjectEmbeddingChangeRequest, Task<ProjectEmbeddingChangePreview>>? preview = null) =>
        context.Render<ProjectEmbeddingsPanel>(p => p
            .Add(c => c.Rows, Rows).Add(c => c.Choices, Choices).Add(c => c.Search, search).Add(c => c.ModelFilter, filter)
            .Add(c => c.Preview, preview ?? (request =>
            {
                previews.Add(request);
                var ids = request.AllProjects ? request.KeepOwnProfiles ? ["billing", "shop"] : new[] { "billing", "legacy", "shop" } : request.ProjectIds!.ToArray();
                return Task.FromResult(new ProjectEmbeddingChangePreview
                {
                    TargetName = "Ollama BGE", ProfileId = "ollama", ProjectIds = ids, Unchanged = 0, Kept = request.KeepOwnProfiles ? 1 : 0, Chunks = 300,
                    PendingChunks = 250, EstimatedSeconds = 125, EstimatedVectorBytes = 1L << 20,
                });
            }))
            .Add(c => c.Apply, request =>
            {
                applied.Add(request);
                return Task.FromResult(true);
            }));

    private static IReadOnlyList<string?> VisibleProjects(IRenderedComponent<ProjectEmbeddingsPanel> cut) =>
        All(cut, "[data-testid=project-embedding-row] .ci-cell-title").Select(e => (string?)e.TextContent.Trim()).ToList();

    private static void Choose(IRenderedComponent<ProjectEmbeddingsPanel> cut, string dialogTestId, string key) =>
        cut.FindAll($"[data-testid={dialogTestId}] [data-testid=embedding-choice][data-key='{key}'] input").Single().Change(true);

    [Fact]
    public void Search_and_model_filter_narrow_the_table_and_report_the_url_state()
    {
        string? reportedSearch = "unset";
        string? reportedFilter = "unset";
        var cut = context.Render<ProjectEmbeddingsPanel>(p => p
            .Add(c => c.Rows, Rows).Add(c => c.Choices, Choices)
            .Add(c => c.SearchChanged, (string? v) => reportedSearch = v).Add(c => c.ModelFilterChanged, (string? v) => reportedFilter = v)
            .Add(c => c.Preview, _ => Task.FromResult(new ProjectEmbeddingChangePreview { TargetName = "x" })).Add(c => c.Apply, _ => Task.FromResult(true)));
        Assert.Equal(["Billing", "Legacy docs", "Shop"], VisibleProjects(cut).Order());
        Assert.Contains("3 of 3 projects", One(cut, "[data-testid=project-embeddings-count]").TextContent, StringComparison.Ordinal);
        // "Default" is a badge on the projects that follow the default, never a button.
        Assert.Equal(2, All(cut, "[data-testid=project-embedding-default]").Count);
        Assert.All(All(cut, "[data-testid=project-embedding-default]"), b => Assert.Equal("SPAN", b.TagName));

        // Search by model name (case-insensitive).
        cut.FindAll("[data-testid=project-embeddings-search]").Single().Input("OLLAMA");
        Assert.Equal("OLLAMA", reportedSearch);
        Assert.Equal(["Legacy docs"], VisibleProjects(cut));
        cut.FindAll("[data-testid=project-embeddings-search]").Single().Input("");
        Assert.Equal(3, VisibleProjects(cut).Count);

        // Filter: projects that follow the default, then one profile.
        cut.FindAll("select[data-testid=project-embeddings-filter]").Single().Change("default");
        Assert.Equal("default", reportedFilter);
        Assert.Equal(["Billing", "Shop"], VisibleProjects(cut).Order());
        cut.FindAll("select[data-testid=project-embeddings-filter]").Single().Change("profile:ollama");
        Assert.Equal(["Legacy docs"], VisibleProjects(cut));
        cut.FindAll("select[data-testid=project-embeddings-filter]").Single().Change("");
        Assert.Null(reportedFilter);

        // Initial state from the URL; nothing matches.
        var filtered = Render(search: "nothing-matches");
        Assert.Empty(VisibleProjects(filtered));
        Assert.Contains("No project matches the search or filter.", filtered.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Rows_are_selected_individually_or_all_shown_and_changed_together()
    {
        var cut = Render();
        var changeSelected = () => cut.FindAll("[data-testid=project-embeddings-change-selected]").Single();
        Assert.True(changeSelected().HasAttribute("disabled"));

        cut.FindAll("[data-testid=project-embedding-select]")[0].Change(true);
        cut.FindAll("[data-testid=project-embedding-select]")[1].Change(true);
        Assert.False(changeSelected().HasAttribute("disabled"));
        Assert.Contains("Change selected (2)", changeSelected().TextContent, StringComparison.Ordinal);
        Assert.Contains("2 selected", One(cut, "[data-testid=project-embeddings-selected]").TextContent, StringComparison.Ordinal);

        // Select all shown, then search: only the shown selected rows count.
        cut.FindAll("[data-testid=project-embeddings-select-all]").Single().Change(true);
        Assert.Contains("Change selected (3)", changeSelected().TextContent, StringComparison.Ordinal);
        cut.FindAll("[data-testid=project-embeddings-search]").Single().Input("shop");
        Assert.Contains("Change selected (1)", changeSelected().TextContent, StringComparison.Ordinal);
        cut.FindAll("[data-testid=project-embeddings-search]").Single().Input("");

        changeSelected().Click();
        var dialog = One(cut, "[data-testid=project-embedding-dialog]");
        Assert.Contains("Change the embedding model of 3 projects", dialog.TextContent, StringComparison.Ordinal);
        var names = One(cut, "[data-testid=project-embedding-dialog-projects]").TextContent;
        Assert.All(new[] { "Shop", "Billing", "Legacy docs" }, n => Assert.Contains(n, names, StringComparison.Ordinal));
        Choose(cut, "project-embedding-dialog", "profile:ollama");
        cut.WaitForAssertion(() => Assert.Contains("250 chunks need new vectors", One(cut, "[data-testid=project-embedding-estimate]").TextContent, StringComparison.Ordinal));
        cut.FindAll("[data-testid=project-embedding-apply]").Single().Click();
        cut.WaitForAssertion(() => Assert.Single(applied));
        Assert.Equal("ollama", applied[0].ProfileId);
        Assert.Equal(["billing", "legacy", "shop"], applied[0].ProjectIds!.Order());
        Assert.False(applied[0].AllProjects);
        Assert.Null(applied[0].Confirmation);
        // The selection is cleared after a successful change.
        Assert.True(changeSelected().HasAttribute("disabled"));
    }

    [Fact]
    public void One_project_is_changed_from_its_row_with_the_current_model_marked()
    {
        var cut = Render();
        var shop = cut.FindAll("[data-testid=project-embedding-row]").Single(r => r.TextContent.Contains("Shop", StringComparison.Ordinal));
        shop.QuerySelector("[data-testid=project-embedding-change]")!.Click();
        var dialog = One(cut, "[data-testid=project-embedding-dialog]");
        Assert.Contains("Change the embedding model of Shop", dialog.TextContent, StringComparison.Ordinal);
        Assert.Equal("default", One(cut, "[data-testid=project-embedding-dialog] [data-testid=embedding-choice-current]").Closest("[data-testid=embedding-choice]")!.GetAttribute("data-key"));
        // Nothing chosen yet: no preview and no apply.
        Assert.True(cut.FindAll("[data-testid=project-embedding-apply]").Single().HasAttribute("disabled"));
        Assert.Contains("Choose a model", One(cut, "[data-testid=project-embedding-preview]").TextContent, StringComparison.Ordinal);
        // The catalog model that is not installed cannot be chosen.
        Assert.True(One(cut, "[data-testid=project-embedding-dialog] [data-key='model:bge-m3'] input").HasAttribute("disabled"));

        Choose(cut, "project-embedding-dialog", "model:embeddinggemma-300m");
        cut.WaitForAssertion(() => Assert.False(cut.FindAll("[data-testid=project-embedding-apply]").Single().HasAttribute("disabled")));
        Assert.Equal("embeddinggemma-300m", previews.Last().EmbeddingModel);
        Assert.Equal(["shop"], previews.Last().ProjectIds);
        Assert.Contains("1 project changes", One(cut, "[data-testid=project-embedding-affected]").TextContent, StringComparison.Ordinal);
        Assert.Contains("1.0 MB", One(cut, "[data-testid=project-embedding-estimate]").TextContent, StringComparison.Ordinal);
        // Re-embed now is on by default and can be turned off.
        cut.FindAll("[data-testid=project-embedding-reembed]").Single().Change(false);
        cut.FindAll("[data-testid=project-embedding-apply]").Single().Click();
        cut.WaitForAssertion(() => Assert.Single(applied));
        Assert.Equal(("embeddinggemma-300m", false, false), (applied[0].EmbeddingModel, applied[0].Reembed, applied[0].AllProjects));
        Assert.Equal(["shop"], applied[0].ProjectIds);
    }

    [Fact]
    public void Changing_all_projects_needs_the_typed_second_confirmation()
    {
        var cut = Render();
        cut.FindAll("[data-testid=project-embeddings-change-all]").Single().Click();
        Assert.Contains("Change the embedding model of all projects", One(cut, "[data-testid=project-embedding-dialog]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=project-embedding-apply]"));
        Choose(cut, "project-embedding-dialog", "profile:ollama");
        cut.WaitForAssertion(() => Assert.False(cut.FindAll("[data-testid=project-embedding-continue]").Single().HasAttribute("disabled")));
        Assert.True(previews.Last().AllProjects);
        Assert.Null(previews.Last().ProjectIds);

        // "Keep own profiles" previews again with the option.
        cut.FindAll("[data-testid=project-embedding-dialog] fieldset.ci-radio-cards input")[1].Change(true);
        cut.WaitForAssertion(() => Assert.True(previews.Last().KeepOwnProfiles));

        // Second dialog: the button stays disabled until the phrase is typed exactly.
        cut.FindAll("[data-testid=project-embedding-continue]").Single().Click();
        Assert.Empty(All(cut, "[data-testid=project-embedding-dialog] .ci-dialog-body"));
        var summary = One(cut, "[data-testid=project-embedding-confirm-summary]").TextContent;
        Assert.Contains("2 projects switch to Ollama BGE", summary, StringComparison.Ordinal);
        Assert.Contains("250 chunks are re-embedded", summary, StringComparison.Ordinal);
        Assert.Contains("1 project with an own profile keeps it.", One(cut, "[data-testid=project-embedding-confirm-dialog]").TextContent, StringComparison.Ordinal);
        var apply = () => cut.FindAll("[data-testid=project-embedding-confirm-apply]").Single();
        Assert.True(apply().HasAttribute("disabled"));
        foreach (var wrong in new[] { "change all", "CHANGE", "CHANGE ALL!" })
        {
            cut.FindAll("[data-testid=project-embedding-confirm-input]").Single().Input(wrong);
            Assert.True(apply().HasAttribute("disabled"), wrong);
        }
        apply().Click();
        Assert.Empty(applied);

        // Back keeps the choice; cancel closes both dialogs without changing anything.
        cut.FindAll("[data-testid=project-embedding-confirm-dialog] button").Single(b => b.TextContent.Contains("Back", StringComparison.Ordinal)).Click();
        Assert.Equal("true", One(cut, "[data-testid=project-embedding-dialog] [data-key='profile:ollama']").GetAttribute("data-selected"));
        cut.FindAll("[data-testid=project-embedding-dialog] .ci-dialog-foot button").Single(b => b.TextContent.Contains("Cancel", StringComparison.Ordinal)).Click();
        Assert.Empty(All(cut, "[data-testid=project-embedding-dialog] .ci-dialog-body"));
        Assert.Empty(All(cut, "[data-testid=project-embedding-confirm-dialog] .ci-dialog-body"));
        Assert.Empty(applied);

        // Again, with the phrase: the request carries all projects, the option and the confirmation.
        cut.FindAll("[data-testid=project-embeddings-change-all]").Single().Click();
        Choose(cut, "project-embedding-dialog", "profile:ollama");
        cut.WaitForAssertion(() => Assert.False(cut.FindAll("[data-testid=project-embedding-continue]").Single().HasAttribute("disabled")));
        cut.FindAll("[data-testid=project-embedding-continue]").Single().Click();
        cut.FindAll("[data-testid=project-embedding-confirm-input]").Single().Input("CHANGE ALL");
        Assert.False(apply().HasAttribute("disabled"));
        apply().Click();
        cut.WaitForAssertion(() => Assert.Single(applied));
        Assert.Equal((true, false, "CHANGE ALL", "ollama", true), (applied[0].AllProjects, applied[0].KeepOwnProfiles, applied[0].Confirmation, applied[0].ProfileId, applied[0].Reembed));
        Assert.Null(applied[0].ProjectIds);
        Assert.Empty(All(cut, "[data-testid=project-embedding-confirm-dialog] .ci-dialog-body"));
    }

    [Fact]
    public void Preview_errors_are_shown_and_block_the_change()
    {
        var cut = Render(preview: _ => throw new InvalidOperationException("The embedding model 'x' is not installed. Download it first (Administration > Embedding models)."));
        cut.FindAll("[data-testid=project-embeddings-change-all]").Single().Click();
        Choose(cut, "project-embedding-dialog", "profile:ollama");
        cut.WaitForAssertion(() => Assert.Contains("is not installed", One(cut, "[data-testid=project-embedding-preview]").TextContent, StringComparison.Ordinal));
        Assert.True(cut.FindAll("[data-testid=project-embedding-continue]").Single().HasAttribute("disabled"));
    }

    [Fact]
    public void Picker_shows_badges_estimates_and_a_download_hint_for_models_that_are_not_installed()
    {
        string? chosen = null;
        var cut = context.Render<EmbeddingModelPicker>(p => p
            .Add(c => c.Label, "Embedding model").Add(c => c.Choices, Choices).Add(c => c.Value, "default").Add(c => c.CurrentKey, "default")
            .Add(c => c.Pending, new Dictionary<string, long> { ["default"] = 0, ["profile:ollama"] = 1200, ["model:embeddinggemma-300m"] = 600 })
            .Add(c => c.ValueChanged, (string v) => chosen = v));
        // Follow the default and pin it first, then the groups: recommended (installed), installed, not installed.
        var options = All(cut, "[data-testid=embedding-choice]");
        Assert.Equal(["default", "profile:default", "model:embeddinggemma-300m", "profile:ollama", "model:bge-m3"], options.Select(o => o.GetAttribute("data-key")));
        Assert.Equal(["recommended", "installed", "missing"], All(cut, "[data-testid=embedding-group]").Select(g => g.GetAttribute("data-group")));
        var first = options[0];
        Assert.Contains("Follow the system default", first.TextContent, StringComparison.Ordinal);
        Assert.Contains("Changes when the administrator changes the default.", first.TextContent, StringComparison.Ordinal);
        Assert.NotNull(first.QuerySelector("[data-testid=embedding-choice-default]"));
        // The default model, its pending chunks and technical line are shown once for both default cards.
        var model = One(cut, "[data-testid=embedding-default-model]");
        Assert.Contains("Local multilingual (default)", model.TextContent, StringComparison.Ordinal);
        Assert.Contains("All chunks already have vectors of this model.", model.TextContent, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=embedding-default-group] .ci-emb-choice-facts"));
        Assert.Contains(model.Id!, first.QuerySelector("input")!.GetAttribute("aria-describedby")!, StringComparison.Ordinal);
        Assert.Contains("1,200 chunks to embed", options[3].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("≈", options[3].TextContent, StringComparison.Ordinal); // server provider: no measured speed, no estimate
        Assert.Contains("600 chunks to embed", options[2].TextContent, StringComparison.Ordinal);
        Assert.Contains("Creates a profile", options[2].TextContent, StringComparison.Ordinal);
        Assert.Contains("Best quality", options[2].TextContent, StringComparison.Ordinal);

        // Not installed: warning chip and a highlighted download strip with a link to the models page (new tab).
        var missing = options[4];
        Assert.Contains("ci-emb-choice-missing", missing.ClassList);
        Assert.True(missing.QuerySelector("input")!.HasAttribute("disabled"));
        Assert.Equal("warning", missing.QuerySelector("[data-testid=embedding-choice-not-installed]")!.GetAttribute("data-status"));
        var download = missing.QuerySelector("[data-testid=embedding-choice-download]")!;
        Assert.Contains("Download the model first:", download.TextContent, StringComparison.Ordinal);
        var link = download.QuerySelector("a")!;
        Assert.Equal("/admin/models", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Contains("Download", link.TextContent, StringComparison.Ordinal);
        // The download action is not part of the radio's label (its accessible name stays the model).
        Assert.Null(download.Closest("label"));
        // Every option is a native radio of one group; actions are never badges.
        Assert.Single(All(cut, "input[type=radio]").Select(i => i.GetAttribute("name")).Distinct());
        Assert.Empty(All(cut, "button"));

        cut.FindAll("[data-key='profile:ollama'] input").Single().Change(true);
        Assert.Equal("profile:ollama", chosen);

        // Without pending counts the speed on this machine is shown (project creation).
        var creation = context.Render<EmbeddingModelPicker>(p => p.Add(c => c.Label, "Embedding model").Add(c => c.Choices, Choices).Add(c => c.Value, "default"));
        Assert.Contains("≈ 15.0 chunks per second on this machine",
            creation.FindAll("[data-testid=embedding-choice][data-key='model:embeddinggemma-300m']").Single().TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Picker_lists_the_default_model_once_with_follow_and_pin()
    {
        string? chosen = null;
        var cut = context.Render<EmbeddingModelPicker>(p => p
            .Add(c => c.Label, "Embedding model").Add(c => c.Choices, Choices).Add(c => c.Value, "default").Add(c => c.ValueChanged, (string v) => chosen = v));
        // The system default profile is not repeated as a separate card in the groups: it is the "pin" option of the default.
        var group = One(cut, "[data-testid=embedding-default-group]");
        Assert.Equal(["default", "profile:default"], group.QuerySelectorAll("[data-testid=embedding-choice]").Select(o => o.GetAttribute("data-key")));
        Assert.Empty(All(cut, "[data-testid=embedding-group] [data-key='profile:default']"));
        Assert.Single(All(cut, "[data-testid=embedding-choice]"), o => o.TextContent.Contains("Local multilingual (default)", StringComparison.Ordinal)
                                                                       && o.GetAttribute("data-key") != "default");
        var pin = One(cut, "[data-key='profile:default']");
        Assert.Contains("Pin Local multilingual (default)", pin.TextContent, StringComparison.Ordinal);
        Assert.Contains("Stays on this model.", One(cut, "[data-testid=embedding-choice-pin-hint]").TextContent, StringComparison.Ordinal);
        // Both are equal, first-class cards under one group label (no indented, dashed second option).
        Assert.Equal("System default model", group.QuerySelector(".ci-emb-group-title")!.TextContent.Trim());
        Assert.Equal("group", group.GetAttribute("role"));
        Assert.All(group.QuerySelectorAll("[data-testid=embedding-choice]"), card =>
        {
            Assert.Contains("ci-emb-choice-default", card.ClassList);
            Assert.DoesNotContain("ci-emb-choice-pin", card.ClassList);
            Assert.Empty(card.QuerySelectorAll(".ci-emb-choice-facts"));
        });
        Assert.Empty(pin.QuerySelectorAll("[data-testid=embedding-choice-default]"));

        pin.QuerySelector("input")!.Change(true);
        Assert.Equal("profile:default", chosen);

        // A project pinned to the default profile shows the pin as current.
        var pinned = context.Render<EmbeddingModelPicker>(p => p.Add(c => c.Label, "Embedding model").Add(c => c.Choices, Choices)
            .Add(c => c.Value, "profile:default").Add(c => c.CurrentKey, "profile:default"));
        Assert.Equal("profile:default", One(pinned, "[data-testid=embedding-choice-current]").Closest("[data-testid=embedding-choice]")!.GetAttribute("data-key"));
        Assert.Equal("true", One(pinned, "[data-key='profile:default']").GetAttribute("data-selected"));

        // Without an enabled default profile there is nothing to pin; the (disabled) default explains why.
        IReadOnlyList<EmbeddingModelChoice> none =
        [
            new() { Key = "default", Kind = EmbeddingChoiceKind.Default, DisplayName = "", Enabled = false },
            .. Choices.Skip(2),
        ];
        var empty = context.Render<EmbeddingModelPicker>(p => p.Add(c => c.Label, "Embedding model").Add(c => c.Choices, none).Add(c => c.Value, "profile:ollama"));
        Assert.Single(All(empty, "[data-testid=embedding-default-group] [data-testid=embedding-choice]"));
        Assert.Contains("Default (no enabled default profile)", One(empty, "[data-key='default']").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(empty, "[data-key='default'] [data-testid=embedding-choice-download]"));
    }

    [Fact]
    public void Picker_marks_the_gpu_model_and_a_default_whose_model_is_not_installed()
    {
        IReadOnlyList<EmbeddingModelChoice> choices =
        [
            new() { Key = "default", Kind = EmbeddingChoiceKind.Default, DisplayName = "EmbeddingGemma", Provider = "onnx", Model = "embeddinggemma-300m",
                Dimensions = 768, CatalogModelId = "embeddinggemma-300m", Installed = false },
            new() { Key = "profile:gemma", Kind = EmbeddingChoiceKind.Profile, ProfileId = "gemma", DisplayName = "EmbeddingGemma", Provider = "onnx",
                Model = "embeddinggemma-300m", Dimensions = 768, CatalogModelId = "embeddinggemma-300m", IsDefaultProfile = true, Installed = false },
            new() { Key = "model:multilingual-e5-small-fp16", Kind = EmbeddingChoiceKind.CatalogModel, ProfileId = "multilingual-e5-small-fp16",
                CatalogModelId = ModelCatalog.Fp16ModelId, DisplayName = "multilingual-e5-small (fp16, 384 dimensions, GPU)", Provider = "onnx",
                Model = ModelCatalog.Fp16ModelId, Dimensions = 384, Installed = true },
        ];
        var cut = context.Render<EmbeddingModelPicker>(p => p.Add(c => c.Label, "Embedding model").Add(c => c.Choices, choices).Add(c => c.Value, "default"));
        var gpu = One(cut, "[data-key='model:multilingual-e5-small-fp16']");
        Assert.Equal("GPU only", gpu.QuerySelector("[data-testid=embedding-choice-gpu]")!.TextContent.Trim());
        Assert.Single(All(cut, "[data-testid=embedding-choice-gpu]"));
        // The default's model is missing: the warning and the download action are shown once for both default cards.
        var group = One(cut, "[data-testid=embedding-default-group]");
        Assert.Single(group.QuerySelectorAll("[data-testid=embedding-choice-download]"));
        Assert.Empty(group.QuerySelectorAll("[data-testid=embedding-choice] [data-testid=embedding-choice-download]"));
        Assert.Contains("The model is not installed yet", group.TextContent, StringComparison.Ordinal);
        Assert.Single(All(cut, "[data-testid=embedding-choice-not-installed]"));
    }
}
