// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

// The AI chat while the model loads (docs-site/docs/user-guide/ai-chat.mdx#model-warm-up): chat/warmup.
public sealed partial class DocsScenario
{
    private static readonly Dictionary<string, string> WarmupQuestions = new(StringComparer.Ordinal)
    {
        ["en"] = "Which web frameworks do the example projects use? Answer in one sentence.",
        ["de"] = "Welche Web-Frameworks verwenden die Beispielprojekte? Antworte in einem Satz.",
        ["fr"] = "Quels frameworks web les projets d'exemple utilisent-ils ? Réponds en une phrase.",
        ["es"] = "¿Qué frameworks web usan los proyectos de ejemplo? Responde en una frase.",
        ["it"] = "Quali framework web usano i progetti di esempio? Rispondi con una frase.",
        ["pt"] = "Que frameworks web utilizam os projetos de exemplo? Responde numa frase.",
        ["tr"] = "Örnek projeler hangi web çatılarını kullanıyor? Tek cümleyle yanıtla.",
        ["el"] = "Ποια web frameworks χρησιμοποιούν τα έργα-παραδείγματα; Απάντησε σε μία πρόταση.",
        ["ar"] = "ما أطر الويب التي تستخدمها المشاريع النموذجية؟ أجب بجملة واحدة.",
    };

