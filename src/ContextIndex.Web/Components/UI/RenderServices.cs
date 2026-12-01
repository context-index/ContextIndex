// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// Optional services read by renders, resolved once when a component is initialized.
/// </summary>
/// <remarks>
/// A Blazor circuit can outlive its host: disconnected circuits are kept for a while (also across the in-process restart after the first-run
/// database choice, and in test processes that start many hosts). When the host stops it disposes its services first and tears the remaining
/// circuits down afterwards; the teardown renders again (the head outlet renders the previous page title, timers and events still fire). A
/// render that resolves a service then gets <see cref="ObjectDisposedException"/> from the disposed provider, which the renderer logs and which
/// ends the circuit with an error. So components resolve optional services in <c>OnInitialized</c> (while the host runs) through
/// <see cref="Optional{T}"/>, and their renders only read what was resolved.
/// </remarks>
internal static class RenderServices
{
    /// <summary>The service, or null when it is not registered (component tests, hosts without it) or the provider was disposed.</summary>
    public static T? Optional<T>(IServiceProvider services) where T : class
    {
        try
        {
            return services.GetService(typeof(T)) as T;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>The branding for a render: the built-in brand without a branding service or when reading it fails (never throws).</summary>
    public static EffectiveBranding Branding(BrandingService? branding)
    {
        if (branding is null) return EffectiveBranding.Default;
        try
        {
            return branding.Current;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return EffectiveBranding.Default;
        }
    }
}
