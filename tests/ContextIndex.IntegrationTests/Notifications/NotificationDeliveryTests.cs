// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Text.Json;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// The notification outbox end to end on SQLite and PostgreSQL: fan-out with permissions, webhook delivery with HMAC and retries,
/// permanent failures and the SSRF guard, deduplication and rate limiting, lease recovery, e-mail to an in-process SMTP server,
/// Telegram verification and delivery against a fake Bot API, the in-app channel and protected secrets.
/// </summary>
public sealed class NotificationDeliveryTests
{
    private const string BotToken = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw";

    private sealed class Kit(TestEnvironment env, string adminId, string readerId) : IAsyncDisposable
    {
        public TestEnvironment Env { get; } = env;
        public string AdminId { get; } = adminId;
        public string ReaderId { get; } = readerId;
        public NotificationPublisher Publisher => Env.Services.GetRequiredService<NotificationPublisher>();
        public NotificationDispatcher Dispatcher => Env.Services.GetRequiredService<NotificationDispatcher>();
        public NotificationSettingsStore Store => Env.Services.GetRequiredService<NotificationSettingsStore>();

        public AccessScope AdminScope => new()
        {
            IsAuthenticated = true, UserId = AdminId, DisplayName = "ntf-admin", IsAdministrator = true, CanManageAll = true, ReadableProjects = null, ManageableProjects = null,
        };

        public AccessScope ReaderScope => new()
        {
            IsAuthenticated = true, UserId = ReaderId, DisplayName = "ntf-reader", ReadableProjects = new HashSet<string> { "shop" }, ManageableProjects = new HashSet<string>(),
        };

        public async Task ConfigureAsync(Action<NotificationSettings> change)
        {
            var settings = (await Store.GetAsync()).Clone();
            change(settings);
            await Store.SaveAsync(settings, "test", null);
        }

        public async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action) => await Env.WithScopeAsync(action);

