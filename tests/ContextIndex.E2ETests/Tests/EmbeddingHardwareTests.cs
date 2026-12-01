// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Settings;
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

    /// <summary>The DirectML library of "Windows" (null: none reported).</summary>
    public DirectMlLibrary? Library { get; set; }

    public string? GpuUnsupported() => Unsupported;

    public DirectMlLibrary? DirectMl() => Library;

    public IReadOnlyList<DxgiAdapter> Adapters() =>
    [
        new(0, "NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, 0x2c58, "0x00000000_0x0000b222", 16L << 30, 16L << 30, false),
        new(1, "AMD Radeon(TM) 890M Graphics", 0x1002, 0x150e, "0x00000000_0x0000a111", 512L << 20, 16L << 30, false),
    ];
}

/// <summary>A NuGet v3 feed in memory with Microsoft.AI.DirectML 1.15.4 (a stand-in DLL per architecture and a licence).</summary>
public sealed class FakeDirectMlFeed : HttpMessageHandler
{
    public const string Index = "https://feed.test/v3/index.json";
    public const string License = "MICROSOFT SOFTWARE LICENSE TERMS\nMICROSOFT DIRECTX MACHINE LEARNING (DIRECTML)\nTest copy for the browser tests.";
    private readonly byte[] package;

    public FakeDirectMlFeed()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            Add("Microsoft.AI.DirectML.nuspec", "<package><metadata><license type=\"file\">LICENSE.txt</license></metadata></package>");
            Add("LICENSE.txt", License);
            foreach (var architecture in new[] { "x64-win", "arm64-win" }) Add($"bin/{architecture}/DirectML.dll", "stand-in");
        }
        package = stream.ToArray();
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
        return Task.FromResult(request.RequestUri!.ToString() switch
        {
            Index => Json(new
            {
                resources = new object[]
                {
                    new Dictionary<string, string> { ["@id"] = "https://feed.test/flat/", ["@type"] = "PackageBaseAddress/3.0.0" },
                    new Dictionary<string, string> { ["@id"] = "https://feed.test/registration/", ["@type"] = "RegistrationsBaseUrl" },
                },
            }),
            "https://feed.test/registration/microsoft.ai.directml/1.15.4.json" => Json(new { catalogEntry = "https://feed.test/catalog/1.15.4.json" }),
            "https://feed.test/catalog/1.15.4.json" => Json(new { packageHash = Convert.ToBase64String(SHA512.HashData(package)), packageHashAlgorithm = "SHA512" }),
            "https://feed.test/flat/microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
    }
}

/// <summary>The default (ONNX) embedding profile on a machine with the two test GPUs and DirectML.</summary>
public sealed class EmbeddingHardwareServerFixture : ServerFixture
{
    public TwoGpuEmbeddingDetector Detector { get; } = new();

    public FakeDirectMlFeed Feed { get; } = new();

    public EmbeddingHardwareStore Store => Server.Services.GetRequiredService<EmbeddingHardwareStore>();

