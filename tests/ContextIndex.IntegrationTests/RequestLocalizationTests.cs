// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The UI language comes from the culture cookie only (docs/LOCALIZATION.md: without the cookie the UI is English). The framework's
/// default providers also applied <c>?culture=</c>/<c>?ui-culture=</c> and the browser's <c>Accept-Language</c>.
/// </summary>
public sealed class RequestLocalizationTests(RequestLocalizationTests.Fixture fixture) : IClassFixture<RequestLocalizationTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    private async Task<string> LanguageOfAsync(string url, Action<HttpRequestMessage>? configure = null)
    {
        var client = fixture.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        configure?.Invoke(request);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {html}");
        var match = System.Text.RegularExpressions.Regex.Match(html, "<html lang=\"(?<code>[a-z]+)\"");
        Assert.True(match.Success, html);
        return match.Groups["code"].Value;
    }

    [Fact]
    public async Task The_browser_language_and_query_parameters_do_not_change_the_ui_language()
    {
        Assert.Equal("en", await LanguageOfAsync("/account/login"));
        Assert.Equal("en", await LanguageOfAsync("/account/login", r => r.Headers.AcceptLanguage.ParseAdd("de-CH,de;q=0.9")));
        Assert.Equal("en", await LanguageOfAsync("/account/login?culture=fr&ui-culture=fr"));
    }

    [Fact]
    public async Task The_culture_cookie_selects_the_ui_language()
    {
        Assert.Equal("de", await LanguageOfAsync("/account/login", r => r.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dde%7Cuic%3Dde")));
        // The cookie wins over a different browser language.
        Assert.Equal("ar", await LanguageOfAsync("/account/login", r =>
        {
            r.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dar%7Cuic%3Dar");
            r.Headers.AcceptLanguage.ParseAdd("fr");
        }));
    }
}
