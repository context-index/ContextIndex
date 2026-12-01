// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A Vulkan probe that "detects" the two test GPUs (no driver is touched).</summary>
public sealed class TwoGpuProbe : IGpuProbe
{
    public static readonly GpuDevice Nvidia = new()
    {
        Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16L << 30, FreeMemoryBytes = 15L << 30, ApiVersion = "1.4.325",
        VendorId = 0x10DE, DeviceId = 0x2c58, Uuid = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    };

    public static readonly GpuDevice Amd = new()
    {
        Index = 1, Name = "AMD Radeon(TM) 890M Graphics", Kind = GpuDeviceKind.Integrated, MemoryBytes = 8L << 30, FreeMemoryBytes = 4L << 30, ApiVersion = "1.3.302",
        VendorId = 0x1002, DeviceId = 0x150e, PciAddress = "0000:c5:00.0",
    };

    private static readonly GpuProbeResult Result = new() { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [Nvidia, Amd] };

    public GpuProbeResult? Last => Result;

    public Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default) => Task.FromResult(Result);
}

/// <summary>The chat on <c>mem:alpha</c> (default) and <c>mem:beta</c>, with two detected GPUs the fake backend places pinned models on.</summary>
public sealed class ModelDeviceServerFixture : ServerFixture
{
    public FakeResidentChatBackend Backend => Server.Services.GetRequiredService<FakeResidentChatBackend>();
    public ChatModelRuntime Runtime => Server.Services.GetRequiredService<ChatModelRuntime>();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services =>
        {
            services.AddSingleton<FakeResidentChatBackend>(_ =>
            {
                var backend = new FakeResidentChatBackend();
                backend.Gpus.AddRange([TwoGpuProbe.Nvidia, TwoGpuProbe.Amd]);
                return backend;
            });
            services.AddSingleton<IChatBackend>(sp => sp.GetRequiredService<FakeResidentChatBackend>());
            services.AddSingleton<IGpuProbe, TwoGpuProbe>();
        },
    };

    protected override Task SeedAsync(AppServer app) => ConfigureAsync();

    public Task ConfigureAsync() =>
        Server.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = FakeResidentChatBackend.Alpha, ActiveModels = [FakeResidentChatBackend.Beta],
            Runtime = new ChatRuntimeSettings { EnergySaving = false },
        }, "e2e", null);

    public async Task<ChatSettings> SettingsAsync()
    {
        var store = Server.Services.GetRequiredService<ChatSettingsStore>();
        store.Invalidate();
        return await store.GetAsync();
    }
}