    protected override AppServerOptions Options => new()
    {
        HashEmbeddings = false,
        Settings = new Dictionary<string, string?>
        {
            ["ContextIndex:Models:DownloadBaseUrl"] = "http://127.0.0.1:9", ["ContextIndex:Embeddings:DirectMlFeed"] = FakeDirectMlFeed.Index,
        },
        ConfigureServices = services =>
        {
            services.AddSingleton<IGpuProbe, TwoGpuProbe>();
            services.AddSingleton<IEmbeddingGpuDetector>(Detector);
            services.AddHttpClient(DirectMlRedistributableService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Feed);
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
        await Expect(defaults.Locator("option").First).ToHaveTextAsync("Automatic (compares RTX 5080 with CPU)");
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
            // The machine's GPUs are still listed, each with the reason: never "No GPU detected".
            await Expect(Page.GetByTestId("embedding-gpu-none")).ToHaveCountAsync(0);
            await Expect(Page.GetByTestId("embedding-gpu")).ToHaveCountAsync(2);
            await Expect(Page.GetByTestId("embedding-gpu-unusable").First).ToHaveTextAsync("Embeddings: Not available in this build (no DirectML).");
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

    /// <summary>
    /// Windows 10 (DirectML 1.13.1, too old): the GPUs are listed but cannot be chosen; the redistributable is downloaded from the (fake) NuGet
    /// feed, its licence shown from the package and accepted, installed into the data directory and removed again.
    /// </summary>
    [Fact]
    public async Task Windows_10_installs_the_directml_redistributable_after_accepting_its_license()
    {
        Fixture.Detector.Unsupported = EmbeddingHardwareReasons.DirectMlOutdated;
        Fixture.Detector.Library = new DirectMlLibrary { Source = DirectMlSource.System, Path = @"C:\Windows\System32\DirectML.dll", Version = "1.13.1", FileVersion = "1.13.1" };
        var directory = DirectMlRedistributable.VersionDirectory(Fixture.Server.DataDirectory);
        try
        {
            await GotoAsync("/admin/models?tab=hardware");
            await Page.GetByTestId("embedding-hardware-refresh").ClickAsync();
            await Expect(Page.GetByTestId("directml")).ToHaveAttributeAsync("data-reason", EmbeddingHardwareReasons.DirectMlOutdated, new() { Timeout = 20_000 });
            await Expect(Page.GetByTestId("directml-library")).ToContainTextAsync("DirectML in use: 1.13.1 (Windows)");
            await Expect(Page.GetByTestId("embedding-gpu")).ToHaveCountAsync(2);
            await Expect(Page.GetByTestId("embedding-default-device").Locator("option[disabled]")).ToHaveCountAsync(2);
            await Expect(Page.GetByTestId("directml-needed")).ToContainTextAsync("This Windows provides DirectML 1.13.1; GPU embeddings need 1.14.0 or newer.");
            await ShootAsync("embedding-hardware-directml-needed", Page.GetByTestId("embedding-hardware"));

            await Page.GetByTestId("directml-download").ClickAsync();
            var dialog = Page.GetByTestId("directml-license-dialog");
            await Expect(dialog).ToContainTextAsync("MICROSOFT DIRECTX MACHINE LEARNING (DIRECTML)", new() { Timeout = 20_000 });
            await Expect(Page.GetByTestId("directml-install")).ToBeDisabledAsync();
            await ShootAsync("embedding-hardware-directml-license", dialog);
            await Page.GetByTestId("directml-license-accept").ClickAsync();
            await Page.GetByTestId("directml-install").ClickAsync();
            await Expect(Page.GetByTestId("directml-installed")).ToContainTextAsync("The DirectML redistributable 1.15.4 is installed in the data directory", new() { Timeout = 20_000 });
            Assert.True(File.Exists(Path.Combine(directory, "DirectML.dll")));
            Assert.True(File.Exists(Path.Combine(directory, "LICENSE.txt")));
            await ShootAsync("embedding-hardware-directml-installed", Page.GetByTestId("directml"));

            await Page.GetByTestId("directml-remove").ClickAsync();
            await Expect(Page.GetByTestId("directml-needed")).ToBeVisibleAsync(new() { Timeout = 20_000 });
            Assert.False(Directory.Exists(directory));
        }
        finally
        {
            Fixture.Detector.Unsupported = null;
            Fixture.Detector.Library = null;
            await Fixture.Server.Services.GetRequiredService<EmbeddingHardwareProbe>().GetAsync(refresh: true);
        }
        await AssertHealthyAsync();
    }

    /// <summary>A half-precision (fp16) profile cannot be put on the integrated GPU: the option is disabled and the reason (GPU resets) is visible.</summary>
    [Fact]
    public async Task A_half_precision_profile_cannot_use_the_integrated_gpu_and_the_page_says_why()
    {
        const string id = "e2e-fp16";
        using (var scope = Fixture.Server.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, id, "e5 fp16"));
        try
        {
            await GotoAsync("/admin/models?tab=hardware");
            var own = Row(id).GetByTestId("embedding-profile-device");
            await Expect(own.Locator($"option[value='{Amd}']")).ToBeDisabledAsync(new() { Timeout = 20_000 });
            await Expect(own.Locator($"option[value='{Amd}']")).ToContainTextAsync("not for fp16");
            await Expect(own.Locator($"option[value='{Nvidia}']")).ToBeEnabledAsync();
            // The explanation is the (i) next to the select: hidden until asked for, then shown in a popover.
            var hint = Row(id).GetByTestId("embedding-device-igpu-fp16");
            await Expect(hint.GetByTestId("embedding-device-igpu-fp16-text")).ToBeHiddenAsync();
            await hint.Locator("button").ClickAsync();
            await Expect(hint.GetByTestId("embedding-device-igpu-fp16-text")).ToBeVisibleAsync();
            await Expect(hint).ToContainTextAsync("Windows then resets the GPU");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(hint.GetByTestId("embedding-device-igpu-fp16-text")).ToBeHiddenAsync();
            await ShootAsync("embedding-hardware-igpu-fp16", Row(id));
        }
        finally
        {
            using var scope = Fixture.Server.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().DeleteAsync(id);
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Every_model_shows_its_expected_indexing_speed_and_each_profile_expected_and_measured()
    {
        // The fp16 model measured on the RTX 5080 while indexing (the provider reports its passage calls through the planner): 3,000 chunks in 9 s.
        var gpu = (await Fixture.Server.Services.GetRequiredService<EmbeddingHardwareProbe>().GetAsync()).Gpus.Single(g => g.VendorId == 0x10DE);
        Fixture.Server.Services.GetRequiredService<IEmbeddingDevicePlanner>()
            .Measured(ModelCatalog.CreateDefaultProfile(), new EmbeddingSpeedSample(ModelCatalog.Fp16ModelId, gpu, 0, 3_000, 600_000, 9));

        await GotoAsync("/admin/models");
        var fp16 = Page.GetByTestId("model-entry").And(Page.Locator($"[data-model='{ModelCatalog.Fp16ModelId}']")).GetByTestId("model-speed");
        // The card: one line with the fastest device; every device behind "Show all devices".
        await Expect(fp16.GetByTestId("model-speed-summary")).ToContainTextAsync("Fastest here: GPU 0: RTX 5080", new() { Timeout = 20_000 });
        await Expect(fp16.GetByTestId("model-speed-summary-value")).ToContainTextAsync("333 chunks/s");
        await Expect(fp16.GetByTestId("model-speed-device").First).ToBeHiddenAsync();
        await fp16.GetByTestId("model-speed-all-summary").ClickAsync();
        await Expect(fp16.GetByTestId("model-speed-device")).ToHaveCountAsync(3);
        await Expect(fp16).ToHaveAttributeAsync("data-fastest", Nvidia);
        var rtx = fp16.Locator($"[data-testid=model-speed-device][data-device='{Nvidia}']");
        await Expect(rtx).ToHaveAttributeAsync("data-confidence", EmbeddingSpeedConfidence.Measured);
        await Expect(rtx.GetByTestId("model-speed-value")).ToHaveTextAsync("333 chunks/s");
        await Expect(rtx.GetByTestId("model-speed-confidence")).ToHaveTextAsync("Measured here");
        await Expect(rtx.GetByTestId("model-speed-fastest")).ToBeVisibleAsync();
        // An estimate is never shown as measured: the CPU carries "≈" and its confidence.
        var cpu = fp16.Locator("[data-testid=model-speed-device][data-device='cpu']");
        await Expect(cpu.GetByTestId("model-speed-value")).ToContainTextAsync("≈");
        await Expect(cpu).ToHaveAttributeAsync("data-confidence", EmbeddingSpeedConfidence.Estimated);
        // BGE-M3 was never measured on a GPU: a rough estimate there.
        var bge = Page.GetByTestId("model-entry").And(Page.Locator($"[data-model='{ModelCatalog.BgeM3Id}']")).GetByTestId("model-speed");
        await Expect(bge.Locator($"[data-testid=model-speed-device][data-device='{Nvidia}']")).ToHaveAttributeAsync("data-confidence", EmbeddingSpeedConfidence.Rough);
        await ShootAsync("embedding-model-speed", Page.GetByTestId("model-entry").And(Page.Locator($"[data-model='{ModelCatalog.Fp16ModelId}']")));

        // 1440, 1200 and 390 px: no badge covers a speed or time, nothing scrolls sideways (on narrow cards the badges wrap below the value).
        foreach (var width in new[] { 1440, 1200, 390 })
        {
            await Page.SetViewportSizeAsync(width, 900);
            await Expect(fp16.GetByTestId("model-speed-device").First).ToBeVisibleAsync();
            Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), $"the page scrolls sideways at {width} px");
            var overlaps = await fp16.EvaluateAsync<int>("""
                c => [...c.querySelectorAll('[data-testid=model-speed-device][data-available=true]')].filter(row => {
                  const v = row.querySelector('[data-testid=model-speed-values]').getBoundingClientRect();
                  return [...row.querySelectorAll('.ci-badge')].some(b => { const r = b.getBoundingClientRect();
                    return r.left < v.right - 0.5 && v.left < r.right - 0.5 && r.top < v.bottom - 0.5 && v.top < r.bottom - 0.5; });
                }).length
                """);
            Assert.Equal(0, overlaps);
        }
        await Page.SetViewportSizeAsync(1440, 1000);

        // The hardware tab: expected and measured speed of every local profile where its model runs.
        await GotoAsync("/admin/models?tab=hardware");
        var row = Page.GetByTestId("embedding-speed-profiles").Locator("tbody tr").Filter(new() { Has = Page.Locator($"[data-profile='{ModelCatalog.DefaultProfileId}']") });
        await Expect(row.GetByTestId("embedding-speed-expected")).ToContainTextAsync("chunks/s", new() { Timeout = 20_000 });
        await Expect(row.GetByTestId("embedding-speed-expected")).ToHaveAttributeAsync("data-confidence", EmbeddingSpeedConfidence.Estimated);
        await Expect(row.GetByTestId("embedding-speed-measured")).ToContainTextAsync("Not measured yet");
        await Expect(Page.GetByTestId("embedding-speed-typical-note")).ToContainTextAsync("chunks");
        await ShootAsync("embedding-hardware-speed", Page.GetByTestId("embedding-speed-profiles"));
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Unload is a secondary action in the profile row's menu; it is audited also when the model was not loaded (no model files here: the
    /// real load and unload are covered by OnnxAccelerationTests and the opt-in EmbeddingUxScreenshotTests).
    /// </summary>
    [Fact]
    public async Task Unload_is_in_the_row_menu_and_audited()
    {
        await GotoAsync("/admin/models?tab=hardware");
        var row = Row(ModelCatalog.DefaultProfileId);
        await Expect(row.GetByTestId("embedding-not-loaded")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(row.GetByTestId("embedding-unload")).ToHaveCountAsync(0);
        await row.GetByTestId("embedding-row-menu").ClickAsync();
        await Expect(row.GetByTestId("embedding-load-now")).ToBeVisibleAsync();
        await Expect(row.GetByTestId("embedding-unload")).ToBeDisabledAsync();
        await Page.Keyboard.PressAsync("Escape");

        // The service behind the menu and the API: nothing to unload, still audited with old → new.
        var result = await Fixture.Server.WithScopeAsync(sp => sp.GetRequiredService<EmbeddingHardwareService>()
            .UnloadAsync(AppServer.AdminScope, ModelCatalog.DefaultProfileId, CancellationToken.None));
        Assert.False(result.Unloaded);
        var audited = await Fixture.Server.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents
                .Where(a => a.Action == "embedding-profile.model-unloaded" && a.Target == ModelCatalog.DefaultProfileId).Select(a => a.Details)));
        Assert.Contains(audited, d => d != null && d.Contains("not loaded", StringComparison.Ordinal));
        await AssertHealthyAsync();
    }

    /// <summary>
    /// "Unload when idle": the configured default is the placeholder; a value is saved (audited old → new) and kept after a reload, 0 means
    /// never, an empty field goes back to the default.
    /// </summary>
    [Fact]
    public async Task The_idle_time_is_set_on_the_hardware_tab_audited_and_kept()
    {
        await GotoAsync("/admin/models?tab=hardware");
        var section = Page.GetByTestId("embedding-idle");
        var input = section.Locator("input[type=number]");
        await Expect(input).ToHaveAttributeAsync("placeholder", "Default: 15 min", new() { Timeout = 20_000 });
        await Expect(section).ToContainTextAsync("Loaded models are unloaded after 15 min without use.");

        await input.FillAsync("5");
        await input.PressAsync("Tab");
        await EventuallyAsync(async () => (await Fixture.Store.GetAsync()).IdleUnloadMinutes, value => value == 5, "the idle time is saved");
        await Expect(section).ToContainTextAsync("Loaded models are unloaded after 5 min without use.");

        await GotoAsync("/admin/models?tab=hardware");
        await Expect(Page.GetByTestId("embedding-idle").Locator("input[type=number]")).ToHaveValueAsync("5", new() { Timeout = 20_000 });
        input = Page.GetByTestId("embedding-idle").Locator("input[type=number]");
        await input.FillAsync("0");
        await input.PressAsync("Tab");
        await EventuallyAsync(async () => (await Fixture.Store.GetAsync()).IdleUnloadMinutes, value => value == 0, "never");
        await Expect(Page.GetByTestId("embedding-idle")).ToContainTextAsync("Loaded models stay in memory until an administrator unloads them.");
        await input.FillAsync("");
        await input.PressAsync("Tab");
        await EventuallyAsync(async () => (await Fixture.Store.GetAsync()).IdleUnloadMinutes, value => value is null, "back to the default");

        var audited = await EventuallyAsync(() => Fixture.Server.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents
                .Where(a => a.Action == "embedding-hardware.idle-unload-changed").OrderBy(a => a.Id).Select(a => a.Details))),
            events => events.Count >= 3, "all three idle setting changes are audited");
        Assert.Equal(["default (15 min) → 5 min", "5 min → never", "never → default (15 min)"], audited);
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
        await Expect(compatibility.GetByTestId("model-compatibility-default")).ToContainTextAsync("With the default: ");
        // Device chips: ✓/⚠/✗ with the explanation behind each (i).
        await Expect(compatibility.GetByTestId("model-compatibility-gpu").First).ToHaveAttributeAsync("data-tone", new System.Text.RegularExpressions.Regex("^(ok|warn)$"));
        // The card's facts, licence and offline installation are behind "Details".
        await Expect(entry.GetByTestId("model-offline-install")).ToBeHiddenAsync();
        await entry.GetByTestId("model-details-summary").ClickAsync();
        await Expect(entry.GetByTestId("model-offline-install")).ToContainTextAsync("Offline installation");
        await ShootAsync("embedding-model-compatibility", entry);
        await AssertHealthyAsync();
    }
}