        public async Task<List<NotificationDelivery>> DeliveriesAsync() =>
            await WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationDeliveries.AsNoTracking().OrderBy(d => d.Id).ToListAsync());

        public async Task MakeDueAsync() =>
            await WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationDeliveries
                .Where(d => d.Status == DeliveryStatus.Retrying).ExecuteUpdateAsync(s => s.SetProperty(d => d.NextAttemptAt, DateTimeOffset.UtcNow.AddSeconds(-1))));

        public async Task<NotificationWebhook> AddWebhookAsync(string url, string format = WebhookFormats.Generic, string? signingKey = null, IReadOnlyList<string>? types = null,
            string minSeverity = NotificationSeverities.Info) =>
            await WithAsync(sp => sp.GetRequiredService<WebhookManager>().SaveAsync(AdminScope, null, null,
                new WebhookRequest { Name = "ops", Url = url, Format = format, SigningKey = signingKey, EventTypes = types ?? [], MinSeverity = minSeverity }, CancellationToken.None));

        public ValueTask DisposeAsync() => Env.DisposeAsync();
    }

    private static async Task<Kit> CreateAsync(TestDatabase database, IReadOnlyDictionary<string, string?>? settings = null)
    {
        var env = await TestEnvironment.CreateAsync(database: database, settingsOverrides: settings);
        var (adminId, readerId) = await env.WithScopeAsync(async sp =>
        {
            var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in Roles.All)
                if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = new ApplicationUser { UserName = "ntf-admin", DisplayName = "Admin", Email = "admin@example.com" };
            var reader = new ApplicationUser { UserName = "ntf-reader", DisplayName = "Reader", Email = "reader@example.com" };
            Assert.True((await users.CreateAsync(admin, "Correct-Horse-Battery-1")).Succeeded);
            Assert.True((await users.CreateAsync(reader, "Correct-Horse-Battery-2")).Succeeded);
            await users.AddToRoleAsync(admin, Roles.Administrator);
            await users.AddToRoleAsync(reader, Roles.Reader);
            return (admin.Id, reader.Id);
        });
        var kit = new Kit(env, adminId, readerId);
        // Local test receivers: internal targets and plain http allowed (as on-premises installations may need).
        await kit.ConfigureAsync(s =>
        {
            s.Webhooks.AllowInternalTargets = true;
            s.Webhooks.AllowHttp = true;
            s.PublicBaseUrl = "https://ci.example.com";
        });
        return kit;
    }

    private static NotificationEvent Cpu(NotificationSeverity severity = NotificationSeverity.Warning, string? key = null) => new()
    {
        Type = NotificationEventTypes.CpuHigh, Severity = severity, Title = "High CPU use", Body = "Host CPU averaged 97% over 5 minutes.",
        Arguments = ["97", "90", "12"], Link = "/monitoring/system", DedupKey = key ?? "system:resource.cpu",
    };

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Webhook_deliveries_are_signed_retried_with_backoff_and_logged(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        var calls = 0;
        await using var receiver = await LocalHttpServer.StartAsync(context =>
        {
            context.Response.StatusCode = Interlocked.Increment(ref calls) == 1 ? 503 : 204;
            return Task.CompletedTask;
        });
        var webhook = await kit.AddWebhookAsync(receiver.BaseUrl + "/hook?token=url-secret-123", signingKey: "signing-secret");
        // The URL (with its token) is stored encrypted, and only scheme, host and port are shown.
        Assert.DoesNotContain("url-secret-123", webhook.ProtectedUrl, StringComparison.Ordinal);
        Assert.Equal(receiver.BaseUrl, webhook.Display);

        await kit.Publisher.PublishAsync(Cpu());
        var queued = (await kit.DeliveriesAsync()).Single(d => d.Channel == NotificationChannels.Webhook);
        Assert.Equal(DeliveryStatus.Pending, queued.Status);
        Assert.Null(queued.UserId);
        Assert.Equal("ops (" + receiver.BaseUrl + ")", queued.Target);

        var beforeDispatch = DateTimeOffset.UtcNow;
        Assert.True(await kit.Dispatcher.RunOnceAsync(CancellationToken.None) >= 1);
        var afterDispatch = DateTimeOffset.UtcNow;
        var retrying = (await kit.DeliveriesAsync()).Single(d => d.Id == queued.Id);
        Assert.Equal(DeliveryStatus.Retrying, retrying.Status);
        Assert.Equal(1, retrying.Attempts);
        Assert.Contains("HTTP 503", retrying.LastError, StringComparison.Ordinal);
        // The backoff (20-40 s) counts from the failed attempt, somewhere between the dispatch start and its end (a busy runner takes seconds).
        Assert.InRange(retrying.NextAttemptAt, beforeDispatch + TimeSpan.FromSeconds(20), afterDispatch + TimeSpan.FromSeconds(40));
        Assert.DoesNotContain("url-secret-123", retrying.LastError ?? "", StringComparison.Ordinal);
        // Not due yet: nothing happens.
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, calls);

        await kit.MakeDueAsync();
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        var sent = (await kit.DeliveriesAsync()).Single(d => d.Id == queued.Id);
        Assert.Equal(DeliveryStatus.Sent, sent.Status);
        Assert.Equal(2, sent.Attempts);
        Assert.NotNull(sent.SentAt);

        var request = receiver.Requests.Last();
        Assert.Equal("POST", request.Method);
        Assert.Equal("/hook?token=url-secret-123", request.PathAndQuery);
        Assert.Equal(NotificationEventTypes.CpuHigh, request.Headers[WebhookSignature.EventHeader]);
        var timestamp = long.Parse(request.Headers[WebhookSignature.TimestampHeader], System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(WebhookSignature.Verify("signing-secret", timestamp, request.Body, request.Headers[WebhookSignature.SignatureHeader]));
        using var json = JsonDocument.Parse(request.Body);
        Assert.Equal("resource.cpu", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("https://ci.example.com/monitoring/system", json.RootElement.GetProperty("url").GetString());
        Assert.Equal("warning", json.RootElement.GetProperty("severity").GetString());

        var stored = await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationWebhooks.AsNoTracking().SingleAsync(w => w.Id == webhook.Id));
        Assert.NotNull(stored.LastSuccessAt);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Permanent_errors_fail_at_once_and_attempts_are_limited(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await kit.ConfigureAsync(s => s.Delivery.MaxAttempts = 2);
        await using var rejecting = await LocalHttpServer.StartAsync(context =>
        {
            context.Response.StatusCode = 400;
            return context.Response.WriteAsync("bad payload");
        });
        await using var down = await LocalHttpServer.StartAsync(context =>
        {
            context.Response.StatusCode = 500;
            return Task.CompletedTask;
        });
        await kit.AddWebhookAsync(rejecting.BaseUrl + "/a");
        await kit.AddWebhookAsync(down.BaseUrl + "/b");
        await kit.Publisher.PublishAsync(Cpu());
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        await kit.MakeDueAsync();
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        var webhooks = (await kit.DeliveriesAsync()).Where(d => d.Channel == NotificationChannels.Webhook).ToList();
        var permanent = webhooks.Single(d => d.Target.Contains(rejecting.BaseUrl, StringComparison.Ordinal));
        Assert.Equal(DeliveryStatus.Failed, permanent.Status);
        Assert.Equal(1, permanent.Attempts);
        Assert.Contains("HTTP 400", permanent.LastError, StringComparison.Ordinal);
        var exhausted = webhooks.Single(d => d.Target.Contains(down.BaseUrl, StringComparison.Ordinal));
        Assert.Equal(DeliveryStatus.Failed, exhausted.Status);
        Assert.Equal(2, exhausted.Attempts);
        Assert.Single(rejecting.Requests);
        Assert.Equal(2, down.Requests.Count);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Internal_targets_are_refused_on_save_and_at_send_time(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await using var receiver = await LocalHttpServer.StartAsync(_ => Task.CompletedTask);
        await kit.AddWebhookAsync(receiver.BaseUrl + "/hook");
        await kit.ConfigureAsync(s => s.Webhooks.AllowInternalTargets = false);
        var rejected = await Assert.ThrowsAsync<ValidationException>(() => kit.AddWebhookAsync(receiver.BaseUrl + "/other"));
        Assert.Contains("internal", rejected.Errors["url"][0], StringComparison.Ordinal);
        // A webhook saved while internal targets were allowed is re-checked before every request.
        await kit.Publisher.PublishAsync(Cpu());
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        var delivery = (await kit.DeliveriesAsync()).Single(d => d.Channel == NotificationChannels.Webhook);
        Assert.Equal(DeliveryStatus.Failed, delivery.Status);
        Assert.Contains("internal address", delivery.LastError, StringComparison.Ordinal);
        Assert.Empty(receiver.Requests);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Duplicates_are_suppressed_and_the_rate_limit_spares_critical_events(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await kit.ConfigureAsync(s => s.Delivery.MaxPerRecipientPerHour = 2);
        await using var receiver = await LocalHttpServer.StartAsync(_ => Task.CompletedTask);
        await kit.AddWebhookAsync(receiver.BaseUrl + "/hook");
        await kit.Publisher.PublishAsync(Cpu(key: "k1"));
        await kit.Publisher.PublishAsync(Cpu(key: "k1"));
        await kit.Publisher.PublishAsync(Cpu(key: "k2"));
        await kit.Publisher.PublishAsync(Cpu(key: "k3"));
        await kit.Publisher.PublishAsync(Cpu(NotificationSeverity.Critical, key: "k4"));
        var webhook = (await kit.DeliveriesAsync()).Where(d => d.Channel == NotificationChannels.Webhook).ToList();
        Assert.Equal(5, webhook.Count);
        Assert.Equal(DeliveryStatus.Pending, webhook[0].Status);
        Assert.Equal(DeliveryStatus.Suppressed, webhook[1].Status);
        Assert.StartsWith("Duplicate", webhook[1].LastError, StringComparison.Ordinal);
        Assert.Equal(DeliveryStatus.Pending, webhook[2].Status);
        Assert.Equal(DeliveryStatus.Suppressed, webhook[3].Status);
        Assert.StartsWith("Rate limit", webhook[3].LastError, StringComparison.Ordinal);
        Assert.Equal(DeliveryStatus.Pending, webhook[4].Status);
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        Assert.Equal(3, receiver.Requests.Count);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_claimed_delivery_whose_lease_expired_is_sent_by_the_next_run(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await using var receiver = await LocalHttpServer.StartAsync(_ => Task.CompletedTask);
        await kit.AddWebhookAsync(receiver.BaseUrl + "/hook");
        await kit.Publisher.PublishAsync(Cpu());
        // A dispatcher claimed the row and crashed: the lease ran out.
        await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationDeliveries.Where(d => d.Channel == NotificationChannels.Webhook)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DeliveryStatus.Sending).SetProperty(d => d.LockedUntil, DateTimeOffset.UtcNow.AddMinutes(-1))));
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        Assert.Equal(DeliveryStatus.Sent, (await kit.DeliveriesAsync()).Single(d => d.Channel == NotificationChannels.Webhook).Status);
        Assert.Single(receiver.Requests);

        // A valid lease is respected (another dispatcher is still sending).
        await kit.Publisher.PublishAsync(Cpu(key: "other"));
        await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationDeliveries.Where(d => d.Status == DeliveryStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DeliveryStatus.Sending).SetProperty(d => d.LockedUntil, DateTimeOffset.UtcNow.AddMinutes(1))));
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        Assert.Single(receiver.Requests);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Email_reaches_the_smtp_server_with_html_and_text_and_the_password_stays_protected(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await using var smtp = new FakeSmtpServer { TemporaryFailures = 1 };
        await kit.ConfigureAsync(s =>
        {
            s.Email = new EmailChannelSettings
            {
                Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, UserName = "mailer", FromAddress = "contextindex@example.com",
            };
        });
        await kit.Store.SetSecretAsync(NotificationSecrets.SmtpPassword, "smtp-pass-42", "test", null);
        var raw = await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().Settings.AsNoTracking().SingleAsync(s => s.Key == "notifications.secret.smtp-password"));
        Assert.DoesNotContain("smtp-pass-42", raw.Value, StringComparison.Ordinal);

        await kit.Publisher.PublishAsync(new NotificationEvent
        {
            Type = NotificationEventTypes.DiskLow, Severity = NotificationSeverity.Critical, Title = "Low disk space", Body = "Only 2% (3 GB) of the disk is free (threshold 10%).",
            Link = "/monitoring/system",
        });
        var email = (await kit.DeliveriesAsync()).Single(d => d.Channel == NotificationChannels.Email);
        Assert.Equal("admin@example.com", email.Target);
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        // 451: temporary, retried.
        Assert.Equal(DeliveryStatus.Retrying, (await kit.DeliveriesAsync()).Single(d => d.Id == email.Id).Status);
        await kit.MakeDueAsync();
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        Assert.Equal(DeliveryStatus.Sent, (await kit.DeliveriesAsync()).Single(d => d.Id == email.Id).Status);

        var message = Assert.Single(smtp.Messages);
        Assert.Equal("mailer", message.User);
        Assert.Equal("smtp-pass-42", message.Password);
        Assert.Equal(["<admin@example.com>"], message.To);
        Assert.Contains("Subject: [Critical] Low disk space", message.Data, StringComparison.Ordinal);
        Assert.Contains("multipart/alternative", message.Data, StringComparison.Ordinal);
        Assert.Contains("text/plain", message.Data, StringComparison.Ordinal);
        Assert.Contains("text/html", message.Data, StringComparison.Ordinal);
        Assert.Contains("https://ci.example.com/monitoring/system", message.Data, StringComparison.Ordinal);
        Assert.Contains("Auto-Submitted: auto-generated", message.Data, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_rejected_recipient_fails_permanently(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await using var smtp = new FakeSmtpServer { RejectRecipients = true };
        await kit.ConfigureAsync(s => s.Email = new EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.com",
        });
        var result = await kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().TestEmailAsync(kit.AdminScope, "nobody@example.com", CancellationToken.None));
        Assert.False(result.Success);
        Assert.Contains("550", result.Error, StringComparison.Ordinal);
        var logged = (await kit.DeliveriesAsync()).Single(d => d.Id == result.DeliveryId);
        Assert.Equal(DeliveryStatus.Failed, logged.Status);
        Assert.Equal(NotificationEventTypes.Test, logged.EventType);
    }

    [Fact]
    public async Task A_server_that_requires_authentication_fails_permanently_with_a_clear_reason()
    {
        await using var kit = await CreateAsync(TestDatabase.Sqlite);
        await using var smtp = new FakeSmtpServer { RequireAuthentication = true };
        await kit.ConfigureAsync(s => s.Email = new EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.com",
        });
        var result = await kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().TestEmailAsync(kit.AdminScope, "admin@example.com", CancellationToken.None));
        Assert.False(result.Success);
        Assert.Contains("530", result.Error, StringComparison.Ordinal);
        Assert.Equal(DeliveryStatus.Failed, (await kit.DeliveriesAsync()).Single(d => d.Id == result.DeliveryId).Status);
        Assert.Empty(smtp.Messages);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Telegram_chats_are_verified_with_a_one_time_code_and_receive_markdown_messages(TestDatabase database)
    {
        var sent = new ConcurrentQueue<JsonElement>();
        string? pendingCode = null;
        LocalHttpServer? server = null;
        await using var api = server = await LocalHttpServer.StartAsync(async context =>
        {
            var path = context.Request.Path.Value!;
            context.Response.ContentType = "application/json";
            if (!path.StartsWith("/bot" + BotToken + "/", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 401;
                await context.Response.WriteAsync("{\"ok\":false,\"description\":\"Unauthorized\"}");
                return;
            }
            var method = path[(path.LastIndexOf('/') + 1)..];
            switch (method)
            {
                case "getMe":
                    await context.Response.WriteAsync("{\"ok\":true,\"result\":{\"id\":123456789,\"is_bot\":true,\"username\":\"ci_alerts_bot\"}}");
                    break;
                case "getUpdates":
                    var updates = pendingCode is null ? "[]"
                        : $"[{{\"update_id\":500,\"message\":{{\"message_id\":1,\"chat\":{{\"id\":987654321,\"type\":\"private\"}},\"text\":\"/start {pendingCode}\"}}}}]";
                    await context.Response.WriteAsync("{\"ok\":true,\"result\":" + updates + "}");
                    break;
                case "sendMessage":
                    sent.Enqueue(JsonDocument.Parse(server!.Requests.Last().Body).RootElement.Clone());
                    await context.Response.WriteAsync("{\"ok\":true,\"result\":{\"message_id\":2}}");
                    break;
                default:
                    context.Response.StatusCode = 404;
                    await context.Response.WriteAsync("{\"ok\":false,\"description\":\"Not Found\"}");
                    break;
            }
        });

        await using var kit = await CreateAsync(database, new Dictionary<string, string?> { ["ContextIndex:Notifications:TelegramApiBaseUrl"] = api.BaseUrl });
        await kit.Store.SetSecretAsync(NotificationSecrets.TelegramBotToken, BotToken, "test", null);
        await kit.ConfigureAsync(s => s.Telegram.Enabled = true);

        var code = await kit.WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().CreateTelegramCodeAsync(kit.AdminScope, CancellationToken.None));
        Assert.Equal("ci_alerts_bot", code.BotUsername);
        Assert.Equal($"https://t.me/ci_alerts_bot?start={code.Code}", code.Link);
        Assert.Equal(8, code.Code.Length);
        // The code is stored as a hash only.
        var stored = await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationUserSettings.AsNoTracking().SingleAsync(s => s.UserId == kit.AdminId));
        Assert.NotEqual(code.Code, stored.TelegramCodeHash);

        pendingCode = code.Code;
        var (view, error) = await kit.WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().VerifyTelegramAsync(kit.AdminScope, CancellationToken.None));
        Assert.Null(error);
        Assert.True(view.Telegram.Connected);
        Assert.Equal("987654321", view.Telegram.ChatId);
        Assert.Contains(sent, m => m.GetProperty("chat_id").GetString() == "987654321");

        // Subscribe to Telegram for CPU alerts and deliver one.
        await kit.WithAsync(sp => sp.GetRequiredService<MyNotificationsService>().SavePreferencesAsync(kit.AdminScope,
            [new PreferenceChange(NotificationEventTypes.CpuHigh, NotificationChannels.Telegram, true)], CancellationToken.None));
        await kit.Publisher.PublishAsync(Cpu() with { Title = "High CPU use (97.5%)" });
        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        var delivery = (await kit.DeliveriesAsync()).Single(d => d.Channel == NotificationChannels.Telegram);
        Assert.Equal(DeliveryStatus.Sent, delivery.Status);
        var message = sent.Last();
        Assert.Equal("MarkdownV2", message.GetProperty("parse_mode").GetString());
        var text = message.GetProperty("text").GetString()!;
        Assert.Contains(@"*High CPU use \(97\.5%\)*", text, StringComparison.Ordinal);
        Assert.Contains("(https://ci.example.com/monitoring/system)", text, StringComparison.Ordinal);

        // A revoked token: permanent failure, and the token is never logged.
        await kit.Store.SetSecretAsync(NotificationSecrets.TelegramBotToken, "123456789:BBBdqTcvCH1vGWJxfSeofSAs0K5PALDzzz", "test", null);
        var failed = await kit.WithAsync(sp => sp.GetRequiredService<NotificationAdminService>().TestTelegramAsync(kit.AdminScope, null, CancellationToken.None));
        Assert.False(failed.Success);
        Assert.DoesNotContain("BBBdqTcv", failed.Error ?? "", StringComparison.Ordinal);
        Assert.All(await kit.DeliveriesAsync(), d => Assert.DoesNotContain("AAHdqTcv", d.LastError ?? "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Recipients_are_chosen_by_permission_and_the_in_app_channel_is_personal(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        var folder = Path.Combine(kit.Env.Root, "src");
        Directory.CreateDirectory(folder);
        await kit.Env.CreateProjectAsync("shop", ("docs", folder, SourceKind.Mixed));
        await kit.Env.CreateProjectAsync("hr", ("docs", folder, SourceKind.Mixed));
        await kit.WithAsync(sp => sp.GetRequiredService<UserService>().GrantAsync(TestEnvironment.Admin, "shop", PrincipalType.User, kit.ReaderId, AccessLevel.Read, CancellationToken.None));

        NotificationEvent Indexing(string project) => new()
        {
            Type = NotificationEventTypes.IndexingFailed, Severity = NotificationSeverity.Critical, Title = $"Indexing of {project} failed", ProjectId = project,
            Link = "/indexing?project=" + project, DedupKey = "project:" + project,
        };
        var shop = await kit.Publisher.FanOutAsync(Indexing("shop"), CancellationToken.None);
        Assert.Contains(shop, d => d.UserId == kit.ReaderId && d.Channel == NotificationChannels.InApp);
        Assert.Contains(shop, d => d.UserId == kit.AdminId && d.Channel == NotificationChannels.InApp);
        var hr = await kit.Publisher.FanOutAsync(Indexing("hr"), CancellationToken.None);
        Assert.DoesNotContain(hr, d => d.UserId == kit.ReaderId);
        Assert.Contains(hr, d => d.UserId == kit.AdminId);
        // Resource events are for administrators only.
        var cpu = await kit.Publisher.FanOutAsync(Cpu(), CancellationToken.None);
        Assert.DoesNotContain(cpu, d => d.UserId == kit.ReaderId);
        // Alerts already shown in the bell are not repeated as personal entries for those who see them.
        var bell = await kit.Publisher.FanOutAsync(Cpu(key: "bell") with { ShownInBell = true }, CancellationToken.None);
        Assert.DoesNotContain(bell, d => d.Channel == NotificationChannels.InApp);

        await kit.Dispatcher.RunOnceAsync(CancellationToken.None);
        var readerList = await kit.WithAsync(sp => sp.GetRequiredService<NotificationService>().ListAsync(kit.ReaderScope, false, null, 100, CancellationToken.None));
        var personal = Assert.Single(readerList.Items, n => n.Personal);
        Assert.Equal("Indexing of shop failed", personal.Title);
        Assert.Equal("/indexing?project=shop", personal.Link);
        var adminList = await kit.WithAsync(sp => sp.GetRequiredService<NotificationService>().ListAsync(kit.AdminScope, false, null, 100, CancellationToken.None));
        Assert.DoesNotContain(adminList.Items, n => n.Personal && n.Id == personal.Id);
        // The recipient acknowledges (and thereby resolves) it; nobody else can see it.
        await Assert.ThrowsAsync<NotFoundException>(() => kit.WithAsync(sp => sp.GetRequiredService<NotificationService>().AcknowledgeAsync(kit.AdminScope, personal.Id, CancellationToken.None)));
        var acknowledged = await kit.WithAsync(sp => sp.GetRequiredService<NotificationService>().AcknowledgeAsync(kit.ReaderScope, personal.Id, CancellationToken.None));
        Assert.NotNull(acknowledged.ResolvedAt);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Monitoring_alerts_are_published_once_per_occurrence_and_again_when_they_escalate(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        await using var receiver = await LocalHttpServer.StartAsync(_ => Task.CompletedTask);
        await kit.AddWebhookAsync(receiver.BaseUrl + "/hook");
        await kit.WithAsync(async sp =>
        {
            var service = new NotificationService(sp.GetRequiredService<IMonitoringDb>(), sp.GetRequiredService<NotificationCenter>(), kit.Publisher);
            await service.RaiseAsync("system:resource.disk", NotificationKinds.DiskLow, "warning", "Low disk space", "Only 8% free.", null, ["8", "40", "10"], CancellationToken.None);
            await service.RaiseAsync("system:resource.disk", NotificationKinds.DiskLow, "warning", "Low disk space", "Only 8% free.", null, ["8", "40", "10"], CancellationToken.None);
            await service.RaiseAsync("system:resource.disk", NotificationKinds.DiskLow, "critical", "Low disk space", "Only 3% free.", null, ["3", "15", "10"], CancellationToken.None);
            return 0;
        });
        var webhook = (await kit.DeliveriesAsync()).Where(d => d.Channel == NotificationChannels.Webhook).ToList();
        Assert.Equal(2, webhook.Count);
        Assert.Equal("warning", webhook[0].Severity);
        Assert.Equal("critical", webhook[1].Severity);
        // An escalation is a new message (the deduplication key includes the severity).
        Assert.All(webhook, d => Assert.Equal(DeliveryStatus.Pending, d.Status));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Users_cannot_subscribe_to_administrator_types_or_mandatory_opt_outs(TestDatabase database)
    {
        await using var kit = await CreateAsync(database);
        var service = (IServiceProvider sp) => sp.GetRequiredService<MyNotificationsService>();
        var view = await kit.WithAsync(sp => service(sp).GetAsync(kit.ReaderScope, CancellationToken.None));
        Assert.DoesNotContain(view.Types, t => t.Type == NotificationEventTypes.CpuHigh);
        Assert.DoesNotContain(view.Types, t => t.Group == NotificationGroups.Security);
        Assert.Contains(view.Types, t => t.Type == NotificationEventTypes.IndexingFailed);
        await Assert.ThrowsAsync<AccessDeniedException>(() => kit.WithAsync(sp => service(sp).SavePreferencesAsync(kit.ReaderScope,
            [new PreferenceChange(NotificationEventTypes.CpuHigh, NotificationChannels.Email, true)], CancellationToken.None)));

        await kit.ConfigureAsync(s =>
        {
            s.Types[NotificationEventTypes.IndexingFailed] = new TypePolicy { Mandatory = true };
            s.Channels[NotificationChannels.Telegram] = new ChannelPolicy { AllowUsers = false };
        });
        var mandatory = await Assert.ThrowsAsync<ValidationException>(() => kit.WithAsync(sp => service(sp).SavePreferencesAsync(kit.ReaderScope,
            [new PreferenceChange(NotificationEventTypes.IndexingFailed, NotificationChannels.Email, false)], CancellationToken.None)));
        Assert.Contains("required by an administrator", mandatory.Errors.Values.Single()[0], StringComparison.Ordinal);
        await Assert.ThrowsAsync<ValidationException>(() => kit.WithAsync(sp => service(sp).SavePreferencesAsync(kit.ReaderScope,
            [new PreferenceChange(NotificationEventTypes.IndexingFailed, NotificationChannels.Telegram, true)], CancellationToken.None)));
        // Allowed: turning on an optional channel; stored as a choice, a choice equal to the default is not stored.
        var saved = await kit.WithAsync(sp => service(sp).SavePreferencesAsync(kit.ReaderScope,
            [new PreferenceChange(NotificationEventTypes.IndexStale, NotificationChannels.Email, true), new PreferenceChange(NotificationEventTypes.IndexStale, NotificationChannels.InApp, true)],
            CancellationToken.None));
        Assert.True(saved.Types.Single(t => t.Type == NotificationEventTypes.IndexStale).Cells.Single(c => c.Channel == NotificationChannels.Email).Subscribed);
        var rows = await kit.WithAsync(async sp => await sp.GetRequiredService<INotificationsDb>().NotificationPreferences.AsNoTracking().Where(p => p.UserId == kit.ReaderId).ToListAsync());
        var row = Assert.Single(rows);
        Assert.Equal((NotificationEventTypes.IndexStale, NotificationChannels.Email, true), (row.EventType, row.Channel, row.Enabled));
    }
}
