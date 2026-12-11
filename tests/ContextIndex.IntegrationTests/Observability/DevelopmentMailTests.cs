// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Observability;

public sealed class DevelopmentMailTests
{
    [Theory]
    [InlineData(null, "Development", "capture")]
    [InlineData("capture", "Development", "capture")]
    [InlineData("saved", "Development", "saved")]
    [InlineData("off", "Development", "off")]
    [InlineData("capture", "Production", "saved")]
    public async Task Routes_messages_and_log_attachments_without_changing_saved_smtp(string? mode, string environment, string debugRoute)
    {
        await using var factory = new DevelopmentMailFactory(mode, environment);
        await factory.EnsureAdminAsync();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<NotificationSettingsStore>();
        var expected = debugRoute;
#if !DEBUG
        expected = "saved";
#endif
        Assert.Equal(expected, services.GetRequiredService<MailDeliveryRoute>().Mode);
        var saved = (await store.GetAsync()).Clone();
        Assert.Null(saved.Email.Host);
        Assert.Equal(expected == "capture", (await store.GetDeliverySettingsAsync()).Email.Enabled);
        saved.Email = new EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = factory.Saved.Port, Security = SmtpSecurityModes.None,
            FromAddress = "admin@example.test", UserName = "developer",
        };
        await store.SaveAsync(saved, "admin", null);
        var password = Guid.NewGuid().ToString("N");
        await store.SetSecretAsync(NotificationSecrets.SmtpPassword, password, "admin", null);
        var result = await services.GetRequiredService<EmailSender>().SendAsync(saved.Email, password, "dev@example.test",
            new EmailContent { Culture = "en", Subject = "Route test", Title = "Route test" }, "test", CancellationToken.None);
        var logs = await services.GetRequiredService<LogStoreService>().EmailAsync(WebTestFactory.Admin,
            new LogMailRequest { To = "dev@example.test", Query = new LogQuery() }, CancellationToken.None);
        Assert.Equal(expected != "off", result.Success);
        Assert.Equal(expected != "off", logs.Sent);
        Assert.Equal(expected == "capture" ? 2 : 0, factory.Capture.Messages.Count);
        Assert.Equal(expected == "saved" ? 2 : 0, factory.Saved.Messages.Count);
        Assert.All(factory.Capture.Messages, message => Assert.Null(message.User));
        Assert.All(factory.Saved.Messages, message => Assert.Equal("developer", message.User));
        store.Invalidate();
        var persisted = (await store.GetAsync()).Email;
        Assert.Equal(EmailTestRecord.FingerprintOf(saved.Email), EmailTestRecord.FingerprintOf(persisted));
        Assert.True(persisted.Enabled);
        if (expected == "capture")
        {
            var savedStore = ActivatorUtilities.CreateInstance<NotificationSettingsStore>(services, MailDeliveryRoute.Saved);
            await savedStore.RecordEmailTestAsync(saved.Email, true, null);
            var captured = (await store.GetDeliverySettingsAsync()).Email;
            await store.RecordEmailTestAsync(captured, true, null);
            Assert.True((await store.GetEmailTestAsync())?.Proves(captured));
            Assert.True((await savedStore.GetEmailTestAsync())?.Proves(saved.Email));
        }
        Assert.Equal(password, await store.GetSecretAsync(NotificationSecrets.SmtpPassword));
    }
}
