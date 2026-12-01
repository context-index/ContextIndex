// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Web.Components.Shared.Embeddings;
using Microsoft.AspNetCore.Components;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The pieces of the embedding model search (Administration → Embedding models → Hugging Face): a result card (license, breadth, the
/// tokenizer warning, ONNX exports by precision with estimated sizes, the check button) and the compatibility check list (worst first,
/// localized from code, level and values, with the English text of the service as fallback).
/// </summary>
public sealed class HfEmbeddingUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public HfEmbeddingUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static Dictionary<string, string> Resources(string code) =>
        System.Xml.Linq.XDocument.Load(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources", code == "en" ? "SharedResource.resx" : $"SharedResource.{code}.resx"))
            .Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    private static readonly HfEmbeddingHit MiniLm = new("sentence-transformers/all-MiniLM-L6-v2", 120_000_000, 4_100, "apache-2.0", false, null, "sentence-similarity")
    {
        LibraryName = "sentence-transformers", ModelType = "bert", Parameters = 22_713_216, Languages = ["en"], HasTokenizer = true, SentenceTransformers = true,
        OnnxFiles =
        [
            new("onnx/model.onnx", "fp32", null, true), new("onnx/model_O4.onnx", "fp16", "O4", true), new("onnx/model_qint8_arm64.onnx", "int8", "arm64", true),
            new("onnx/model_qint8_avx512.onnx", "int8", "avx512", true), new("openvino/model.onnx", "fp32", null, false),
        ],
    };

    [Fact]
    public void A_result_card_shows_license_breadth_exports_and_opens_the_check()
    {
        string? checkedRepo = null;
        var cut = context.Render<HfEmbeddingHitCard>(p => p.Add(c => c.Hit, MiniLm).Add(c => c.OnCheck, (string id) => checkedRepo = id));
        Assert.Equal("sentence-transformers/all-MiniLM-L6-v2", One(cut, "[data-testid=hf-emb-hit]").GetAttribute("data-repo"));
        Assert.Contains("Permissive · apache-2.0", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=hf-emb-no-tokenizer]"));
        // Exports grouped by precision (int8 first), with sizes estimated from the parameters; unsupported files are not offered.
        var variants = cut.FindAll("[data-testid=hf-emb-variant]").Select(v => v.TextContent.Trim()).ToList();
        Assert.Equal(3, variants.Count);
        Assert.StartsWith("int8 ×2 · ≈ ", variants[0], StringComparison.Ordinal);
        Assert.StartsWith("fp32 · ≈ ", variants[1], StringComparison.Ordinal);
        Assert.StartsWith("fp16 · ≈ ", variants[2], StringComparison.Ordinal);
        One(cut, "[data-testid=hf-emb-check-button]").Click();
        Assert.Equal(MiniLm.Id, checkedRepo);

        cut.Render(p => p.Add(c => c.Hit, MiniLm with { License = "cc-by-nc-4.0", HasTokenizer = false, Gated = true }).Add(c => c.Installed, true));
        Assert.Contains("License: cc-by-nc-4.0", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("No tokenizer.json", One(cut, "[data-testid=hf-emb-no-tokenizer]").TextContent.Trim());
        Assert.Equal("Installed", One(cut, "[data-testid=hf-emb-installed]").TextContent.Trim());
        Assert.Contains("Gated", cut.Markup, StringComparison.Ordinal);
    }

    private static HfCompatibility Compatibility(params HfCheck[] checks) =>
        new() { Repository = "acme/x", Commit = new string('1', 40), Path = "onnx/model.onnx", Precision = "fp32", Checks = checks };

    [Fact]
    public void Format_failures_prefill_the_selected_file_and_all_blocking_codes()
    {
        var check = Compatibility(new("outputs", HfCheckLevel.Blocked, ["logits"], "outputs"), new("disk", HfCheckLevel.Blocked, ["10 GB", "2 GB"], "disk"));
        var cut = context.Render<HfEmbeddingChecks>(p => p.Add(c => c.Check, check));
        var link = new Uri(One(cut, "a").GetAttribute("href")!);
        Assert.Equal("https://github.com/context-index/ContextIndex/issues/new", link.GetLeftPart(UriPartial.Path));
        var fields = System.Web.HttpUtility.ParseQueryString(link.Query);
        Assert.Equal("model-support.yml", fields["template"]);
        Assert.Equal(check.Repository, fields["repository"]);
        Assert.Equal(check.Commit, fields["revision"]);
        Assert.Equal(check.Path, fields["file"]);
        Assert.Equal("outputs, disk", fields["checks"]);
        foreach (var code in new[] { "size", "disk", "memory", "access", "checksum" })
        {
            cut.Render(p => p.Add(c => c.Check, Compatibility(new HfCheck(code, HfCheckLevel.Blocked, ["10 GB", "2 GB"], code))));
            Assert.Empty(cut.FindAll("a"));
        }
    }

    [Fact]
    public void An_unusable_result_in_Arabic_explains_the_reason_and_links_to_the_configured_contact()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var hit = MiniLm with { OnnxFiles = [], Revision = new string('b', 40) };
        var cut = context.Render<HfEmbeddingHitCard>(p => p.Add(c => c.Hit, hit).Add(c => c.SupportTarget, "https://example.org/contact"));
        var reason = One(cut, "[data-ui-id$='unusable-reason']");
        Assert.Equal(Resources("ar")["HfEmbNoExport"], reason.TextContent.Trim());
        var link = One(cut, "[data-ui-id$='support-request']");
        Assert.Equal(Resources("ar")["HfEmbRequestSupport"], link.TextContent.Trim());
        Assert.StartsWith("https://example.org/contact?", link.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=hf-emb-check-button]"));
    }

    [Fact]
    public void The_search_start_offers_suggestions_that_search_and_the_most_downloaded()
    {
        string? picked = null;
        var popular = false;
        var cut = context.Render<ContextIndex.Web.Components.Shared.HfSearchStart>(p => p
            .Add(c => c.Title, "Search Hugging Face for embedding models").Add(c => c.Suggestions, ["bge-small", "all-MiniLM"])
            .Add(c => c.OnPick, (string s) => picked = s).Add(c => c.OnPopular, () => popular = true)
            .Add(c => c.UiId, "admin.models.models-tab.huggingface.search-dialog.start").Add(c => c.TestId, "hf-emb-start"));
        Assert.Equal("admin.models.models-tab.huggingface.search-dialog.start", One(cut, "[data-testid=hf-emb-start]").GetAttribute("data-ui-id"));
        Assert.Contains("Suggested searches", cut.Markup, StringComparison.Ordinal);
        var suggestions = cut.FindAll("[data-testid=hf-emb-start-suggestion]");
        Assert.Equal(["bge-small", "all-MiniLM"], suggestions.Select(b => b.GetAttribute("data-ui-key")));
        Assert.All(suggestions, b => Assert.Equal("admin.models.models-tab.huggingface.search-dialog.start.suggestion", b.GetAttribute("data-ui-id")));
        suggestions[1].Click();
        Assert.Equal("all-MiniLM", picked);
        One(cut, "[data-testid=hf-emb-start-popular]").Click();
        Assert.True(popular);
        // While a search runs the buttons wait; without a "most downloaded" handler there is no such button.
        cut.Render(p => p.Add(c => c.Busy, true).Add(c => c.OnPopular, default(EventCallback)));
        Assert.All(cut.FindAll("[data-testid=hf-emb-start-suggestion]"), b => Assert.True(b.HasAttribute("disabled")));
        Assert.Empty(cut.FindAll("[data-testid=hf-emb-start-popular]"));
    }

    [Fact]
    public void A_light_dismiss_dialog_is_marked_for_the_click_outside_and_never_when_it_is_not_dismissible()
    {
        var cut = context.Render<ContextIndex.Web.Components.UI.Dialog>(p => p.Add(c => c.Title, "Find").Add(c => c.Open, true).Add(c => c.LightDismiss, true));
        Assert.Equal("true", cut.Find("dialog").GetAttribute("data-ci-light-dismiss"));
        cut.Render(p => p.Add(c => c.Dismissible, false));
        Assert.Null(cut.Find("dialog").GetAttribute("data-ci-light-dismiss"));
        var plain = context.Render<ContextIndex.Web.Components.UI.Dialog>(p => p.Add(c => c.Title, "Confirm").Add(c => c.Open, true));
        Assert.Null(plain.Find("dialog").GetAttribute("data-ci-light-dismiss"));
    }

    [Fact]
    public void Checks_are_listed_worst_first_with_their_values()
    {
        var check = Compatibility(
            new HfCheck("inputs", HfCheckLevel.Ok, ["input_ids, attention_mask"], "Inputs: input_ids, attention_mask."),
            new HfCheck("normalize", HfCheckLevel.Info, [], "ContextIndex L2-normalizes every vector."),
            new HfCheck("tokenizer", HfCheckLevel.Blocked, ["WordLevel", "BPE, Unigram, WordPiece"], "Tokenizer WordLevel is not supported."),
            new HfCheck("dimensions", HfCheckLevel.Unknown, [], "The vector size is not declared."),
            new HfCheck("max-tokens", HfCheckLevel.Warning, [], "The maximum input length is not declared."));
        var cut = context.Render<HfEmbeddingChecks>(p => p.Add(c => c.Check, check));
        var items = cut.FindAll("[data-testid=hf-emb-check]");
        Assert.Equal(["Blocked", "Unknown", "Warning", "Ok", "Info"], items.Select(i => i.GetAttribute("data-level")));
        Assert.Equal("Blocks the download:", items[0].QuerySelector(".visually-hidden")!.TextContent.Trim());
        Assert.Equal("Tokenizer WordLevel is not supported (supported: BPE, Unigram, WordPiece).", items[0].QuerySelector(".ci-hfe-check-text")!.TextContent.Trim());
        Assert.Equal("Inputs: input_ids, attention_mask.", items[3].QuerySelector(".ci-hfe-check-text")!.TextContent.Trim());
        Assert.Contains("is-blocked", items[0].ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_check_the_rules_can_produce_has_a_text_in_every_language()
    {
        // Every code and level combination of the rules, collected from evaluations that reach each branch.
        var produced = HfCheckCatalog.All();
        Assert.True(produced.Count >= 50, $"only {produced.Count} checks");
        foreach (var code in new[] { "en", "de", "fr", "it", "es", "pt", "el", "tr", "ar" })
        {
            var resources = Resources(code);
            var missing = produced.Where(c => !resources.ContainsKey(HfEmbeddingChecks.ResourceKey(c))).Select(HfEmbeddingChecks.ResourceKey).Distinct().ToList();
            // English has every text; in another language a missing one is pending (the English text is shown).
            if (code == "en") Assert.True(missing.Count == 0, $"{code}: missing {string.Join(", ", missing)}");
            else PendingTranslations.Report($"{code}: Hugging Face check texts", missing);
        }
    }

    [Fact]
    public void Checks_are_shown_in_the_ui_language_and_fall_back_to_the_english_service_text()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var check = Compatibility(
            new HfCheck("memory", HfCheckLevel.Ok, ["1.2 GB", "16 GB"], "About 1.2 GB of memory needed while embedding (16 GB available)."),
            new HfCheck("not-a-known-code", HfCheckLevel.Warning, [], "Some new rule the UI does not know yet."));
        var cut = context.Render<HfEmbeddingChecks>(p => p.Add(c => c.Check, check));
        Assert.Contains("Etwa 1.2 GB Arbeitsspeicher beim Embedding nötig (16 GB verfügbar).", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Some new rule the UI does not know yet.", cut.Markup, StringComparison.Ordinal);
    }
}

/// <summary>Runs the compatibility rules through their branches and collects every check they produce.</summary>
internal static class HfCheckCatalog
{
    public static IReadOnlyList<HfCheck> All()
    {
        var machine = new HfMachine(16L << 30, 100L << 30, System.Runtime.InteropServices.Architecture.X64, true, false, false, 40L << 30);
        HfEmbeddingRepository Repo(string tokenizer = "WordPiece", string? source = "tokenizer.json", IReadOnlyList<string>? pooling = null,
            IReadOnlyList<string>? modules = null, bool dims = true, string? prefixSource = "config_sentence_transformers.json", string license = "mit") =>
            new("acme/m", new string('1', 40), license, null, true)
            {
                Tokenizer = new HfRepoFile("tokenizer.json", 1000, null, new string('9', 40)), TokenizerType = tokenizer, TokenizerTypeSource = source,
                PoolingModes = pooling ?? ["mean"], Modules = modules ?? ["Transformer", "Pooling"], Dimensions = dims ? 384 : null, DimensionsSource = "config.json",
                MaxSequenceLength = dims ? 512 : null, MaxSequenceLengthSource = "config.json", QueryPrefix = "q: ", PassagePrefix = "p: ", PrefixSource = prefixSource,
            };
        HfOnnxVariant Variant(string path, string? sha = "a", long size = 1000) =>
            new(path, HfEmbeddingNames.Precision(path).Precision, HfEmbeddingNames.Precision(path).Optimization, size, sha is null ? null : new string('a', 64), null, []);
        OnnxModelInfo Onnx(string[]? inputs = null, string[]? outputs = null, long opset = 14, string? domain = null, long ir = 8, bool complete = true, string[]? external = null)
        {
            var opsets = new Dictionary<string, long> { [""] = opset };
            if (domain is not null) opsets[domain] = 1;
            return new OnnxModelInfo
            {
                IrVersion = ir, Opsets = opsets, Complete = complete, ExternalDataFiles = external ?? [],
                Inputs = (inputs ?? ["input_ids", "attention_mask"]).Select(n => new OnnxValueInfo(n, 7, [])).ToList(),
                Outputs = (outputs ?? ["last_hidden_state"]).Select(n => new OnnxValueInfo(n, 1, [])).ToList(),
            };
        }
        var results = new List<HfCompatibility>
        {
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model.onnx"), Onnx(), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo() with { HasAccess = false }, Variant("onnx/model.onnx") with { Problem = "not-model-file" }, null, machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model.onnx") with { Problem = "invalid-name" }, Onnx(inputs: ["input_ids", "pixel_values"]), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model.onnx", sha: null) with { Problem = "no-checksum" }, Onnx(inputs: ["attention_mask"], outputs: ["logits"]), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model.onnx") with { GitSha1 = new string('b', 40) }, Onnx(opset: 30, external: ["w.bin"]), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model.onnx"), Onnx(domain: "ai.onnx.contrib", inputs: ["input_ids", "weight.1"], ir: 3, complete: false), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(tokenizer: "WordLevel", pooling: ["max"], modules: ["Transformer", "Pooling", "Normalize"], prefixSource: null),
                Variant("onnx/model_fp16.onnx"), Onnx(), machine with { AvailableMemoryBytes = 1 }, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(source: "tokenizer_config.json", pooling: ["cls"], dims: false, prefixSource: "family", license: "cc-by-nc-4.0"),
                Variant("onnx/model_O4.onnx"), Onnx(), machine with { FreeDiskBytes = 1, MaxDownloadBytes = 1 }, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(modules: ["Transformer", "Pooling", "Dense"]), Variant("onnx/model_qint8_arm64.onnx"), Onnx(), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(modules: ["Transformer", "Pooling", "Dense"]), Variant("onnx/model_qint8_avx512_vnni.onnx"), null, machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(modules: ["Transformer", "Pooling", "Dense"]), Variant("onnx/model_quint8_avx2.onnx"),
                Onnx(outputs: ["sentence_embedding"]), machine with { Avx2 = false, AvailableMemoryBytes = 1L << 30 }, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(tokenizer: null!, pooling: [], modules: []) with { TokenizerType = null }, Variant("onnx/model_quantized.onnx"), null, machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(pooling: ["lasttoken"]) with { Tokenizer = null }, Variant("onnx/model_q4.onnx"), Onnx(), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo(), Variant("onnx/model_weird.onnx"), Onnx(), machine, 4),
            HfEmbeddingCompatibility.Evaluate(Repo() with { License = null, BaseModel = "acme/base", BaseModelLicense = "mit" }, Variant("onnx/model.onnx"), Onnx(), machine, 4),
        };
        return results.SelectMany(r => r.Checks).DistinctBy(c => (c.Code, c.Level)).ToList();
    }
}
