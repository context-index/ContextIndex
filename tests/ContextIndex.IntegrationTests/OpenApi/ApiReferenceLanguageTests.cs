// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.Json.Nodes;
using ContextIndex.Web;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>
/// The API reference page follows the culture cookie: Scalar's locale and text direction, interface translations for the
/// languages Scalar does not ship, and the document in the same language. The offline options stay unchanged.
/// </summary>
public sealed class ApiReferenceLanguageTests(DevelopmentApiProblemFixture fixture) : IClassFixture<DevelopmentApiProblemFixture>
{
    private async Task<string> PageAsync(string? culture)
    {
        // A client of its own: the culture cookie must not change the language of the shared session.
        var client = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        if (culture is not null)
            Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync($"/culture/set?culture={culture}&returnUrl=%2F", TestContext.Current.CancellationToken)).StatusCode);
        var response = await client.GetAsync("/api/docs/", TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, html);
        foreach (var setting in new[] { "\"preferredSecurityScheme\":[\"Bearer\"]", "\"telemetry\":false", "\"agent\":{\"disabled\":true}", "\"mcp\":{\"disabled\":true}",
                     "\"withDefaultFonts\":false", "\"persistAuth\":false",
                     // No developer toolbar ("Deploy .NET", "Generate SDK", "Developer Tools": Scalar's own services).
                     "\"showDeveloperTools\":\"never\"" })
            Assert.Contains(setting, html, StringComparison.Ordinal);
        Assert.DoesNotContain("src=\"https://", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"https://", html, StringComparison.Ordinal);
        return html;
    }

    [Fact]
    public async Task Without_a_culture_the_page_is_english_and_loads_the_plain_document()
    {
        var html = await PageAsync(null);
        Assert.Contains("\"url\":\"openapi/v1.json\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("\"localization\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("pt")]
    public async Task Languages_scalar_ships_use_its_locale_and_the_translated_document(string code)
    {
        var html = await PageAsync(code);
        Assert.Contains($"\"url\":\"openapi/v1.json?lang={code}\"", html, StringComparison.Ordinal);
        Assert.Contains($"\"localization\":{{\"locale\":\"{code}\",\"direction\":\"ltr\"}}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arabic_is_right_to_left()
    {
        var html = await PageAsync("ar");
        Assert.Contains("\"url\":\"openapi/v1.json?lang=ar\"", html, StringComparison.Ordinal);
        Assert.Contains("\"localization\":{\"locale\":\"ar\",\"direction\":\"rtl\"}", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("it")]
    [InlineData("tr")]
    [InlineData("el")]
    public async Task Languages_scalar_lacks_get_every_interface_text_from_the_resources(string code)
    {
        var html = await PageAsync(code);
        Assert.Contains($"\"url\":\"openapi/v1.json?lang={code}\"", html, StringComparison.Ordinal);
        Assert.Contains($"\"localization\":{{\"locale\":\"{code}\",\"direction\":\"ltr\",\"translations\":", html, StringComparison.Ordinal);
        var expected = ApiReferenceLocalization.TranslationsFor(code);
        Assert.Contains(JsonValue.Create((string)expected["operation"]!["testRequest"]!).ToJsonString(), html, StringComparison.Ordinal);
        Assert.Contains(JsonValue.Create((string)expected["apiClient"]!["addressBar"]!["send"]!).ToJsonString(), html, StringComparison.Ordinal);
    }
}
