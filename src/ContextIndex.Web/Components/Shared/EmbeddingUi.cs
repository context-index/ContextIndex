// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>Localized texts of embedding model choices and project assignments (picker, projects tab, dialogs).</summary>
public static class EmbeddingUi
{
    /// <summary>The title of a choice: "Default (currently: …)" for the default, otherwise the profile or model name.</summary>
    public static string Title(IStringLocalizer localizer, EmbeddingModelChoice choice) =>
        choice.Kind == EmbeddingChoiceKind.Default
            ? string.IsNullOrEmpty(choice.DisplayName) ? localizer["EmbeddingChoiceDefaultNone"] : localizer["EmbeddingChoiceDefault", choice.DisplayName]
            : choice.DisplayName;

    /// <summary>"onnx · multilingual-e5-small · 384 dimensions".</summary>
    public static string Facts(IStringLocalizer localizer, EmbeddingModelChoice choice) =>
        string.IsNullOrEmpty(choice.Provider) ? "" : localizer["EmbeddingChoiceFacts", choice.Provider, choice.Model, Dimensions(localizer, choice.Dimensions)];

    public static string Dimensions(IStringLocalizer localizer, int dimensions) =>
        dimensions > 0 ? dimensions.ToString("N0", CultureInfo.CurrentCulture) : localizer["AutoDetect"];

    public static ModelRecommendation Recommendation(EmbeddingModelChoice choice) =>
        Enum.TryParse<ModelRecommendation>(choice.Recommendation, out var value) ? value : ModelRecommendation.None;

    /// <summary>The localized recommendation text of the choice's catalog model, or null.</summary>
    public static string? Advice(IStringLocalizer localizer, EmbeddingModelChoice choice)
    {
        if (choice.Catalog is not { } model) return null;
        var text = localizer[ModelAdvice.AdviceKey(model)];
        return text.ResourceNotFound ? null : text.Value;
    }

    /// <summary>Estimated time to embed <paramref name="chunks"/> passages at <paramref name="chunksPerSecond"/>; "unknown" without a rate.</summary>
    public static string Estimate(IStringLocalizer localizer, double? chunksPerSecond, long chunks) =>
        chunks <= 0 ? Durations.Estimate(localizer, TimeSpan.Zero)
        : chunksPerSecond is > 0 ? Durations.Estimate(localizer, TimeSpan.FromSeconds(chunks / chunksPerSecond.Value))
        : localizer["EstimateUnknown"];

    public static string Estimate(IStringLocalizer localizer, double? seconds) =>
        seconds is { } value ? Durations.Estimate(localizer, TimeSpan.FromSeconds(value)) : localizer["EstimateUnknown"];

    public static string Number(long value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
