// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Web.Components.Pages.Account;

namespace ContextIndex.Web.Tests;

public sealed class CitationLinkSettingsTests
{
    [Theory]
    [InlineData("en", "Citation links in coding assistants", "Local file")]
    [InlineData("ar", "روابط المصادر في مساعدات البرمجة", "الملف المحلي")]
    public async Task Profile_setting_renders_and_saves_only_on_request(string language, string title, string local)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            await using var context = TestHost.Create();
            var writes = new List<string>();
            var cut = context.Render<CitationLinkSettings>(p => p.Add(c => c.Value, "both")
                .Add(c => c.Persist, value => { writes.Add(value); return Task.FromResult(true); }));
            Assert.Contains(title, Dom.One(cut, "label").TextContent);
            Assert.Equal(local, Dom.One(cut, "option[value=local]").TextContent);
            Dom.One(cut, "select").Change("dashboard");
            Dom.One(cut, "[data-ui-id$='.discard']").Click();
            Assert.Empty(writes);
            Assert.Empty(Dom.All(cut, "[data-ui-id$='.save-bar']"));
            Dom.One(cut, "select").Change("local");
            Dom.One(cut, "[data-ui-id$='.save']").Click();
            Assert.Equal(["local"], writes);
            Assert.Empty(Dom.All(cut, "[data-ui-id$='.save-bar']"));
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}
