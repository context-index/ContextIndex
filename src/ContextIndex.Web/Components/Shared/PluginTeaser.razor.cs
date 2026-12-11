// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Shared;

public partial class PluginTeaser : IDisposable
{
    [Parameter, EditorRequired]
    public string SectionId { get; set; } = "";
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private readonly CancellationTokenSource lifetime = new();
    private readonly HashSet<string> shown = [];
    private readonly List<(PluginCatalogImage Image, string Data)> images = [];
    private IReadOnlyList<PluginSectionOffer> offers = [];
    private PluginSectionOffer? selected;
    private string? section;
    private PluginTeaserNotifications? notifications;

    protected override void OnInitialized()
    {
        this.notifications = this.Services.GetService<PluginTeaserNotifications>();
        if (this.notifications is not null) this.notifications.Dismissed += OnDismissed;
    }

    private void OnDismissed(string pluginId)
    {
        if (!this.offers.Any(offer => offer.Id == pluginId)) return;
        _ = InvokeAsync(() =>
        {
            this.offers = this.offers.Where(offer => offer.Id != pluginId).ToList();
            if (this.selected?.Id == pluginId) this.selected = null;
            StateHasChanged();
        });
    }

    private static string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    protected override async Task OnParametersSetAsync()
    {
        if (this.section == this.SectionId) return;
        this.section = this.SectionId;
        this.offers = [];
        this.selected = null;
        this.shown.Clear();
        if (this.Services.GetService<ContextIndexOptions>()?.Commerce.Enabled != true ||
            this.Services.GetService<UiSession>() is not { } session) return;
        var token = this.lifetime.Token;
        var sectionId = this.SectionId;
        var caller = await session.GetScopeAsync(token);
        await using var scope = this.Services.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IPluginOffers>() is not { } provider) return;
        var result = await provider.ForSectionAsync(caller, sectionId, token);
        if (this.section == sectionId) this.offers = result;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        foreach (var offer in this.offers)
            if (this.shown.Add(offer.Id)) Count("plugins.teaser.shown");
    }

    private async Task OpenAsync(PluginSectionOffer offer)
    {
        this.images.Clear();
        this.selected = offer;
        Count("plugins.teaser.opened");
        if (offer.Logo is null && offer.Screenshots.Count == 0) return;
        var loader = this.Services.GetRequiredService<PluginCatalogImages>();
        var hosts = PluginCatalogImages.AllowedHosts(offer.CatalogOrigin, null);
        var token = this.lifetime.Token;
        foreach (var image in offer.Screenshots.Prepend(offer.Logo).OfType<PluginCatalogImage>().Take(8))
        {
            var data = await loader.LoadAsync(image, hosts, image == offer.Logo, token);
            if (this.selected != offer) return;
            if (data is not null) this.images.Add((image, data));
        }
    }

    private async Task DismissAsync(PluginSectionOffer offer)
    {
        var token = this.lifetime.Token;
        var caller = await this.Services.GetRequiredService<UiSession>().GetScopeAsync(token);
        await using var scope = this.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPluginOffers>().DismissAsync(caller, offer.Id, token);
        OnDismissed(offer.Id);
        this.notifications?.NotifyDismissed(offer.Id);
    }

    private void Close(bool open)
    {
        if (!open) this.selected = null;
    }

    private void StoreClicked() => Count("plugins.teaser.store-clicked");

    private void Count(string key) => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, key);

    public void Dispose()
    {
        if (this.notifications is not null) this.notifications.Dismissed -= OnDismissed;
        this.lifetime.Cancel();
        this.lifetime.Dispose();
    }
}