/// <summary>
/// Each model's own device on its card in the browser: CPU only chosen on a loaded model's card (reload prompt, Reload, the card shows the
/// CPU, the settings form shows the same value), two models on two different GPUs (the owner's flow: chosen on the cards, kept after a page
/// reload, each loaded on its own GPU), and the warning when a model runs on another GPU than its pin. Screenshots when
/// <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> is set.
/// </summary>
public sealed class ModelDeviceTests(ModelDeviceServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelDeviceServerFixture>(fixture, playwright), IClassFixture<ModelDeviceServerFixture>
{
    private static readonly string? Shots = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");

    private ILocator Card(string model) => Page.GetByTestId("runtime-model").And(Page.Locator($"[data-model='{model}']"));

    private static ILocator DeviceSelect(ILocator card) => card.Locator("select[data-testid=model-device-select]");

    /// <summary>The summary of the model's own settings in the settings form's per-model list (its device among them).</summary>
    private ILocator FormDevice(string model) =>
        Page.GetByTestId("ai-rt-model").Filter(new() { Has = Page.Locator($"td[data-model='{model}']") }).GetByTestId("ai-rt-model-summary");

    private async Task ResetAsync()
    {
        Fixture.Backend.Release();
        Fixture.Backend.RunElsewhere.Clear();
        await Fixture.Runtime.UnloadAllAsync();
        await Fixture.ConfigureAsync();
    }

    private async Task ShootAsync(string name, ILocator locator)
    {
        if (string.IsNullOrEmpty(Shots)) return;
        Directory.CreateDirectory(Shots);
        await locator.ScrollIntoViewIfNeededAsync();
        await locator.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(Shots, name + ".png") });
    }

    [Fact]
    public async Task Cpu_only_chosen_on_a_loaded_models_card_asks_for_a_reload_then_runs_on_the_cpu_and_the_form_shows_it()
    {
        await ResetAsync();
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), await Fixture.SettingsAsync(), "admin", null, CancellationToken.None);
        await GotoAsync("/admin/ai-models");
        var alpha = Card(FakeResidentChatBackend.Alpha);
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("Test GPU 8 GB", new() { Timeout = 20_000 });
        var select = DeviceSelect(alpha);
        await Expect(select.Locator("option").First).ToHaveTextAsync("Automatic (follows the global setting: RTX 5080)");
        await Expect(select.Locator("option[value='gpu:pci:0000:c5:00.0']")).ToHaveTextAsync("Radeon 890M · integrated (shared memory) · 4.0 GB free");
        await ShootAsync("card-device-dropdown", alpha);

        await select.SelectOptionAsync(ModelDevicePins.Cpu);
        await Expect(alpha.GetByTestId("model-device-reload-prompt")).ToContainTextAsync("Reload now to apply the new device.", new() { Timeout = 20_000 });
        // Saved at once (validated and audited); the model keeps running on its GPU until it is reloaded.
        await EventuallyAsync(async () => (await Fixture.SettingsAsync()).Runtime.For(FakeResidentChatBackend.Alpha).Device, pin => pin == ModelDevicePins.Cpu, "the CPU pin is saved");
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("Test GPU 8 GB");
        // The settings form shows the same value (live, without reloading the page).
        await Page.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        await Expect(FormDevice(FakeResidentChatBackend.Alpha)).ToHaveTextAsync("CPU");
        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        await ShootAsync("card-device-reload-prompt", alpha);

        await alpha.GetByTestId("model-device-reload").ClickAsync();
        await Expect(alpha.GetByTestId("runtime-device")).ToHaveTextAsync("CPU · pinned", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("model-device-reload-prompt")).ToHaveCountAsync(0);
        await Expect(DeviceSelect(alpha)).ToHaveValueAsync(ModelDevicePins.Cpu);
        await Page.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        await Expect(FormDevice(FakeResidentChatBackend.Alpha)).ToHaveTextAsync("CPU");
        // The global GPU is clearly the default for the models on Automatic, apart from the default-model choice.
        await Expect(Page.GetByTestId("ai-gpu-settings").Locator("legend")).ToHaveTextAsync("Defaults for all models: GPU acceleration");
        await Expect(Page.GetByTestId("ai-gpu-settings")).ToContainTextAsync("Default GPU for models set to Automatic");
        await Expect(Page.GetByTestId("ai-gpu-per-model-hint")).ToHaveTextAsync("To use a different GPU for one model, choose it on that model's card.");
        await ShootAsync("settings-gpu-defaults", Page.GetByTestId("ai-gpu-settings"));
        await ResetAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Two_models_on_two_cards_keep_their_own_gpus_after_a_page_reload_and_each_loads_on_its_own()
    {
        await ResetAsync();
        var settings = await Fixture.SettingsAsync();
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Alpha), settings, "admin", null, CancellationToken.None);
        await Fixture.Runtime.LoadAsync(ChatModelRef.Parse(FakeResidentChatBackend.Beta), settings, "admin", null, CancellationToken.None);
        await GotoAsync("/admin/ai-models");
        var alpha = Card(FakeResidentChatBackend.Alpha);
        var beta = Card(FakeResidentChatBackend.Beta);
        var amd = ModelDevicePins.Gpu(TwoGpuProbe.Amd);
        var nvidia = ModelDevicePins.Gpu(TwoGpuProbe.Nvidia);

        // The owner's flow: model A on the AMD GPU, model B on the NVIDIA GPU, each on its own card.
        await DeviceSelect(alpha).SelectOptionAsync(amd);
        await Expect(alpha.GetByTestId("model-device-reload-prompt")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await DeviceSelect(beta).SelectOptionAsync(nvidia);
        await Expect(beta.GetByTestId("model-device-reload-prompt")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        var stored = await EventuallyAsync(Fixture.SettingsAsync, s => s.Runtime.For(FakeResidentChatBackend.Beta).Device == nvidia, "both pins are saved");
        Assert.Equal((amd, nvidia), (stored.Runtime.For(FakeResidentChatBackend.Alpha).Device, stored.Runtime.For(FakeResidentChatBackend.Beta).Device));

        // After a page reload each card (and the form) still shows its own device.
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(DeviceSelect(alpha)).ToHaveValueAsync(amd, new() { Timeout = 20_000 });
        await Expect(DeviceSelect(beta)).ToHaveValueAsync(nvidia);
        await Page.Locator("[data-ui-id='admin.ai-models.tab.settings']").ClickAsync();
        await Expect(FormDevice(FakeResidentChatBackend.Alpha)).ToHaveTextAsync("Radeon 890M");
        await Expect(FormDevice(FakeResidentChatBackend.Beta)).ToHaveTextAsync("RTX 5080");

        await Page.Locator("[data-ui-id='admin.ai-models.tab.loaded']").ClickAsync();
        // Unloaded and loaded again from the cards: each runs on its own GPU, pinned.
        await Fixture.Runtime.UnloadAllAsync();
        await Expect(alpha).ToHaveAttributeAsync("data-state", "not-loaded", new() { Timeout = 20_000 });
        await alpha.GetByTestId("runtime-reload").ClickAsync();
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("AMD Radeon(TM) 890M Graphics", new() { Timeout = 20_000 });
        await beta.GetByTestId("runtime-reload").ClickAsync();
        await Expect(beta.GetByTestId("runtime-device")).ToContainTextAsync("NVIDIA GeForce RTX 5080 Laptop GPU", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("runtime-device")).ToContainTextAsync("pinned");
        await Expect(beta.GetByTestId("runtime-device")).ToContainTextAsync("pinned");
        await Expect(Page.GetByTestId("model-device-mismatch")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("runtime-pin-fallback")).ToHaveCountAsync(0);
        await ShootAsync("two-models-two-gpus", Page.GetByTestId("runtime-panel"));

        // The pinned GPU refuses the model at load (the integrated GPU is capped by the free system memory): never silent.
        Fixture.Backend.RunElsewhere["alpha"] = (TwoGpuProbe.Nvidia, GpuFallbackReasons.NoSystemMemory,
            "The integrated GPU shares the system memory: 2.1 GB of 32 GB are free (86 % used), the model needs about 3.0 GB.");
        await Expect(alpha.GetByTestId("runtime-reload")).ToBeEnabledAsync(new() { Timeout = 20_000 });
        await alpha.GetByTestId("runtime-reload").ClickAsync();
        // Said once, in the card's banner: not again under the device selector or on the device row.
        await Expect(alpha.GetByTestId("runtime-pin-title")).ToHaveTextAsync("Pinned to Radeon 890M, running on RTX 5080", new() { Timeout = 20_000 });
        await Expect(alpha.GetByTestId("runtime-pin-fallback")).ToHaveCountAsync(1);
        await Expect(alpha.GetByTestId("model-device-mismatch")).ToHaveCountAsync(0);
        await Expect(alpha.GetByTestId("runtime-device")).Not.ToContainTextAsync("system memory");
        await Expect(alpha.GetByTestId("runtime-pin-fallback")).ToContainTextAsync("86 % used");
        await Expect(alpha.GetByTestId("runtime-pin-fallback")).ToContainTextAsync("Integrated GPU: too little free system memory");
        await ShootAsync("card-device-mismatch", alpha);
        await ResetAsync();
        await AssertHealthyAsync();
    }
}
