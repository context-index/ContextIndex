// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// The notification HTTP API with the production web host (dispatcher running): administrator-only endpoints, per-user endpoints that
/// only ever act on the caller, write-only secrets, and a webhook test that reaches a local receiver.
/// </summary>
public sealed class NotificationApiTests(NotificationApiTests.Fixture fixture) : IClassFixture<NotificationApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";
        public string ReaderId { get; private set; } = "";
        public string ReaderKey { get; private set; } = "";
        public string AdminKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            ReaderId = await CreateUserAsync("ntf-api-reader", Roles.Reader);
            ReaderKey = await CreateKeyAsync(ReaderId);
            AdminKey = await CreateKeyAsync(AdminId);
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
        public Task<HttpClient> ReaderAsync() => LoginAsync("ntf-api-reader", UserPassword);

    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static readonly string[] AdminGets =
    [
        "/api/v1/admin/notifications", "/api/v1/admin/notifications/webhooks", "/api/v1/admin/notifications/deliveries", "/api/v1/admin/notifications/telegram",
    ];

    [Fact]
    public async Task Administration_requires_an_administrator_browser_session()
    {
        var ct = TestContext.Current.CancellationToken;
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var adminKey = fixture.CreateKeyClient(fixture.AdminKey);
        var reader = await fixture.ReaderAsync();
        var admin = await fixture.AdminAsync();
        foreach (var path in AdminGets)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path, ct)).StatusCode);
            Assert.True((await adminKey.GetAsync(path, ct)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, path);
            Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(path, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(path, ct)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/v1/admin/notifications/test/email", new TestRequest(), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync($"/api/v1/admin/notifications/users/{fixture.ReaderId}/telegram", new AdminTelegramRequest("123"), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/v1/admin/notifications/webhooks", new WebhookRequest { Name = "x", Url = "https://example.com" }, ct)).StatusCode);
        // API keys never reach the personal endpoints either (browser sessions only).
        Assert.True((await fixture.CreateKeyClient(fixture.ReaderKey).GetAsync("/api/v1/account/notifications", ct)).StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        // State changes need the CSRF header.
        var noCsrf = await fixture.LoginAsync("ntf-api-reader", WebTestFactory.UserPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PutAsJsonAsync("/api/v1/account/notifications/preferences", Array.Empty<PreferenceChange>(), ct)).StatusCode);
    }

    [Fact]
    public async Task Users_see_and_change_only_their_own_allowed_subscriptions()
    {
        var ct = TestContext.Current.CancellationToken;
        var reader = await fixture.ReaderAsync();
        var view = await reader.GetFromJsonAsync<MyNotificationsView>("/api/v1/account/notifications", Json, ct);
        Assert.Equal(fixture.ReaderId, view!.UserId);
        Assert.False(view.IsAdministrator);
        Assert.DoesNotContain(view.Types, t => t.Group is NotificationGroups.Resources or NotificationGroups.Security);
        Assert.Contains(view.Types, t => t.Type == NotificationEventTypes.IndexingFailed);

        var forbidden = await reader.PutAsJsonAsync("/api/v1/account/notifications/preferences",
            new[] { new PreferenceChange(NotificationEventTypes.SignInLockout, NotificationChannels.Email, true) }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var unknown = await reader.PutAsJsonAsync("/api/v1/account/notifications/preferences", new[] { new PreferenceChange("no.such", NotificationChannels.Email, true) }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // The reader enables e-mail for stale indexes: only the reader's own row is written.
        var ok = await reader.PutAsJsonAsync("/api/v1/account/notifications/preferences",
            new[] { new PreferenceChange(NotificationEventTypes.IndexStale, NotificationChannels.Email, true) }, ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var updated = await ok.Content.ReadFromJsonAsync<MyNotificationsView>(Json, ct);
        Assert.True(updated!.Types.Single(t => t.Type == NotificationEventTypes.IndexStale).Cells.Single(c => c.Channel == NotificationChannels.Email).Subscribed);
        using (var scope = fixture.Services.CreateScope())
        {
            var rows = await scope.ServiceProvider.GetRequiredService<INotificationsDb>().NotificationPreferences.AsNoTracking()
                .Where(p => p.EventType == NotificationEventTypes.IndexStale).ToListAsync(ct);
            Assert.All(rows, r => Assert.Equal(fixture.ReaderId, r.UserId));
        }
        // The administrator's own view is separate.
        var admin = await fixture.AdminAsync();
        var adminView = await admin.GetFromJsonAsync<MyNotificationsView>("/api/v1/account/notifications", Json, ct);
        Assert.Equal(fixture.AdminId, adminView!.UserId);
        Assert.Contains(adminView.Types, t => t.Type == NotificationEventTypes.CpuHigh);
    }

    [Fact]
    public async Task Secrets_are_write_only_and_stored_protected()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await fixture.AdminAsync();
        var current = await admin.GetFromJsonAsync<NotificationAdminView>("/api/v1/admin/notifications", Json, ct);
        var settings = current!.Settings;
        settings.Email = new EmailChannelSettings { Enabled = true, Host = "smtp.example.com", Port = 587, UserName = "mailer", FromAddress = "ci@example.com" };
        settings.Telegram.Enabled = true;
        settings.Webhooks.AllowInternalTargets = true;
        settings.Webhooks.AllowHttp = true;
        const string password = "smtp-password-top-secret";
        const string token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw";
        var saved = await admin.PutAsJsonAsync("/api/v1/admin/notifications/settings",
            new NotificationSettingsUpdate { Settings = settings, SmtpPassword = password, TelegramBotToken = token }, Json, ct);
        var savedText = await saved.Content.ReadAsStringAsync(ct);
        Assert.True(saved.IsSuccessStatusCode, savedText);
        Assert.DoesNotContain(password, savedText, StringComparison.Ordinal);
        Assert.DoesNotContain("AAHdqTcv", savedText, StringComparison.Ordinal);
        var view = JsonSerializer.Deserialize<NotificationAdminView>(savedText, Json)!;
        Assert.True(view.HasSmtpPassword);
        Assert.True(view.HasTelegramToken);

        var hook = await admin.PostAsJsonAsync("/api/v1/admin/notifications/webhooks",
            new WebhookRequest { Name = "teams", Url = "http://127.0.0.1:9/workflows/abc?sig=workflow-signature-secret", Format = WebhookFormats.Teams, SecretHeaderName = "X-Token",
                SecretHeaderValue = "header-secret-value", SigningKey = "signing-key-value" }, ct);
        var hookText = await hook.Content.ReadAsStringAsync(ct);
        Assert.Equal(HttpStatusCode.Created, hook.StatusCode);
        foreach (var secret in new[] { "workflow-signature-secret", "/workflows/abc", "header-secret-value", "signing-key-value" })
            Assert.DoesNotContain(secret, hookText, StringComparison.Ordinal);
        var all = await admin.GetStringAsync("/api/v1/admin/notifications", ct);
        foreach (var secret in new[] { password, "AAHdqTcv", "workflow-signature-secret", "header-secret-value", "signing-key-value" })
            Assert.DoesNotContain(secret, all, StringComparison.Ordinal);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var stored = await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith("notifications")).Select(s => s.Value).ToListAsync(ct);
        Assert.DoesNotContain(stored, v => v.Contains(password, StringComparison.Ordinal) || v.Contains("AAHdqTcv", StringComparison.Ordinal));
        var row = await db.NotificationWebhooks.AsNoTracking().SingleAsync(w => w.Name == "teams", ct);
        Assert.DoesNotContain("workflow-signature-secret", row.ProtectedUrl, StringComparison.Ordinal);
        Assert.DoesNotContain("header-secret-value", row.ProtectedSecretHeaderValue!, StringComparison.Ordinal);
        // The audit log records that secrets changed, never their values.
        var audit = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Where(a => a.Action.StartsWith("notifications.")).ToListAsync(ct);
        Assert.Contains(audit, a => a.Action == "notifications.secret-stored");
        Assert.All(audit, a => Assert.DoesNotContain(password, a.Details ?? "", StringComparison.Ordinal));
        await admin.DeleteAsync($"/api/v1/admin/notifications/webhooks/{row.Id}", ct);
    }

    [Fact]
    public async Task The_webhook_test_button_reaches_the_receiver()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var receiver = await LocalHttpServer.StartAsync(_ => Task.CompletedTask);
        var admin = await fixture.AdminAsync();
        var current = await admin.GetFromJsonAsync<NotificationAdminView>("/api/v1/admin/notifications", Json, ct);
        current!.Settings.Webhooks.AllowInternalTargets = true;
        current.Settings.Webhooks.AllowHttp = true;
        Assert.True((await admin.PutAsJsonAsync("/api/v1/admin/notifications/settings", new NotificationSettingsUpdate { Settings = current.Settings }, Json, ct)).IsSuccessStatusCode);
        var created = await admin.PostAsJsonAsync("/api/v1/admin/notifications/webhooks",
            new WebhookRequest { Name = "slack", Url = receiver.BaseUrl + "/slack", Format = WebhookFormats.Slack }, ct);
        var webhook = await created.Content.ReadFromJsonAsync<WebhookView>(Json, ct);
        var result = await (await admin.PostAsync($"/api/v1/admin/notifications/webhooks/{webhook!.Id}/test", null, ct)).Content.ReadFromJsonAsync<NotificationTestResult>(Json, ct);
        Assert.True(result!.Success, result.Error);
        var request = Assert.Single(receiver.Requests);
        using var json = JsonDocument.Parse(request.Body);
        Assert.Contains("ContextIndex test message", json.RootElement.GetProperty("text").GetString(), StringComparison.Ordinal);
        var log = await admin.GetFromJsonAsync<DeliveryPage>("/api/v1/admin/notifications/deliveries?type=notification.test", Json, ct);
        Assert.Contains(log!.Items, d => d.Id == result.DeliveryId && d.Status == DeliveryStatus.Sent);
        await admin.DeleteAsync($"/api/v1/admin/notifications/webhooks/{webhook.Id}", ct);
    }

    [Fact]
    public async Task Readers_never_see_other_users_personal_notifications()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await fixture.AdminAsync();
        var result = await (await admin.PostAsJsonAsync("/api/v1/account/notifications/test", new TestRequest(NotificationChannels.InApp), ct))
            .Content.ReadFromJsonAsync<NotificationTestResult>(Json, ct);
        Assert.True(result!.Success, result.Error);
        var adminList = await admin.GetStringAsync("/api/v1/monitoring/notifications", ct);
        Assert.Contains("ContextIndex test message", adminList, StringComparison.Ordinal);
        var reader = await fixture.ReaderAsync();
        var readerList = await reader.GetStringAsync("/api/v1/monitoring/notifications", ct);
        Assert.DoesNotContain("ContextIndex test message", readerList, StringComparison.Ordinal);
    }
}
