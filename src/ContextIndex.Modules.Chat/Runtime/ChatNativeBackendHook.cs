// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// The process-wide hook through which the native llama.cpp setup asks the execution provider pack (<c>execution-providers</c> extension
/// point) for another build, once per process before the first chat model loads (set by the host; null: Vulkan or the CPU).
/// </summary>
public static class ChatNativeBackendHook
{
    public static Func<ChatNativeBackend?>? Selector { get; set; }

    public static Func<IReadOnlyList<GpuDevice>>? DeviceProbe { get; set; }

    public static IReadOnlyList<GpuDevice> Devices()
    {
        try { return DeviceProbe?.Invoke() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    public static ChatNativeBackend? Select()
    {
        try { return Selector?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
