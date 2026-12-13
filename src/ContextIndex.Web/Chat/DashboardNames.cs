// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.QuickSearch;

namespace ContextIndex.Web.Chat;

/// <summary>
/// The localized names of the dashboard's pages (<see cref="NavCatalog"/>) and settings (<see cref="QuickSearchCatalog.Settings"/>), by which
/// the chat recognizes questions about the dashboard.
/// </summary>
public sealed class DashboardNames : IDashboardNames
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> cache = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Names(string language) => cache.GetOrAdd(UiLanguages.Find(language)?.Code ?? UiLanguages.DefaultCode, static code =>
    {
        var culture = code == UiLanguages.DefaultCode ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(code);
        return NavCatalog.Sections.SelectMany(s => s.Entries).Select(e => e.LabelKey)
            .Concat(QuickSearchCatalog.Settings.Select(s => s.LabelKey))
            .Select(key => Resources.GetString(key, culture))
            .OfType<string>().Where(name => !name.Contains('{')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    });
}