    /// <summary>
    /// <c>chat/warmup</c>: a question in the chat of each variant while <paramref name="modelRef"/> loads, so the waiting answer shows the
    /// warm-up meter with its percent, layer cells, legend and steps. The model is unloaded first; for the load, at most two thirds of its
    /// layers go onto the GPU (<see cref="ContextIndex.Modules.Chat.ChatSettings.GpuLayers"/>), so the meter shows the GPU and the CPU part
    /// (llama.cpp keeps the first layers on the CPU); the setting is restored afterwards. Two variants ask at once and are captured
    /// during the same load (the model answers two chats at a time; a third question would wait in the queue without the meter); a load that finishes before the meter could be captured is tried once
    /// more, then the shot keeps its previous capture. Call it at the end of <see cref="CaptureModelsAsync"/>, after the other captures
    /// (the answers run afterwards and are awaited here).
    /// </summary>
    private async Task CaptureWarmupAsync(IBrowser browser, DemoHost host, AccessScope scope, string state, string modelRef)
    {
        log("  chat while the model loads (warm-up meter)");
        var admin = host.Services.GetRequiredService<ChatAdministrationService>();
        var overview = await admin.GetOverviewAsync(scope, CancellationToken.None);
        var original = overview.Settings;
        // The layers of the model, as its last load placed them.
        var status = await admin.GetRuntimeStatusAsync(scope, CancellationToken.None);
        var total = status.Models.FirstOrDefault(m => m.Ref == modelRef)?.Placement?.TotalLayers ?? 0;
        var gpu = overview.Acceleration?.Devices.Any(d => d.Supported) == true;
        if (gpu && total > 3)
        {
            var split = Math.Max(1, total * 2 / 3);
            log($"    {modelRef}: {split} of {total} layers on the GPU for this load");
            await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = original with { GpuLayers = split } }, CancellationToken.None);
        }
        else
        {
            log($"    {modelRef}: {(gpu ? "layer count unknown" : "no usable GPU")}; the meter shows the load as it is");
        }

        var contexts = new List<IBrowserContext>();
        try
        {
            // Two variants per load: the model answers two chats at once (MaxParallelChats 2), a third question would wait in the queue
            // and show the queue instead of the meter.
            foreach (var round in DocsVariant.All.Chunk(2))
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                await admin.UnloadAsync(scope);
                await WaitForAsync(admin, scope, modelRef, s => s.State == ContextIndex.Modules.Chat.Runtime.ModelRuntimeStates.NotLoaded, TimeSpan.FromSeconds(60));

                var pages = new Dictionary<DocsVariant, IPage>();
                foreach (var variant in round)
                {
                    var context = await NewContextAsync(browser, host, variant, state);
                    contexts.Add(context);
                    var page = await context.NewPageAsync();
                    await GotoAsync(page, "/chat");
                    await page.GetByTestId("chat-input").FillAsync(WarmupQuestions[variant.Language]);
                    pages[variant] = page;
                }
                // Both at once: the first question starts the load, the other waits for it.
                foreach (var page in pages.Values) await page.GetByTestId("chat-send").ClickAsync();

                const string answer = "article[data-testid=chat-answer]:has([data-testid=chat-load-progress])";
                var captured = false;
                try
                {
                    // The load lasts a few seconds once the layers are placed: each page keeps a still copy of its waiting answer as soon as
                    // the meter has filled a part of its cells (the live answer goes on, hidden), and the copies are captured afterwards.
                    var frozen = await Task.WhenAll(pages.Values.Select(page => page.EvaluateAsync<bool>(FreezeWarmupScript, 90_000)));
                    if (frozen.Any(f => !f)) throw new TimeoutException("the meter did not reach the wanted progress in every variant");
                    await ForAllAsync(pages, async (page, variant) =>
                    {
                        await PageStyles.AddAsync(page, PageStyles.Capture);
                        await shots.DetailAsync(page, variant, "chat/warmup", answer, new Regions
                        {
                            { "percent", "[data-testid=chat-load-progress-percent]" },
                            { "layers", "[data-testid=chat-load-progress-bar] .ci-warmup-grid" },
                            { "legend", "[data-testid=chat-load-progress-bar] .ci-warmup-legend" },
                            { "steps", "[data-testid=chat-load-progress-bar-steps]" },
                        }, pad: PanelPad);
                    });
                    captured = true;
                }
                catch (Exception ex) when (ex is TimeoutException or PlaywrightException or InvalidOperationException)
                {
                    log($"    attempt {attempt}: the load ended before the warm-up meter could be captured in every variant ({ex.GetType().Name})");
                    // What the chat showed instead, for the operator (the work folder is never published).
                    try
                    {
                        await pages[round[0]].ScreenshotAsync(new() { Path = Path.Combine(options.WorkDirectory, $"warmup-{round[0]}-attempt-{attempt}.png") });
                    }
                    catch (PlaywrightException) { }
                }

                // The answers run to the end before anything else uses the model.
                // The model's own status tells (the pages show still copies): at most ten minutes, answers on this machine can be slow.
                if (!await WaitForAsync(admin, scope, modelRef, s => s.Running == 0 && s.Queued == 0 && s.State != ContextIndex.Modules.Chat.Runtime.ModelRuntimeStates.Loading,
                        TimeSpan.FromMinutes(10)))
                    log("    the answers of the warm-up questions did not end within 10 minutes");
                foreach (var context in contexts) await context.DisposeAsync();
                contexts.Clear();
                if (captured) break;
            }
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
            if (gpu && total > 3)
            {
                // The other steps load the model with the automatic placement again.
                var current = (await admin.GetOverviewAsync(scope, CancellationToken.None)).Settings;
                await admin.SaveSettingsAsync(scope, new SaveChatSettingsRequest { Settings = current with { GpuLayers = original.GpuLayers } }, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Keeps a still copy of the waiting answer while the model loads: the copy taken at the highest progress up to 90 percent, final as
    /// soon as the meter has loaded a quarter of the layers or the load has ended (at most the given milliseconds). The copy then takes
    /// the answer's place; the live answer stays in the page, hidden and without its test ids, so the app keeps updating it while the copy
    /// is captured. Returns false when the meter (layer placement known) never showed.
    /// </summary>
    private const string FreezeWarmupScript = """
        timeout => new Promise(resolve => {
            const started = performance.now();
            let best = null, bestPercent = -1, live = null;
            const finish = () => {
                if (!best || !live) { resolve(false); return; }
                live.after(best);
                live.style.display = 'none';
                live.querySelectorAll('[data-testid]').forEach(e => e.removeAttribute('data-testid'));
                live.removeAttribute('data-testid');
                resolve(true);
            };
            const tick = () => {
                const article = [...document.querySelectorAll('article[data-testid=chat-answer]')]
                    .find(a => a.querySelector('[data-testid=chat-load-progress-bar-steps]'));
                if (article) {
                    live = article;
                    const percent = Number(article.querySelector('[data-testid=chat-load-progress]')?.getAttribute('data-percent') ?? -1);
                    if (percent > bestPercent && percent <= 90) { best = article.cloneNode(true); bestPercent = percent; }
                    if (bestPercent >= 25) { finish(); return; }
                } else if (best) {
                    finish();
                    return;
                }
                if (performance.now() - started > timeout) { finish(); return; }
                requestAnimationFrame(tick);
            };
            tick();
        })
        """;
}
