// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Web.Components.Shared.Embeddings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The host's reasons for a device of a device pool (<see cref="EmbeddingPoolReasons"/>): every English text is read back as its code and
/// values, also one the run history cut short, and the web UI has a translation of each; texts of plugins and runtimes stay as they are.
/// </summary>
public sealed class EmbeddingPoolReasonsTests : IAsyncDisposable
{
    private const string Device = "AMD Radeon 890M Graphics";
    private readonly BunitContext context = TestHost.Create();

    private IStringLocalizer<SharedResource> L => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    public static TheoryData<string> Codes => [.. EmbeddingPoolReasons.Codes];

    /// <summary>A reason of a code with values (a failure while a device worked starts with its name).</summary>
    private static (string Text, string[] Values) Sample(string code)
    {
        string[] values = code == EmbeddingPoolReasons.DeviceFailed ? [Device, "device removed"] : ["first-7", "second-8", "third-9"];
        var arity = EmbeddingPoolReasons.Describe(code, "\u0001", "\u0001", "\u0001").Count(c => c == '\u0001');
        return (EmbeddingPoolReasons.Describe(code, [.. values]), [.. values.Take(arity)]);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_reason_is_read_back_from_its_english_text(string code)
    {
        var (text, values) = Sample(code);
        var read = EmbeddingPoolReasons.Parse(text, Device);
        Assert.NotNull(read);
        Assert.Equal(code, read.Code);
        Assert.Equal(values, read.Arguments);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_reason_has_a_translation(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var (text, _) = Sample(code);
        var change = code.StartsWith("change-", StringComparison.Ordinal);
        // In English the UI shows the host's text (the changes inside a paused reason have the wording of the vector space card).
        if (!change && code != EmbeddingPoolReasons.NotMeasured) Assert.Equal(text, EmbeddingHardwareUi.PoolReason(L, text, Device));
        if (change || code == EmbeddingPoolReasons.NotMeasured)
            text = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PausedDrifted, "CPU", text, "0.9");
        foreach (var culture in (string[])["ar", "de", "el", "es", "fr", "it", "pt", "tr"])
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var shown = EmbeddingHardwareUi.PoolReason(L, text, Device);
            Assert.NotEqual(text, shown);
            if (change || code == EmbeddingPoolReasons.NotMeasured) Assert.DoesNotContain(Sample(code).Text, shown, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_paused_reason_the_run_history_cut_short_is_still_read()
    {
        var text = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PausedOtherVectors, "GPU " + new string('a', 60), "GPU " + new string('b', 60), "0.9812");
        var clipped = text[..(text.Length - 20)] + "…";
        var read = EmbeddingPoolReasons.Parse(clipped);
        Assert.Equal(EmbeddingPoolReasons.PausedOtherVectors, read!.Code);
        Assert.Equal("0.9812", read.Arguments[2]);
        Assert.Equal(EmbeddingPoolReasons.LoadFailed, EmbeddingPoolReasons.CodeOf("loading the model failed: " + new string('x', 200) + "…"));
    }

    [Theory]
    [InlineData("too slow for this model")]
    [InlineData("Another device failed: not this one")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_texts_stay_as_they_are(string? text)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        Assert.Null(EmbeddingPoolReasons.CodeOf(text, Device));
        Assert.Equal(text ?? "", EmbeddingHardwareUi.PoolReason(L, text, Device));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
