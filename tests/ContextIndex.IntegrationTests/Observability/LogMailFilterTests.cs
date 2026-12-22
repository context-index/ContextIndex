// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>
/// The filters named in a log e-mail: the level and channel of the request are free text, so only the level the reader applies and the
/// known channel names are looked up in the resources; the request text is never a resource key or a format string.
/// </summary>
public sealed class LogMailFilterTests(TelemetryExportFactory factory) : IClassFixture<TelemetryExportFactory>
{
    [Fact]
    public async Task Level_and_channel_filters_are_named_from_known_values_only()
    {
        await factory.EnsureAdminAsync();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<LogStoreService>();
        await using var smtp = new FakeSmtpServer();
        var notifications = scope.ServiceProvider.GetRequiredService<NotificationSettingsStore>();
        var settings = (await notifications.GetAsync()).Clone();
        settings.Email = new EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.org",
        };
        await notifications.SaveAsync(settings, "test", null);
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var admin = await db.Users.SingleAsync(u => u.UserName == "admin", TestContext.Current.CancellationToken);
        admin.NormalizedEmail = "FILTERS@EXAMPLE.ORG";
        admin.Email = "filters@example.org";
        db.NotificationUserSettings.Add(new() { UserId = admin.Id, Language = "en" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        async Task<string> MailAsync(LogQuery query)
        {
            var before = smtp.Messages.Count;
            var sent = await service.EmailAsync(WebTestFactory.Admin, new LogMailRequest { To = "filters@example.org", Query = query }, CancellationToken.None);
            Assert.True(sent.Sent, sent.Error);
            Assert.Equal(before + 1, smtp.Messages.Count);
            using var raw = new MemoryStream(Encoding.UTF8.GetBytes(smtp.Messages.Last().Data));
            using var mime = await MimeKit.MimeMessage.LoadAsync(raw, TestContext.Current.CancellationToken);
            return mime.TextBody ?? "";
        }

        // An unknown level is named as the level the reader applies to it (Information); an unknown channel is shown as entered, not formatted.
        var unknown = await MailAsync(new LogQuery { MinLevel = "{0}{1}", Channel = " {0} " });
        Assert.Contains("Information", unknown, StringComparison.Ordinal);
        Assert.DoesNotContain("{0}{1}", unknown, StringComparison.Ordinal);
        Assert.Contains("{0}", unknown, StringComparison.Ordinal);

        // Known values get their translated names, whatever the case of the channel.
        var known = await MailAsync(new LogQuery { MinLevel = "Error", Channel = "API" });
        Assert.Contains("Error", known, StringComparison.Ordinal);
        Assert.Contains("HTTP API", known, StringComparison.Ordinal);
    }
}
