// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>
/// The ids of the model runtime settings on <c>/admin/ai-models</c> (<see cref="RuntimeSettingsFields"/>), for links that scroll to and focus
/// the exact field: on the page itself an in-page fragment (<c>#id</c>, handled by <c>ci.goToFragment</c>, which works with
/// <c>&lt;base href="/"&gt;</c>); from other pages <c>/admin/ai-models#id</c> (the page focuses the field once it has loaded). A model's own
/// fields are in its editor dialog: the page opens the editor and focuses the field there.
/// </summary>
public static class RuntimeSettingAnchors
{
    public const string Page = "/admin/ai-models";
    public const string DefaultParallel = "ai-rt-default-parallel-input";
    public const string EnergySwitch = "ai-rt-energy-input";
    public const string IdleMinutes = "ai-rt-idle-input";
    /// <summary>"Unload idle models to make room".</summary>
    public const string MakeRoom = "ai-rt-make-room-input";

    /// <summary>A model's own parallel chats.</summary>
    public static string ModelParallel(string model) => "ai-rt-model-parallel-" + Slug(model);

    /// <summary>A model's own idle timeout.</summary>
    public static string ModelIdle(string model) => "ai-rt-model-idle-" + Slug(model);

    /// <summary>A model's "never unload".</summary>
    public static string ModelNever(string model) => "ai-rt-model-never-" + Slug(model);

    /// <summary>A model's own device (automatic, CPU only, a GPU).</summary>
    public static string ModelDevice(string model) => "ai-rt-model-device-" + Slug(model);

    /// <summary>A model's placement strategy (built-in or a plugin's).</summary>
    public static string ModelStrategy(string model) => "ai-rt-model-strategy-" + Slug(model);

    /// <summary>The field that sets a model's parallel chats now: its own value when it has one, else the default for all models.</summary>
    public static string Parallel(string model, bool own) => own ? ModelParallel(model) : DefaultParallel;

    /// <summary>A link on the settings page itself.</summary>
    public static string InPage(string id) => "#" + id;

    /// <summary>A link from another page.</summary>
    public static string FromElsewhere(string id) => Page + "#" + id;

    /// <summary>Lower-case letters and digits; anything else becomes "-" (model references contain ":" and "/").</summary>
    public static string Slug(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.ToLowerInvariant()) builder.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        return builder.ToString();
    }

    /// <summary>A field of one model's own settings (in the model's editor dialog, not on the page itself).</summary>
    public static bool IsModelField(string? id) => id is not null && id.StartsWith("ai-rt-model-", StringComparison.Ordinal);

    /// <summary>The model whose own field <paramref name="id"/> is (null: none of <paramref name="models"/>).</summary>
    public static string? ModelOf(string? id, IEnumerable<string> models) =>
        IsModelField(id) ? models.FirstOrDefault(m => id == ModelParallel(m) || id == ModelIdle(m) || id == ModelNever(m) || id == ModelDevice(m) || id == ModelStrategy(m)) : null;

    /// <summary>The id of a fragment that belongs to the runtime settings (others are ignored by the page's focus-after-load).</summary>
    public static bool IsRuntimeField(string? id) => id is { Length: > 6 } && id.StartsWith("ai-rt-", StringComparison.Ordinal);
}
