// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Net;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class AccelerationPackSuggestions : IDisposable
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    /// <summary>The AI models settings (chat) instead of the Hardware tab of the embedding models: only the stable ids differ.</summary>
    [Parameter]
    public bool Chat { get; set; }

    /// <summary>Changes when the hardware was detected again (the panel's overview): the suggestions are looked up again.</summary>
    [Parameter]
    public object? Version { get; set; }

    private readonly CancellationTokenSource lifetime = new();
    private AccelerationPackSuggestionList? list;
    private object? loadedFor;
    private bool loaded;

    protected override async Task OnParametersSetAsync()
    {
        if (this.loaded && ReferenceEquals(this.loadedFor, this.Version)) return;
        this.loaded = true;
        this.loadedFor = this.Version;
        await LoadAsync();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (this.list is not { } current || this.Services.GetService<AccelerationPackSuggestionUsage>() is not { } usage) return;
        foreach (var suggestion in current.Suggestions) usage.Shown(suggestion);
    }

    private async Task LoadAsync()
    {
        try
        {
            var result = await Run((suggestions, scope, token) => suggestions.ListAsync(scope, token));
            if (result is not null) this.list = result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            // A suggestion is never worth an error on the page.
            this.list = null;
        }
    }

    private async Task<T?> Run<T>(Func<IAccelerationPackSuggestions, AccessScope, CancellationToken, Task<T>> action)
    {
        if (this.Services.GetService<UiSession>() is not { } session) return default;
        var token = this.lifetime.Token;
        var scope = await session.GetScopeAsync(token);
        await using var services = this.Services.CreateAsyncScope();
        return services.ServiceProvider.GetService<IAccelerationPackSuggestions>() is { } suggestions ? await action(suggestions, scope, token) : default;
    }

    private async Task DismissAsync(AccelerationPackSuggestion suggestion, bool forever)
    {
        try { await Run<bool>(async (suggestions, scope, token) => { await suggestions.DismissAsync(scope, suggestion.Key, forever, token); return true; }); }
        catch (NotFoundException) { /* the machine changed meanwhile: the list below is current */ }
        await LoadAsync();
    }

    private async Task ResetAsync()
    {
        await Run<bool>(async (suggestions, scope, token) => { await suggestions.ResetAsync(scope, token); return true; });
        await LoadAsync();
    }

    private void InstallClicked(AccelerationPackSuggestion suggestion) => this.Services.GetService<AccelerationPackSuggestionUsage>()?.InstallClicked(suggestion);

    private void DocsClicked() => this.Services.GetService<AccelerationPackSuggestionUsage>()?.DocsClicked();

    /// <summary>The pack's page of the documentation site (its guide, else the plugin store page); null without a documentation address.</summary>
    private string? GuideLink(AccelerationPackSuggestion suggestion)
    {
        var documentation = this.Services.GetService<ContextIndexOptions>()?.Documentation;
        return DocumentationLinks.For(documentation?.BaseUrl,
            "admin/plugins/store?plugin=" + Uri.EscapeDataString(suggestion.PluginId), CultureInfo.CurrentUICulture, documentation?.ResolveVersion());
    }

    /// <summary>The sentence of the suggestion; the device and the pack are isolated (<c>bdi</c>) so that Latin names stay intact in right-to-left text.</summary>
    private MarkupString Message(AccelerationPackSuggestion suggestion)
    {
        var key = suggestion.Action switch
        {
            AccelerationPackActions.Activate => "AccPackSuggestActivate",
            AccelerationPackActions.Docs => "AccPackSuggestDocs",
            _ => "AccPackSuggestInstall",
        };
        return new MarkupString(this.L[key, Isolated(suggestion.DeviceName), Isolated(suggestion.PackName)].Value);
    }

    private static string Isolated(string text) => "<bdi>" + WebUtility.HtmlEncode(text) + "</bdi>";

    public void Dispose()
    {
        this.lifetime.Cancel();
        this.lifetime.Dispose();
    }
}
