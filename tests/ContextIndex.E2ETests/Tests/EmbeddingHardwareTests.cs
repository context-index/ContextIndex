using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>DXGI "lists" the two test GPUs of <see cref="TwoGpuProbe"/> in the other order (the NVIDIA GPU is DirectML adapter 0) with DirectML available.</summary>
public sealed class TwoGpuEmbeddingDetector : IEmbeddingGpuDetector
{
    public string? Unsupported { get; set; }

    public string? GpuUnsupported() => Unsupported;

    public IReadOnlyList<DxgiAdapter> Adapters() =>
    [
        new(0, "NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, 0x2c58, "0x00000000_0x0000b222", 16L << 30, 16L << 30, false),
        new(1, "AMD Radeon(TM) 890M Graphics", 0x1002, 0x150e, "0x00000000_0x0000a111", 512L << 20, 16L << 30, false),
    ];
}

/// <summary>The default (ONNX) embedding profile on a machine with the two test GPUs and DirectML.</summary>
public sealed class EmbeddingHardwareServerFixture : ServerFixture
{
    public TwoGpuEmbeddingDetector Detector { get; } = new();

    public EmbeddingHardwareStore Store => Server.Services.GetRequiredService<EmbeddingHardwareStore>();

    protected override AppServerOptions Options => new()
    {
        HashEmbeddings = false,
        Settings = new Dictionary<string, string?> { ["ContextIndex:Models:DownloadBaseUrl"] = "http://127.0.0.1:9" },
        ConfigureServices = services =>
        {
            services.AddSingleton<IGpuProbe, TwoGpuProbe>();
            services.AddSingleton<IEmbeddingGpuDetector>(Detector);
        },
    };
}

/// <summary>
/// Administration › Embedding models › Hardware in the browser: the GPUs in DirectML order with their chat device, the default and a profile's
/// own choice (gated options, saved, audited, kept after a reload, the plan follows), why no GPU can be used in a build without DirectML, and
/// where a catalog model can run before its download. Screenshots when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class EmbeddingHardwareTests(EmbeddingHardwareServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<EmbeddingHardwareServerFixture>(fixture, playwright), IClassFixture<EmbeddingHardwareServerFixture>
{
    private static readonly string? Shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
    private const string Amd = "gpu:pci:0000:c5:00.0";
    private const string Nvidia = "gpu:uuid:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private ILocator Row(string profile) => Page.GetByTestId("embedding-hardware-profiles").Locator("tbody tr")
        .Filter(new() { Has = Page.Locator($"[data-profile='{profile}']") });

    private async Task ShootAsync(string name, ILocator locator)
    {
        if (string.IsNullOrEmpty(Shots)) return;
        Directory.CreateDirectory(Shots);
        await locator.ScrollIntoViewIfNeededAsync();
        await locator.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(Shots, name + ".png") });
    }

    [Fact]
    public async Task The_default_and_a_profiles_hardware_are_chosen_from_options_that_can_work_and_kept()
    {
        await GotoAsync("/admin/models?tab=hardware");
        var gpus = Page.GetByTestId("embedding-gpu");
        await Expect(gpus).ToHaveCountAsync(2, new() { Timeout = 20_000 });
        await Expect(gpus.First).ToContainTextAsync("DirectML adapter 0 · chat device 0 (Vulkan)");
        await Expect(gpus.Nth(1)).ToContainTextAsync("DirectML adapter 1 · chat device 1 (Vulkan)");
        await Expect(Page.GetByTestId("embedding-hardware-unavailable")).ToHaveCountAsync(0);

        var defaults = Page.GetByTestId("embedding-default-device").Locator("select");
        await Expect(defaults.Locator("option").First).ToHaveTextAsync("Automatic (now RTX 5080)");
        await defaults.SelectOptionAsync(Amd);
        await EventuallyAsync(async () => (await Fixture.Store.GetAsync()).Default, value => value == Amd, "the default GPU is saved");

        // The default profile (int8 model): every option works; the integrated GPU is marked as usually slower.
        var row = Row(ModelCatalog.DefaultProfileId);
        var own = row.GetByTestId("embedding-profile-device").Locator("select");
        await Expect(own.Locator("option").First).ToHaveTextAsync("Default: GPU 1: Radeon 890M · integrated (shared memory) · 512.0 MB + 16.0 GB shared");
        await Expect(row.GetByTestId("embedding-planned")).ToHaveAttributeAsync("data-device", "gpu");
        await Expect(row.GetByTestId("embedding-device-warning")).ToContainTextAsync("usually slower than the CPU");
        await ShootAsync("embedding-hardware-tab", Page.GetByTestId("embedding-hardware"));

        await own.SelectOptionAsync(EmbeddingDeviceChoices.Cpu);
        await EventuallyAsync(async () => (await Fixture.Store.GetAsync()).For(ModelCatalog.DefaultProfileId), value => value == EmbeddingDeviceChoices.Cpu, "the profile's choice is saved");
        await Expect(row.GetByTestId("embedding-planned")).ToHaveAttributeAsync("data-reason", EmbeddingHardwareReasons.ChosenCpu);

        // Kept after a reload of the page.
        await GotoAsync("/admin/models?tab=hardware");
        await Expect(Row(ModelCatalog.DefaultProfileId).GetByTestId("embedding-profile-device")).ToHaveAttributeAsync("data-value", EmbeddingDeviceChoices.Cpu, new() { Timeout = 20_000 });
        await Expect(Page.GetByTestId("embedding-default-device")).ToHaveAttributeAsync("data-value", Amd);

        await Row(ModelCatalog.DefaultProfileId).GetByTestId("embedding-profile-device").Locator("select").SelectOptionAsync("");
        await Page.GetByTestId("embedding-default-device").Locator("select").SelectOptionAsync(EmbeddingDeviceChoices.Auto);
        await EventuallyAsync(async () => await Fixture.Store.GetAsync(), s => s.Default == EmbeddingDeviceChoices.Auto && s.Profiles.Count == 0, "back to automatic");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_build_without_directml_says_why_and_offers_no_gpu()
    {
        Fixture.Detector.Unsupported = EmbeddingHardwareReasons.NoDirectMl;
        try
        {
            await GotoAsync("/admin/models?tab=hardware");
            await Page.GetByTestId("embedding-hardware-refresh").ClickAsync();
            await Expect(Page.GetByTestId("embedding-hardware-unavailable")).ToContainTextAsync("This build embeds on the CPU only", new() { Timeout = 20_000 });
            await Expect(Page.GetByTestId("embedding-gpu-none")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("embedding-default-device").Locator("option")).ToHaveCountAsync(2);
            await ShootAsync("embedding-hardware-no-directml", Page.GetByTestId("embedding-hardware"));
        }
        finally
        {
            Fixture.Detector.Unsupported = null;
            await Fixture.Server.Services.GetRequiredService<EmbeddingHardwareProbe>().GetAsync(refresh: true);
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_catalog_model_shows_where_it_can_run_before_its_download()
    {
        await GotoAsync("/admin/models");
        var entry = Page.GetByTestId("model-entry").And(Page.Locator($"[data-model='{ModelCatalog.BgeM3Id}']"));
        var compatibility = entry.GetByTestId("model-compatibility");
        await Expect(compatibility).ToContainTextAsync("On this machine", new() { Timeout = 20_000 });
        await Expect(compatibility.GetByTestId("model-compatibility-gpu")).ToHaveCountAsync(2);
        await Expect(compatibility.GetByTestId("model-compatibility-gpu").First).ToContainTextAsync("RTX 5080: about");
        await Expect(compatibility.GetByTestId("model-compatibility-default")).ToContainTextAsync("With the current default it runs on");
        await ShootAsync("embedding-model-compatibility", entry);
        await AssertHealthyAsync();
    }
}
