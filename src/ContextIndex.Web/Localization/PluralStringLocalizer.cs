// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Localization;

/// <summary>
/// The resource localizer of the UI with plural support: <c>L["ProjectCount", n]</c> formats resources that contain plural arguments
/// (<see cref="PluralFormat"/>) with the plural rules of the UI language; other resources are formatted exactly as by
/// <see cref="StringLocalizer{TResourceSource}"/>.
/// </summary>
public sealed class PluralStringLocalizer<TResourceSource>(IStringLocalizerFactory factory) : IStringLocalizer<TResourceSource>
{
    private readonly IStringLocalizer inner = factory.Create(typeof(TResourceSource));

    public LocalizedString this[string name] => inner[name];

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var text = inner[name];
            if (text.ResourceNotFound || !PluralFormat.HasPlural(text.Value)) return inner[name, arguments];
            var value = PluralFormat.Format(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture.Name, text.Value, arguments);
            return new LocalizedString(name, value, resourceNotFound: false, searchedLocation: text.SearchedLocation);
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => inner.GetAllStrings(includeParentCultures);
}

public static class UiLocalizationServiceCollectionExtensions
{
    /// <summary>Resource localization of the UI (<c>Resources/*.resx</c>) with plural-aware formatting (<see cref="PluralStringLocalizer{T}"/>).</summary>
    public static IServiceCollection AddUiLocalization(this IServiceCollection services)
    {
        services.AddLocalization(o => o.ResourcesPath = "Resources");
        services.Replace(ServiceDescriptor.Transient(typeof(IStringLocalizer<>), typeof(PluralStringLocalizer<>)));
        return services;
    }
}
