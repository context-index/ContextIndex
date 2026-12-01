// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The real machine (opt-in): the GPUs DXGI and the chat runtime's Vulkan probe find, the catalog's e5 models copied from
/// <c>CONTEXTINDEX_TEST_MODELS_ROOT</c> (the data directory's models folder; read, never changed), an fp16 profile next to the default one.
/// </summary>
public sealed class EmbeddingUxFixture : ServerFixture
{
    public const string Fp16Profile = "e5-fp16";

    public static string? ModelsRoot => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_EMB_UX_SHOTS") is { Length: > 0 }
                                        && Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT") is { Length: > 0 } root
                                        && File.Exists(Path.Combine(root, ModelCatalog.DefaultModelId, "model.onnx")) ? root : null;

    protected override AppServerOptions Options => new() { HashEmbeddings = false };

    protected override async Task SeedAsync(AppServer app)
    {
        if (ModelsRoot is not { } root) return;
        var target = app.Services.GetRequiredService<IDataPaths>().ModelsDirectory;
        foreach (var id in new[] { ModelCatalog.DefaultModelId, ModelCatalog.Fp16ModelId })
        {
            var source = Path.Combine(root, ModelCatalog.SafeDirectoryName(id));
            if (!Directory.Exists(source)) continue;
            var destination = Directory.CreateDirectory(Path.Combine(target, ModelCatalog.SafeDirectoryName(id))).FullName;
            foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(
            ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, Fp16Profile, "e5 fp16 (GPU)"));
    }
}

/// <summary>
/// Screenshots of Administration › Embedding models on this machine (opt-in: <c>CONTEXTINDEX_E2E_EMB_UX_SHOTS</c> = the folder,
/// <c>CONTEXTINDEX_TEST_MODELS_ROOT</c>): the Models tab's catalog cards and the Hardware tab in light and dark, English and Arabic, at
/// 1440, 1200 and 390 px, after the default model was loaded on the CPU and the fp16 model on the GPU. Also checks that nothing scrolls
/// sideways and that no speed badge covers its value.
/// </summary>
public sealed class EmbeddingUxScreenshotTests(EmbeddingUxFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<EmbeddingUxFixture>(fixture, playwright), IClassFixture<EmbeddingUxFixture>
{
    private static string? Shots => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_EMB_UX_SHOTS");

    [Fact]
    public async Task Models_and_hardware_tabs_on_this_machine()
    {
        Assert.SkipWhen(EmbeddingUxFixture.ModelsRoot is null, "Set CONTEXTINDEX_E2E_EMB_UX_SHOTS and CONTEXTINDEX_TEST_MODELS_ROOT.");
        Page.SetDefaultTimeout(120_000);
        Directory.CreateDirectory(Shots!);
        var embeddings = Fixture.Server.Services.GetRequiredService<EmbeddingService>();
        foreach (var id in new[] { ModelCatalog.DefaultProfileId, EmbeddingUxFixture.Fp16Profile })
        {
            var provider = await embeddings.GetProviderAsync(id, CancellationToken.None);
            await provider!.EmbedAsync(["ContextIndex: Bestellung storniert / order cancelled."], EmbeddingPurpose.Query, CancellationToken.None);
            Console.WriteLine($"[emb-ux] {id}: {(await provider.CheckAvailabilityAsync(CancellationToken.None)).Message}");
        }

        foreach (var language in new[] { "en", "ar" })
        {
            await GotoAsync($"/culture/set?culture={language}&returnUrl=%2Fadmin%2Fmodels");
            foreach (var width in new[] { 1440, 1200, 390 })
            {
                await Page.SetViewportSizeAsync(width, 1000);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await GotoAsync("/admin/models");
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    var card = Page.GetByTestId("model-entry").And(Page.Locator($"[data-model='{ModelCatalog.Fp16ModelId}']"));
                    await Expect(card.GetByTestId("model-compatibility")).ToBeVisibleAsync();
                    await Page.WaitForTimeoutAsync(400);
                    await Page.ScreenshotAsync(new() { Path = Path.Combine(Shots!, $"models-{language}-{width}-{theme}.png"), FullPage = true });
                    await card.ScreenshotAsync(new() { Path = Path.Combine(Shots!, $"card-fp16-{language}-{width}-{theme}.png") });
                    await card.GetByTestId("model-speed-all-summary").ClickAsync();
                    await card.GetByTestId("model-details-summary").ClickAsync();
                    await card.ScreenshotAsync(new() { Path = Path.Combine(Shots!, $"card-fp16-open-{language}-{width}-{theme}.png") });
                    await AssertNoOverlapAsync(card);

                    await GotoAsync("/admin/models?tab=hardware");
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Expect(Page.GetByTestId("embedding-gpu").First).ToBeVisibleAsync();
                    await Page.WaitForTimeoutAsync(400);
                    await Page.ScreenshotAsync(new() { Path = Path.Combine(Shots!, $"hardware-{language}-{width}-{theme}.png"), FullPage = true });
                    Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"),
                        $"the hardware tab scrolls sideways at {width} px ({language})");
                }
            }
        }
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fmodels");

        // Unload the fp16 model from the GPU through the row's menu: "Not loaded", audited; the next use loads it on the GPU again.
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/admin/models?tab=hardware");
        await Page.EvaluateAsync("t => window.ci.theme.set(t)", "light");
        var row =Page.GetByTestId("embedding-hardware-profiles").Locator("tbody tr")
            .Filter(new() { Has = Page.Locator($"[data-profile='{EmbeddingUxFixture.Fp16Profile}']") });
        await Expect(row.GetByTestId("embedding-running")).ToHaveAttributeAsync("data-device", "gpu");
        await row.GetByTestId("embedding-row-menu").ClickAsync();
        await row.GetByTestId("embedding-unload").ClickAsync();
        await Expect(row.GetByTestId("embedding-not-loaded")).ToBeVisibleAsync();
        await Expect(row.GetByTestId("embedding-load-result")).ToContainTextAsync("was unloaded from memory");
        await row.ScreenshotAsync(new() { Path = Path.Combine(Shots!, "hardware-row-unloaded-en-1440-light.png") });
        var again = await embeddings.GetProviderAsync(EmbeddingUxFixture.Fp16Profile, CancellationToken.None);
        await again!.EmbedAsync(["again"], EmbeddingPurpose.Query, CancellationToken.None);
        Assert.Contains("DirectML", (await again.CheckAvailabilityAsync(CancellationToken.None)).Message, StringComparison.Ordinal);
    }

    /// <summary>No page scroll sideways; in every speed row the badges' boxes do not intersect the value's box.</summary>
    private async Task AssertNoOverlapAsync(Microsoft.Playwright.ILocator card)
    {
        Assert.True(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1"), "the models tab scrolls sideways");
        var overlaps = await card.EvaluateAsync<int>("""
            c => [...c.querySelectorAll('[data-testid=model-speed-device][data-available=true]')].filter(row => {
              const v = row.querySelector('[data-testid=model-speed-values]').getBoundingClientRect();
              return [...row.querySelectorAll('.ci-badge')].some(b => { const r = b.getBoundingClientRect();
                return r.width > 0 && v.width > 0 && r.left < v.right - 0.5 && v.left < r.right - 0.5 && r.top < v.bottom - 0.5 && v.top < r.bottom - 0.5; });
            }).length
            """);
        Assert.Equal(0, overlaps);
    }
}
