// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Chat;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Changes one model's own runtime settings in the settings draft.</summary>
public static class ModelRuntimeOverrides
{
    /// <summary>The runtime settings with <paramref name="value"/> as the model's own settings (an empty value removes the model's entry).</summary>
    public static ChatRuntimeSettings With(ChatRuntimeSettings runtime, string model, ModelRuntimeOverride value)
    {
        var map = new Dictionary<string, ModelRuntimeOverride>(runtime.Models, StringComparer.Ordinal);
        if (value.IsEmpty) map.Remove(model);
        else map[model] = value;
        return runtime with { Models = map };
    }
}
