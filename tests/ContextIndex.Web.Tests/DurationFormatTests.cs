// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Durations in the UI language (bug 104: "29m 56s" in English units on the Arabic UI): the one shared formatter with compact units from
/// the resources and the numbers of the formatting culture (Latin digits in Arabic), on the AI models card and elsewhere.
/// </summary>
public sealed class DurationFormatTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    private static void Use(string code)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(code);
        CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);
    }

    /// <summary>Per language: 2 h 5 min, 29 min 56 s, 4.2 s, a latency of 850 ms and of 1234 ms, an estimate below one minute.</summary>
    public static TheoryData<string, string, string, string, string, string, string> Expected() => new()
    {
        { "en", "2h 05m", "29m 56s", "4.2s", "850 ms", "1.2 s", "< 1m" },
        { "de", "2 h 05 min", "29 min 56 s", "4,2 s", "850 ms", "1,2 s", "< 1 min" },
        { "fr", "2 h 05 min", "29 min 56 s", "4,2 s", "850 ms", "1,2 s", "< 1 min" },
        { "es", "2 h 05 min", "29 min 56 s", "4,2 s", "850 ms", "1,2 s", "< 1 min" },
        { "it", "2 h 05 min", "29 min 56 s", "4,2 s", "850 ms", "1,2 s", "< 1 min" },
        { "pt", "2 h 05 min", "29 min 56 s", "4,2 s", "850 ms", "1,2 s", "< 1 min" },
        { "tr", "2 sa 05 dk", "29 dk 56 sn", "4,2 sn", "850 ms", "1,2 sn", "< 1 dk" },
        { "el", "2 ώρ. 05 λεπ.", "29 λεπ. 56 δευτ.", "4,2 δευτ.", "850 ms", "1,2 δευτ.", "< 1 λεπ." },
        { "ar", "2 س 05 د", "29 د 56 ث", "4.2 ث", "850 مللي ث", "1.2 ث", "أقل من دقيقة" },
    };

    [Theory]
    [MemberData(nameof(Expected))]
    public void Durations_use_the_units_of_the_ui_language_in_compact_form(string code, string hours, string minutes, string seconds, string ms, string latency,
        string underMinute)
    {
        Use(code);
        Assert.Equal(hours, Durations.Format(L, 2 * 3600 + 5 * 60 + 12));
        Assert.Equal(minutes, Durations.Format(L, 29 * 60 + 56));
        Assert.Equal(seconds, Durations.Format(L, 4.2));
        Assert.Equal(ms, Durations.Milliseconds(L, 850));
        Assert.Equal(latency, Durations.Milliseconds(L, 1234));
        Assert.Equal(underMinute, Durations.Estimate(L, TimeSpan.FromSeconds(20)));
        // Estimates are rounded up to whole minutes; unknown values are "–" in every language.
        Assert.Equal(Durations.Format(L, 30 * 60), Durations.Estimate(L, TimeSpan.FromSeconds(29 * 60 + 1)));
        Assert.Equal("–", Durations.Format(L, null));
        Assert.Equal("–", Durations.Milliseconds(L, null));
        if (code != "en")
        {
            // No English unit is left next to a number ("29m", "56s", "4.2s").
            Assert.DoesNotMatch(@"\d(h|m|s)\b", hours + minutes + seconds);
        }
    }

    [Fact]
    public void Arabic_durations_keep_latin_digits_like_every_other_number_of_the_arabic_ui()
    {
        Use("ar");
        var texts = new[] { Durations.Format(L, 29 * 60 + 56), Durations.Format(L, 26 * 3600), Durations.Format(L, 0.4), Durations.Milliseconds(L, 12_345) };
        Assert.Equal(["29 د 56 ث", "26 س 00 د", "0.4 ث", "12 ث"], texts);
        foreach (var text in texts) Assert.DoesNotMatch("[٠-٩۰-۹٫٬]|[A-Za-z]", text);
    }

    [Fact]
    public void The_ai_models_card_shows_loaded_for_idle_and_unloads_in_in_arabic_units()
    {
        Use("ar");
        var now = new DateTimeOffset(2026, 11, 21, 14, 0, 0, TimeSpan.Zero);
        var model = new ModelRuntimeStatus
        {
            Ref = "local:qwen3-4b", DisplayName = "Qwen3 4B", Provider = "local", Resident = true, State = ModelRuntimeStates.Ready, MaxParallel = 1,
            LoadedAt = now.AddMinutes(-29).AddSeconds(-56), LastUsedAt = now.AddMinutes(-3), UptimeSeconds = 29 * 60 + 56, IdleSeconds = 180, IdleUnloadMinutes = 30,
            UnloadAt = now.AddMinutes(27), Memory = new ModelMemoryEstimate(3L << 30, 0, 600L << 20, 1),
        };
        var status = new ChatRuntimeStatus { GeneratedAt = now, TimeZoneId = "UTC", TimeZoneName = "UTC", MaxConcurrent = 1, ContextLength = 8192, Models = [model] };
        var cut = context.Render<ModelRuntimePanel>(p => p.Add(s => s.Status, status));

        var uptime = One(cut, "[data-testid=runtime-uptime]").TextContent;
        Assert.Contains("29 د 56 ث", uptime, StringComparison.Ordinal);
        Assert.Contains("خامل 3 د 00 ث", uptime, StringComparison.Ordinal);
        Assert.Contains("يُلغى تحميله خلال 27 د 00 ث", One(cut, "[data-testid=runtime-unload]").TextContent, StringComparison.Ordinal);
        // 8192 takes the singular accusative of 11–99 (by its last two digits): «8192 وحدةً نصيةً».
        Assert.Contains("عند 8192 وحدةً نصيةً", One(cut, "[data-testid=runtime-per-chat]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\d+(h|m|s)\b", uptime + One(cut, "[data-testid=runtime-unload]").TextContent);
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
