// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using Bunit;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Page titles (developer guide, design system: page titles): every page sets its browser tab title with <see cref="BrandedPageTitle"/>,
/// which appends the product name: ContextIndex, or the name of the branding plugin (white label).
/// </summary>
public sealed partial class PageTitleTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public PageTitleTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    [Fact]
    public void Every_page_sets_its_title_with_the_branded_component_and_none_names_the_product_itself()
    {
        var components = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components");
        var offenders = new List<string>();
        var untitled = new List<string>();
        foreach (var file in Directory.EnumerateFiles(components, "*.razor", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(components, file);
            var text = File.ReadAllText(file);
            if (Path.GetFileName(file) != "BrandedPageTitle.razor" && PageTitleElement().IsMatch(text)) offenders.Add(name);
            if (text.Contains("· ContextIndex", StringComparison.Ordinal)) offenders.Add(name + " (fixed product name)");
            if (PageDirective().IsMatch(text) && !text.Contains("<BrandedPageTitle>", StringComparison.Ordinal)) untitled.Add(name);
        }
        Assert.True(offenders.Count == 0, "Use <BrandedPageTitle> instead of <PageTitle>:\n" + string.Join("\n", offenders));
        Assert.True(untitled.Count == 0, "Pages without a title:\n" + string.Join("\n", untitled));
    }

    [Fact]
    public void Without_branding_the_title_ends_in_contextindex()
    {
        var cut = context.Render(b =>
        {
            b.OpenComponent<HeadOutlet>(0);
            b.CloseComponent();
            b.OpenComponent<BrandedPageTitle>(1);
            b.AddAttribute(2, nameof(BrandedPageTitle.ChildContent), (Microsoft.AspNetCore.Components.RenderFragment)(t => t.AddContent(0, "Plugins")));
            b.CloseComponent();
        });
        cut.WaitForAssertion(() => Assert.Contains("<title>Plugins · ContextIndex</title>", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void With_a_branding_plugin_the_title_ends_in_its_product_name()
    {
        context.Services.AddSingleton(new BrandingService(new Branded("Acme Knowledge")));
        var cut = context.Render(b =>
        {
            b.OpenComponent<HeadOutlet>(0);
            b.CloseComponent();
            b.OpenComponent<BrandedPageTitle>(1);
            b.AddAttribute(2, nameof(BrandedPageTitle.ChildContent), (Microsoft.AspNetCore.Components.RenderFragment)(t => t.AddContent(0, "Plugins")));
            b.CloseComponent();
        });
        cut.WaitForAssertion(() => Assert.Contains("<title>Plugins · Acme Knowledge</title>", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("ContextIndex", cut.Markup, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"<PageTitle\b")]
    private static partial Regex PageTitleElement();

    [GeneratedRegex(@"^@page\s", RegexOptions.Multiline)]
    private static partial Regex PageDirective();

    /// <summary>A resolver whose branding point is served by a provider with a product name.</summary>
    private sealed class Branded(string productName) : IExtensionPointResolver, IBrandingProvider
    {
        public string Id => "brand";
        public string DisplayName => "Test brand";
        public BrandingProfile GetBranding() => new() { ProductName = productName };

        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension =>
            point == PluginExtensionPoints.Branding && this is T extension ? new ActiveExtension<T>("acme.brand/brand", "acme.brand", "Acme", "1.0.0", extension) : null;

        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension => [];
        public void ReportFallback(string point, string key, string reason) { }
    }
}
