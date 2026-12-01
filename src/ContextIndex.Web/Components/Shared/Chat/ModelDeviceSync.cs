// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Keeps the settings form's draft in step with a model's device changed on its card or by another administrator.</summary>
public static class ModelDeviceSync
{
    /// <summary>
    /// The draft with every model's device that changed between <paramref name="before"/> and <paramref name="stored"/>, unless the draft's
    /// value of that model was edited (differs from <paramref name="before"/>): then the administrator's unsaved choice stays. All other
    /// values of the draft stay as they are.
    /// </summary>
    public static ChatSettings Merge(ChatSettings draft, ChatSettings before, ChatSettings stored)
    {
        Dictionary<string, ModelRuntimeOverride>? models = null;
        foreach (var key in before.Runtime.Models.Keys.Concat(stored.Runtime.Models.Keys).Distinct(StringComparer.Ordinal))
        {
            var old = before.Runtime.For(key);
            var now = stored.Runtime.For(key);
            if (old.Device == now.Device && old.DeviceName == now.DeviceName) continue;
            var mine = draft.Runtime.For(key);
            if (mine.Device != old.Device || mine.DeviceName != old.DeviceName) continue;
            models ??= new Dictionary<string, ModelRuntimeOverride>(draft.Runtime.Models, StringComparer.Ordinal);
            var next = mine with { Device = now.Device, DeviceName = now.DeviceName };
            if (next.IsEmpty) models.Remove(key);
            else models[key] = next;
        }
        return models is null ? draft : draft with { Runtime = draft.Runtime with { Models = models } };
    }
}
