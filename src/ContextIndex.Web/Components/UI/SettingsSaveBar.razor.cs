// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Usage;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

public partial class SettingsSaveBar
{
    [Parameter]
    public bool SaveDisabled { get; set; }

    [Parameter]
    public string? SaveLabel { get; set; }

    [Parameter, EditorRequired]
    public string UiId { get; set; } = default!;

    [Parameter]
    public bool GuardTabChanges { get; set; }

    [Parameter]
    public bool Dirty { get; set; }

    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public int ErrorCount { get; set; }

    [Parameter]
    public string SummaryId { get; set; } = "settings-errors";

    [Parameter]
    public string? SaveId { get; set; }

    [Parameter]
    public string? DiscardId { get; set; }

    [Parameter]
    public string? SaveTestId { get; set; }

    [Parameter, EditorRequired]
    public EventCallback Save { get; set; }

    [Parameter, EditorRequired]
    public EventCallback Discard { get; set; }

    [Parameter]
    public Func<bool>? AllowLeave { get; set; }

    [Inject]
    private ConfirmService Confirm { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private async Task ConfirmLeaveAsync(LocationChangingContext context)
    {
        if (this.AllowLeave?.Invoke() == true) return;
        var target = this.Navigation.ToAbsoluteUri(context.TargetLocation);
        var current = this.Navigation.ToAbsoluteUri(this.Navigation.Uri);
        var samePage = target.AbsolutePath == current.AbsolutePath;
        if (samePage && (!this.GuardTabChanges || target == current && target.Fragment == current.Fragment)) return;

        if (!await this.Confirm.AskToLeaveAsync(context.CancellationToken, this.L["UnsavedChanges"], this.L["LeaveWithUnsavedChanges"], this.L["LeaveWithoutSaving"], this.L["StayOnPage"]))
            context.PreventNavigation();
        else if (samePage && !context.CancellationToken.IsCancellationRequested)
            await this.Discard.InvokeAsync();
    }

    [Parameter]
    public bool Submit { get; set; }

    [Parameter]
    public string? ErrorContainerId { get; set; }

    private bool shown;

    /// <summary>
    /// The bar leaves the page when its draft is saved or discarded, and with it the button that had the focus: the focus goes back to where
    /// the user was before (WCAG 2.4.3; js/ci.js, form.restoreFocus).
    /// </summary>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var left = this.shown && !this.Dirty;
        this.shown = this.Dirty;
        if (!left) return;
        try
        {
            await this.JS.InvokeVoidAsync("ci.form.restoreFocus");
        }
        catch (JSDisconnectedException)
        {
            // The circuit closed before the focus could be restored.
        }
    }

    private Task SaveClickedAsync() => this.Submit ? Task.CompletedTask : this.Save.InvokeAsync();

    private async Task DiscardAsync()
    {
        await this.Discard.InvokeAsync();
        this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "settings.draft.discard");
    }

    private async Task FocusErrorsAsync()
    {
        try
        {
            if (this.ErrorContainerId is not null && await this.JS.InvokeAsync<bool>("ci.form.focusFirstInvalid", this.ErrorContainerId) ||
                await this.JS.InvokeAsync<bool>("ci.form.focusField", this.SummaryId))
                this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "settings.draft.show-errors");
        }
        catch (JSDisconnectedException)
        {
            // The circuit closed before focus reached the summary.
        }
    }
}
