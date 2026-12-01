// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Audit;

/// <summary>System settings and embedding-profile changes are audited with who and what changed (never secrets).</summary>
public sealed partial class ConfigurationAuditTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static Task<List<AuditEvent>> AuditAsync(IServiceProvider services, string action) =>
        WithScope(services, sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync());

    private static async Task<T> WithScope<T>(IServiceProvider services, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    [Fact]
    public async Task Settings_changes_are_audited_with_a_diff_and_unchanged_saves_are_not()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        settings.DefaultIntervalMinutes = 45;
        settings.RecordQueryText = true;
        settings.CodeExtensions.Add(".zig");
        settings.GlobalExcludePatterns.Remove("dist/");
        await store.SaveAsync(settings, "Alice Admin", Ct);

        var entry = Assert.Single(await AuditAsync(env.Services, "settings.updated"));
        Assert.Equal("Alice Admin", entry.Actor);
        Assert.Equal("system", entry.Target);
        Assert.True(entry.Success);
        Assert.Contains("DefaultIntervalMinutes: 30 → 45", entry.Details);
        Assert.Contains("RecordQueryText: false → true", entry.Details);
        Assert.Contains("CodeExtensions: +.zig", entry.Details);
        Assert.Contains("GlobalExcludePatterns: -dist/", entry.Details);
        Assert.DoesNotContain("WatchDebounceSeconds", entry.Details);

        await store.SaveAsync(await store.GetAsync(Ct), "Alice Admin", Ct);
        Assert.Single(await AuditAsync(env.Services, "settings.updated"));

        // Invalid settings are rejected before anything is stored or audited.
        var invalid = await store.GetAsync(Ct);
        invalid.MaxRetryAttempts = 99;
        // Rejected with the setting that has to change (UI fields and the API's validation problem use the key).
        var rejected = await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() => store.SaveAsync(invalid, "Alice Admin", Ct));
        Assert.Equal(["MaxRetryAttempts"], rejected.Errors.Keys);
        Assert.Single(await AuditAsync(env.Services, "settings.updated"));
    }

    [Fact]
    public void Profile_changes_redact_credentials_in_endpoints()
    {
        var before = new EmbeddingProfile { Id = "p", DisplayName = "P", Provider = "openai", Model = "m1", Endpoint = "https://user:s3cret@llm.example/v1" };
        var after = new EmbeddingProfile { Id = "p", DisplayName = "P", Provider = "openai", Model = "m2", Endpoint = "https://user:n3w@llm.example/v2", CreatedAt = before.CreatedAt.AddDays(1) };
        var text = ConfigurationAudit.DescribeChanges(before, after)!;
        Assert.Contains("Model: m1 → m2", text);
        Assert.Contains("Endpoint: https://***@llm.example/v1 → https://***@llm.example/v2", text);
        Assert.DoesNotContain("s3cret", text);
        Assert.DoesNotContain("n3w", text);
        Assert.DoesNotContain("CreatedAt", text);
        Assert.Null(ConfigurationAudit.DescribeChanges(before, before));
        Assert.Contains("Provider: openai", ConfigurationAudit.DescribeChanges(null, after));
    }

    [Fact]
    public async Task Http_api_changes_to_settings_and_embedding_profiles_are_audited()
    {
        await using var factory = new ContextIndexWebFactory();
        await factory.EnsureInitializedAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        await SignInAsync(client);
        client.DefaultRequestHeaders.Add("X-Requested-With", "ContextIndex");

        var settings = await client.GetFromJsonAsync<SystemSettings>("/api/v1/admin/settings", Json, Ct);
        Assert.NotNull(settings);
        settings.WatchDebounceSeconds = 17;
        var put = await client.PutAsJsonAsync("/api/v1/admin/settings", settings, Json, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var settingsAudit = Assert.Single(await AuditAsync(factory.Services, "settings.updated"));
        Assert.Equal("Admin", settingsAudit.Actor);
        Assert.Equal("WatchDebounceSeconds: 5 → 17", settingsAudit.Details);

        var profile = new EmbeddingProfile
        {
            Id = "remote", DisplayName = "Remote", Provider = "openai-compatible", Model = "bge-m3", Dimensions = 1024,
            Endpoint = "http://svc:t0ken@127.0.0.1:9999/v1", Enabled = false,
        };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/embedding-profiles/remote", profile, Json, Ct)).StatusCode);
        profile.Model = "bge-m3-v2";
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/embedding-profiles/remote", profile, Json, Ct)).StatusCode);

        var created = Assert.Single(await AuditAsync(factory.Services, "embedding-profile.created"));
        Assert.Equal("remote", created.Target);
        Assert.Equal("Admin", created.Actor);
        Assert.False(string.IsNullOrEmpty(created.ActorId));
        Assert.Contains("Model: bge-m3", created.Details);
        Assert.DoesNotContain("t0ken", created.Details);
        var updated = Assert.Single(await AuditAsync(factory.Services, "embedding-profile.updated"));
        Assert.Equal("Model: bge-m3 → bge-m3-v2", updated.Details);

        // The audit endpoint shows the entries to administrators.
        var audit = await client.GetStringAsync("/api/v1/admin/audit", Ct);
        Assert.Contains("embedding-profile.updated", audit);
        Assert.Contains("settings.updated", audit);
    }

    /// <summary>Signs in through the real login form (antiforgery token from the login page, then the auth cookie).</summary>
    private static async Task SignInAsync(HttpClient client)
    {
        var page = await client.GetStringAsync("/account/login", Ct);
        var token = AntiforgeryToken().Match(page);
        Assert.True(token.Success, "No antiforgery token on the login page.");
        var form = new Dictionary<string, string>
        {
            ["userName"] = ContextIndexWebFactory.AdminUser, ["password"] = ContextIndexWebFactory.AdminPassword, ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value),
        };
        var response = await client.PostAsync("/account/login", new FormUrlEncodedContent(form), Ct);
        Assert.True(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found, $"{response.StatusCode}");
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
