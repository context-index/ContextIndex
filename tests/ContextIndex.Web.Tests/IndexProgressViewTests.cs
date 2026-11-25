using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The live progress of a run: every stage bar is filled with done / real total and says its percent, a stage whose rate is still being
/// measured says it is estimating (instead of a misleading time), and the batches prepared for the model say what they hold and where they
/// wait (in every language, plural forms included).
/// </summary>
public sealed class IndexProgressViewTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public IndexProgressViewTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static IndexProgress Progress(double? embedEta, int queued = 4) => new()
    {
        RunId = Guid.NewGuid(), ProjectId = "dotnet-runtime", Phase = IndexPhases.Embedding, FilesProcessed = 37_000, FilesTotal = 37_000,
        EmbeddingsDone = 25_183, EmbeddingsTotal = 490_540, OverallPercent = 12.4, EtaSeconds = embedEta,
        Stages =
        [
            new IndexStageProgress(IndexStages.Parse, IndexStageStates.Done, 37_000, 37_000, null, null, 0, "files") { ElapsedSeconds = 900 },
            new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 25_183, 490_540, 19.2, embedEta, queued, "texts")
            {
                QueuedItems = queued * 192, QueueDevice = EmbeddingDeviceKinds.Gpu, ElapsedSeconds = 1_320,
            },
        ],
    };

    [Fact]
    public void Each_stage_bar_is_done_of_the_real_total_with_its_percent_the_eta_and_the_prepared_batches()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(24_237)).Add(c => c.ShowProject, false).Add(c => c.Detailed, true));
        var bar = cut.Find("[data-testid='stage-bar-embed']");
        Assert.Equal("5", bar.GetAttribute("aria-valuenow"));
        Assert.Contains("25,183 / 490,540 (5.1 %)", bar.GetAttribute("aria-valuetext"), StringComparison.Ordinal);
        Assert.Equal("5.1 %", cut.Find("[data-testid='stage-percent-embed']").TextContent);
        Assert.Equal("100 %", cut.Find("[data-testid='stage-percent-parse']").TextContent);
        Assert.Equal("about 6h 43m left", cut.Find("[data-testid='stage-eta-embed']").TextContent.Replace(' ', ' '));
        Assert.Equal("4 batches (≈ 768 texts) ready for the GPU", cut.Find("[data-testid='stage-queue-embed']").TextContent);
        Assert.Equal("12", cut.Find("[data-testid='overall-progress-bar']").GetAttribute("aria-valuenow"));
        Assert.DoesNotContain("queued", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stage_without_a_stable_rate_says_it_is_estimating()
    {
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(null, queued: 1)).Add(c => c.ShowProject, false));
        Assert.Equal("estimating time left…", cut.Find("[data-testid='stage-eta-embed']").TextContent);
        Assert.Equal("estimating time left…", cut.Find("[data-testid='overall-eta']").TextContent);
        Assert.Equal("1 batch (≈ 192 texts) ready for the GPU", cut.Find("[data-testid='stage-queue-embed']").TextContent);
    }

    [Theory]
    [InlineData("ar", 1, "دفعة واحدة جاهزة للمعالجة على GPU")]
    [InlineData("ar", 2, "دفعتان جاهزتان للمعالجة على GPU")]
    [InlineData("ar", 4, "4 دفعات جاهزة للمعالجة على GPU")]
    [InlineData("de", 4, "4 Stapel (≈ 768 Texte) bereit für die GPU")]
    [InlineData("fr", 1, "1 lot prêt pour le GPU")]
    [InlineData("pt", 4, "4 lotes prontos para a GPU")]
    public void The_prepared_batches_are_said_in_every_language(string language, int batches, string expected)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<IndexProgressView>(p => p.Add(c => c.Progress, Progress(24_237, batches)).Add(c => c.ShowProject, false));
        Assert.Contains(expected, cut.Find("[data-testid='stage-queue-embed']").TextContent, StringComparison.Ordinal);
    }
}
