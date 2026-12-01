// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

/// <summary>
/// A section of Administration → Plugins or the plugin store that updates live: it listens to <see cref="PluginRuntime.StateChanged"/> (a
/// plugin installed, approved, revoked or removed, a re-scan, a licence, permissions, the active contributions, an extension-point selection,
/// from this page, another browser, the API or the CLI) and reloads through <see cref="OnPluginsChangedAsync"/> - no page reload needed.
/// Changes that arrive together are reloaded once (<see cref="Debounce"/>); the subscription ends when the component is disposed. Hosts
/// without a plugin runtime (some tests) never reload.
/// </summary>
public abstract class PluginLiveComponent : AppComponentBase
{
    /// <summary>Changes within this time are reloaded once.</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(250);

    [Inject] private IServiceProvider LiveServices { get; set; } = default!;

    private PluginRuntime? runtime;
    private int pending;
    private volatile bool stopped;

    /// <summary>How often this component reloaded after a change (tests and diagnostics).</summary>
    public int LiveReloads { get; private set; }

    /// <summary>The last change this component reloaded for.</summary>
    protected PluginStateChange? LastChange { get; private set; }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        if (runtime is not null) return;
        runtime = LiveServices.GetService<PluginRuntime>();
        if (runtime is not null) runtime.StateChanged += OnStateChanged;
    }

    /// <summary>Reloads what the component shows (called on the renderer's thread; the component renders afterwards).</summary>
    protected abstract Task OnPluginsChangedAsync();

    private void OnStateChanged(PluginStateChange change)
    {
        if (stopped) return;
        LastChange = change;
        // Several changes in a row (an approval activates the plugin and publishes its contributions): one reload after the last.
        if (Interlocked.Increment(ref pending) > 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Debounce, Aborted);
                Interlocked.Exchange(ref pending, 0);
                if (stopped) return;
                await InvokeAsync(async () =>
                {
                    if (stopped) return;
                    LiveReloads++;
                    await OnPluginsChangedAsync();
                    StateHasChanged();
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
                // The circuit ended while the reload was queued.
            }
        });
    }

    protected override void OnDispose()
    {
        stopped = true;
        if (runtime is not null) runtime.StateChanged -= OnStateChanged;
        base.OnDispose();
    }
}
