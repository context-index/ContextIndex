// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.Versioning;

namespace ContextIndex.Infrastructure.Hosting;

/// <summary>
/// How the tray icon of <c>contextindex tray</c> stops the web host it supervises: a named Windows event of the user's session that the host
/// waits for and then shuts down like on Ctrl+C. The name travels in an environment variable and is only accepted in the generated form.
/// </summary>
public static class HostStopSignal
{
    public const string EnvironmentVariable = "CONTEXTINDEX_TRAY_STOP_EVENT";

    private const string Prefix = @"Local\ContextIndex-host-stop-";

    public static string NewName() => Prefix + Guid.NewGuid().ToString("n");

    /// <summary>The event name rebuilt from the fixed prefix and the checked hex part, or null for anything else.</summary>
    public static string? Parse(string? value)
    {
        if (value is null || value.Length != Prefix.Length + 32 || !value.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var id = value[Prefix.Length..];
        return id.All(char.IsAsciiHexDigitLower) ? Prefix + id : null;
    }

    /// <summary>Calls <paramref name="stop"/> once when the event is set; disposing ends the wait.</summary>
    [SupportedOSPlatform("windows")]
    public static IDisposable Register(string name, Action stop)
    {
        var handle = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        var wait = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => stop(), null, Timeout.Infinite, executeOnlyOnce: true);
        return new Registration(handle, wait);
    }

    private sealed class Registration(EventWaitHandle handle, RegisteredWaitHandle wait) : IDisposable
    {
        public void Dispose()
        {
            wait.Unregister(null);
            handle.Dispose();
        }
    }
}
