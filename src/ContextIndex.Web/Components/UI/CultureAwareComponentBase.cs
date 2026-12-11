// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// The cultures of a circuit (the UI language and the formats), captured when a component is created, and applied to work that a
/// background thread hands to the component's dispatcher.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CultureInfo.CurrentCulture"/> and <see cref="CultureInfo.CurrentUICulture"/> flow with the execution context. Blazor's
/// dispatcher runs <c>InvokeAsync</c> work with the execution context of the caller (or inline on the caller's thread when the
/// circuit is idle). An event raised by a background thread (the indexer's progress, the system sampler, a download, another user's
/// settings change, a timer) therefore renders the page with that thread's culture: the server's language and time format instead
/// of the user's ("1:02 PM" instead of "13:01", English text on an Arabic page), and the layout moves with the text lengths.
/// </para>
/// <para>
/// Blazor offers no hook for a circuit-wide fix (the dispatcher cannot be replaced, and circuit handlers only see inbound browser
/// activity), so components apply the captured cultures themselves: <see cref="CultureAwareComponentBase"/> and
/// <see cref="CultureAwareLayoutComponentBase"/> do it in every <c>InvokeAsync</c>.
/// </para>
/// </remarks>
public sealed class CircuitCulture
{
    private CircuitCulture(CultureInfo culture, CultureInfo uiCulture)
    {
        Culture = culture;
        UiCulture = uiCulture;
    }

    /// <summary>The formats (numbers, dates, times).</summary>
    public CultureInfo Culture { get; }

    /// <summary>The UI language (resources).</summary>
    public CultureInfo UiCulture { get; }

    /// <summary>The cultures of the current execution context (call on the circuit's dispatcher: component creation, lifecycle, UI events).</summary>
    public static CircuitCulture Capture() => new(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

    /// <summary>
    /// Runs synchronous work with the circuit's cultures and restores the caller's afterwards: the dispatcher may run it inline on the
    /// background thread that raised the event, which must keep its own culture.
    /// </summary>
    public void Run(Action work)
    {
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        Apply();
        try
        {
            work();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    /// <summary>
    /// Runs asynchronous work with the circuit's cultures, also after its awaits. The change stays inside this async method: its
    /// caller's execution context (a background thread) is restored when the method yields or returns.
    /// </summary>
    public async Task RunAsync(Func<Task> work)
    {
        Apply();
        await work();
    }

    /// <summary><see cref="Run"/> as a delegate for <c>InvokeAsync</c>.</summary>
    public Action Wrap(Action work) => () => Run(work);

    /// <summary><see cref="RunAsync"/> as a delegate for <c>InvokeAsync</c>.</summary>
    public Func<Task> Wrap(Func<Task> work) => () => RunAsync(work);

    private void Apply()
    {
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = UiCulture;
    }
}

/// <summary>
/// A component whose <c>InvokeAsync</c> renders with the circuit's cultures (see <see cref="CircuitCulture"/>): live updates from
/// events, pollers and background work keep the user's language and formats. Components that re-render from such callbacks derive
/// from it (pages do through <see cref="Shared.AppComponentBase"/>).
/// </summary>
public abstract class CultureAwareComponentBase : ComponentBase
{
    /// <summary>The circuit's cultures, captured when the renderer creates the component (on the circuit's dispatcher).</summary>
    protected CircuitCulture CircuitCulture { get; } = CircuitCulture.Capture();

    /// <summary>Runs <paramref name="workItem"/> on the component's dispatcher with the circuit's cultures.</summary>
    protected new Task InvokeAsync(Action workItem) => base.InvokeAsync(CircuitCulture.Wrap(workItem));

    /// <summary>Runs <paramref name="workItem"/> on the component's dispatcher with the circuit's cultures.</summary>
    protected new Task InvokeAsync(Func<Task> workItem) => base.InvokeAsync(CircuitCulture.Wrap(workItem));
}

/// <summary>A layout (a <c>Body</c> parameter, like <see cref="LayoutComponentBase"/>) with <see cref="CultureAwareComponentBase"/>'s <c>InvokeAsync</c>.</summary>
public abstract class CultureAwareLayoutComponentBase : CultureAwareComponentBase
{
    /// <summary>The content to render inside the layout.</summary>
    [Parameter] public RenderFragment? Body { get; set; }
}
