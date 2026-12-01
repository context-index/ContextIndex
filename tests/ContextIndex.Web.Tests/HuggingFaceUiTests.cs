// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.AspNetCore.Components;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The "Find a model on Hugging Face" dialog's pieces: a result card with its one-click download (the license flow), the state of a repository
/// without a runnable GGUF file, long file names that wrap inside the card, and the details pane with its loading, error and license states.
/// </summary>
public sealed class HuggingFaceUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public HuggingFaceUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static readonly HfRepositoryHit Qwen = new("e2e/Qwen3-4B-GGUF", 512_000, 321, "apache-2.0", false, null, "text-generation")
    {
        Parameters = 4_022_468_096, Architecture = "qwen3", ContextLength = 40960, Chat = true,
        Variants = [new("Qwen3-4B-Q4_K_M.gguf", "Q4_K_M", true), new("Qwen3-4B-Q8_0.gguf", "Q8_0", true)],
    };

    private const string LongName = "Qwen3.8-27B-Uncensored-HauhauCS-Aggressive-FastMTP-32K-without-a-quantization-in-its-name.gguf";

    private IRenderedComponent<HfHitCard> Card(HfRepositoryHit hit, Action<ComponentParameterCollectionBuilder<HfHitCard>>? more = null) =>
        context.Render<HfHitCard>(p =>
        {
            p.Add(c => c.Hit, hit).Add(c => c.SelectId, "sel").Add(c => c.Variant, hit.Variants.FirstOrDefault(v => v.Supported))
             .Add(c => c.FileBytes, 2_464_011_709L).Add(c => c.MemoryBytes, 3_300_000_000L);
            more?.Invoke(p);
        });

    [Fact]
    public void A_result_card_downloads_its_recommended_file_through_the_license_flow()
    {
        ChatModelDownloadRequest? requested = null;
        bool? selected = null;
        var cut = Card(Qwen, p => p.Add(c => c.OnDownload, (ChatModelDownloadRequest r) => requested = r).Add(c => c.OnSelect, (bool focus) => selected = focus));
        var download = One(cut, "[data-testid=ai-hf-download]");
        Assert.Equal("Download Q4_K_M · ≈ 2.3 GB", download.TextContent.Trim());
        Assert.False(download.HasAttribute("disabled"));
        download.Click();
        Assert.Equal("e2e/Qwen3-4B-GGUF", requested!.Repository);
        Assert.Equal("Qwen3-4B-Q4_K_M.gguf", requested.FileName);
        // The revision is resolved to a commit by the license step (Revision null = main).
        Assert.Null(requested.Revision);
        // Reasoning is recognized from the name; the details open next to the list (and take the focus).
        Assert.Equal("switchable", One(cut, "[data-testid=model-capability]").GetAttribute("data-capability"));
        One(cut, "[data-testid=ai-hf-details]").Click();
        Assert.True(selected);
        One(cut, "[data-testid=ai-hf-select]").Click();
        Assert.False(selected);
        Assert.NotNull(One(cut, "[data-testid=ai-hf-select]").GetAttribute("data-ci-roving-item"));

        // Once the repository's files are known the real size replaces the estimate.
        cut.Render(p => p.Add(c => c.FileBytes, 2_497_280_256L).Add(c => c.FileBytesExact, true).Add(c => c.Selected, true));
        Assert.Equal("Download Q4_K_M · 2.3 GB", One(cut, "[data-testid=ai-hf-download]").TextContent.Trim());
        Assert.Contains("(from the repository)", One(cut, "[data-testid=ai-hf-estimate]").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", One(cut, "[data-testid=ai-hf-select]").GetAttribute("aria-pressed"));

        // While a file of the repository downloads, its progress is on the card and the button waits.
        cut.Render(p => p.Add(c => c.Download, new ChatDownloadProgress
        {
            ModelId = "qwen3-4b-gguf-qwen3-4b-q4-k-m", DisplayName = "Qwen3-4B-Q4_K_M", State = ChatDownloadStates.Downloading, BytesReceived = 50, TotalBytes = 100,
            Repository = "e2e/Qwen3-4B-GGUF",
        }));
        Assert.NotNull(One(cut, "[data-testid=ai-download-progress]"));
        Assert.True(One(cut, "[data-testid=ai-hf-download]").HasAttribute("disabled"));
        cut.Render(p => p.Add(c => c.Download, (ChatDownloadProgress?)null).Add(c => c.Installed, true));
        Assert.Equal("Installed", One(cut, "[data-testid=ai-hf-installed]").TextContent.Trim());
    }

    [Fact]
    public void The_recommended_file_never_prefers_a_file_of_unknown_size_on_a_machine_with_too_little_memory()
    {
        // A 27B repository: IQ2_M is estimated at about 9 GB, the unquantized export has no quantization in its name (size unknown),
        // the MTP helper is not runnable.
        HfFileVariant iq2 = new("M-IQ2_M.gguf", "IQ2_M", true), export = new("M-original-export.gguf", null, true), helper = new("M-FastMTP.gguf", null, false);
        HfFileVariant[] variants = [helper, iq2, export];
        long? Bytes(HfFileVariant v) => v == iq2 ? 9_100_000_000L : null;
        static long Memory(long bytes) => bytes + 1_000_000_000L;
        foreach (var available in new long?[] { null, 64_000_000_000L, 8_000_000_000L, 1_000_000_000L })
            Assert.Equal(iq2, HfHitCard.Recommend(variants, Bytes, Memory, available, "Q4_K_M"));

        // The wanted quantization when it fits; else the smallest that fits; else the smallest of known size.
        HfFileVariant q4 = new("Q4_K_M.gguf", "Q4_K_M", true), q8 = new("Q8_0.gguf", "Q8_0", true), q2 = new("Q2_K.gguf", "Q2_K", true);
        long? Sizes(HfFileVariant v) => v == q8 ? 8_000L : v == q4 ? 4_000L : v == q2 ? 2_000L : null;
        Assert.Equal(q4, HfHitCard.Recommend([q8, q2, q4], Sizes, b => b, 5_000L, "Q4_K_M"));
        Assert.Equal(q8, HfHitCard.Recommend([q8, q2, q4], Sizes, b => b, null, "Q8_0"));
        Assert.Equal(q2, HfHitCard.Recommend([q8, q2, q4], Sizes, b => b, 3_000L, "Q4_K_M"));
        Assert.Equal(q2, HfHitCard.Recommend([q8, q2, q4], Sizes, b => b, 1_000L, "Q4_K_M"));
        // No size known at all (no parameter count): the wanted quantization, else the first runnable file.
        Assert.Equal(q4, HfHitCard.Recommend([q8, q4], _ => null, b => b, 1_000L, "Q4_K_M"));
        Assert.Equal(export, HfHitCard.Recommend([helper, export], _ => null, b => b, null, "Q4_K_M"));
        Assert.Null(HfHitCard.Recommend([helper], _ => null, b => b, null, "Q4_K_M"));
    }

    [Fact]
    public void A_repository_without_a_runnable_GGUF_file_says_so_and_offers_its_GGUF_version()
    {
        string? searched = null;
        var original = new HfRepositoryHit("Qwen/Qwen3-8B", 1, 1, "apache-2.0", false, null, "text-generation") { Variants = [new("Qwen3-8B-00001-of-00002.gguf", null, false)] };
        var cut = context.Render<HfHitCard>(p => p.Add(c => c.Hit, original).Add(c => c.SelectId, "sel").Add(c => c.OnSearch, (string q) => searched = q));
        var download = One(cut, "[data-testid=ai-hf-download]");
        Assert.True(download.HasAttribute("disabled"));
        var reason = One(cut, "[data-testid=ai-hf-no-gguf]");
        Assert.Equal("No GGUF file — this repository can't run locally.", reason.TextContent.Trim());
        Assert.Equal(reason.Id, download.GetAttribute("aria-describedby"));
        One(cut, "[data-testid=ai-hf-search-gguf]").Click();
        Assert.Equal("Qwen3-8B GGUF", searched);
    }

    [Fact]
    public void Long_file_names_wrap_inside_the_card_with_the_full_name_as_tooltip()
    {
        var hit = Qwen with { Variants = [new(LongName, null, true)] };
        var cut = Card(hit);
        var badge = One(cut, "[data-testid=ai-hf-variant]");
        Assert.Equal(LongName, badge.TextContent.Trim());
        Assert.Equal(LongName, badge.GetAttribute("title"));
        Assert.Contains("ci-hf-variant", badge.ClassList);
        // The card's stylesheet lets names wrap (never nowrap past the edge) and every flex child shrink.
        var css = File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Shared", "Chat", "HfHitCard.razor.css"));
        Assert.Contains(".ci-hf-variants ::deep .ci-hf-variant { max-width: 100%; white-space: normal; overflow-wrap: anywhere;", css, StringComparison.Ordinal);
        Assert.Contains(".ci-hf-hit-name { display: block;", css, StringComparison.Ordinal);
        Assert.Contains("overflow-wrap: anywhere", css, StringComparison.Ordinal);
        // The download button names the file in its tooltip, and its label is shortened with an ellipsis when it does not fit.
        Assert.Equal(LongName, One(cut, "[data-testid=ai-hf-download]").GetAttribute("title"));
        Assert.Contains("text-overflow: ellipsis", css, StringComparison.Ordinal);
    }

    [Fact]
    public void The_details_pane_shows_loading_errors_with_retry_the_files_and_the_license_step()
    {
        var retried = 0;
        ChatModelDownloadRequest? requested = null;
        var cut = context.Render<HfDetailsPane>(p => p.Add(d => d.Hit, Qwen).Add(d => d.HeadingId, "pane-title").Add(d => d.Loading, true)
            .Add(d => d.OnRetry, () => retried++).Add(d => d.OnDownload, (ChatModelDownloadRequest r) => requested = r));
        Assert.Equal("loading", One(cut, "[data-testid=ai-hf-details-pane]").GetAttribute("data-state"));
        Assert.Contains("Loading the repository", One(cut, "[data-testid=ai-hf-details-loading]").TextContent, StringComparison.Ordinal);
        Assert.Equal("e2e/Qwen3-4B-GGUF", One(cut, "#pane-title").TextContent.Trim());

        // A failure is never silent: the reason and Retry.
        cut.Render(p => p.Add(d => d.Loading, false).Add(d => d.Error, "Hugging Face could not be reached: timeout"));
        var error = One(cut, "[data-testid=ai-hf-details-error]");
        Assert.Contains("The repository details could not be loaded: Hugging Face could not be reached: timeout", error.TextContent, StringComparison.Ordinal);
        One(cut, "[data-testid=ai-hf-details-retry]").Click();
        Assert.Equal(1, retried);

        // Loaded: every GGUF file with its own Download (pinned to the commit); helper files say why they are not offered.
        var repository = new HfRepository("e2e/Qwen3-4B-GGUF", "0123456789abcdef0123456789abcdef01234567", "apache-2.0", null,
        [
            new HfModelFile("Qwen3-4B-Q4_K_M.gguf", 2_497_280_256, new string('a', 64), "Q4_K_M", true, null),
            new HfModelFile(LongName, 903_453_952, new string('b', 64), null, false, ContextIndex.Core.Text.ServiceMessages.ChatDownloadAuxiliaryUnsupported),
        ], true) { Parameters = 4_022_468_096, ModelCard = "# Qwen3\n\nA **compact** model. <script>alert(1)</script>" };
        cut.Render(p => p.Add(d => d.Error, (string?)null).Add(d => d.Repository, repository));
        Assert.Equal("loaded", One(cut, "[data-testid=ai-hf-details-pane]").GetAttribute("data-state"));
        var files = All(cut, "[data-testid=ai-hf-file]");
        Assert.Equal(2, files.Count);
        Assert.Equal("true", files[0].GetAttribute("data-supported"));
        Assert.Contains("helpers of a model", files[1].TextContent, StringComparison.Ordinal);
        Assert.Equal(LongName, files[1].QuerySelector(".ci-hf-file-name")!.GetAttribute("title"));
        One(cut, "[data-testid=ai-hf-file-download]").Click();
        Assert.Equal(("e2e/Qwen3-4B-GGUF", "Qwen3-4B-Q4_K_M.gguf", "0123456789abcdef0123456789abcdef01234567"), (requested!.Repository, requested.FileName, requested.Revision));
        Assert.Empty(All(cut, "script"));

        // The license step replaces the details in the same pane.
        RenderFragment step = b => { b.OpenElement(0, "div"); b.AddAttribute(1, "data-testid", "ai-license-step"); b.CloseElement(); };
        cut.Render(p => p.Add(d => d.LicenseStep, step));
        Assert.Equal("license", One(cut, "[data-testid=ai-hf-details-pane]").GetAttribute("data-state"));
        Assert.NotNull(One(cut, "[data-testid=ai-license-step]"));
        Assert.Empty(All(cut, "[data-testid=ai-hf-file]"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
