// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Notifications;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>The log store in the web host: security stream from audit events, exports, e-mail and deletion, all audited.</summary>
public sealed class LogStoreAdminTests(TelemetryExportFactory factory) : IClassFixture<TelemetryExportFactory>
{
    private async Task<(LogStoreService Service, IServiceScope Scope)> ServiceAsync()
    {
        await factory.EnsureAdminAsync();
        var scope = factory.Services.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<LogStoreService>(), scope);
    }

    private async Task<List<AuditEvent>> AuditAsync(string action)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        return await db.AuditEvents.AsNoTracking().Where(a => a.Action == action).ToListAsync();
    }

    [Fact]
    public async Task Audit_events_reach_the_security_log_and_its_deletion_is_confirmed_and_recorded()
    {
        var (service, scope) = await ServiceAsync();
        using var _ = scope;
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        await audit.WriteAsync(new AuditEvent { Actor = "mallory", Action = "login.failed", Target = "mallory", Success = false, IpAddress = "10.1.2.3", Channel = "api", Credential = "apikey:k-123" });
        await service.Store.FlushAsync();
        var security = service.Query(WebTestFactory.Admin, new LogQuery { Stream = LogStreams.Security, Text = "login.failed" }, null, 50);
        var entry = Assert.Single(security.Entries, e => e.Actor == "mallory");
        Assert.Equal(("login.failed", false, "10.1.2.3"), (entry.Action, entry.Success, entry.IpAddress));
        Assert.Equal(("api", "apikey:k-123"), (entry.Channel, entry.Credential));
        Assert.NotNull(entry.Hash);

        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(WebTestFactory.Admin, LogStreams.Security, null, "delete", CancellationToken.None));
        await Assert.ThrowsAsync<ContextIndex.Core.Security.AccessDeniedException>(() =>
            service.DeleteAsync(ContextIndex.Core.Security.AccessScope.Anonymous, LogStreams.Security, null, "DELETE", CancellationToken.None));
        var result = await service.DeleteAsync(WebTestFactory.Admin, LogStreams.Security, null, "DELETE", CancellationToken.None);
        Assert.True(result.Entries >= 1);
        Assert.NotNull(result.LastDeletedHash);
        var recorded = Assert.Single(await AuditAsync("logs.security-deleted"));
        Assert.Contains("last-hash=" + result.LastDeletedHash, recorded.Details);
        Assert.Contains("entries=" + result.Entries, recorded.Details);
        Assert.Equal("local-admin", recorded.Actor);
        // The audit log itself is untouched by the deletion.
        Assert.NotEmpty(await AuditAsync("login.failed"));
        // The deletion is the first entry of the new security log.
        await service.Store.FlushAsync();
        Assert.Contains(service.Query(WebTestFactory.Admin, new LogQuery { Stream = LogStreams.Security }, null, 50).Entries, e => e.Action == "logs.security-deleted");
    }

    [Fact]
    public async Task Exports_and_downloads_are_written_and_audited()
    {
        var (service, scope) = await ServiceAsync();
        using var _ = scope;
        factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.Tests.Export").LogWarning("Export me, =cmd|' /C calc'!A0, with \"quotes\"");
        await service.Store.FlushAsync();

        using var csv = new MemoryStream();
        var count = await service.ExportAsync(WebTestFactory.Admin, new LogQuery { Text = "Export me" }, LogExportFormats.Csv, csv, CancellationToken.None);
        Assert.Equal(1, count);
        var text = Encoding.UTF8.GetString(csv.ToArray()).TrimStart('﻿');
        Assert.StartsWith(LogStoreService.CsvHeader, text);
        Assert.Contains("\"Export me, =cmd|' /C calc'!A0, with \"\"quotes\"\"\"", text);

        using var jsonl = new MemoryStream();
        await service.ExportAsync(WebTestFactory.Admin, new LogQuery { Text = "Export me" }, LogExportFormats.JsonLines, jsonl, CancellationToken.None);
        Assert.Contains("\"category\":\"ContextIndex.Tests.Export\"", Encoding.UTF8.GetString(jsonl.ToArray()));

        using var zip = new MemoryStream();
        var files = await service.DownloadFilesAsync(WebTestFactory.Admin, LogStreams.Application, null, null, zip, CancellationToken.None);
        Assert.True(files >= 1);
        zip.Position = 0;
        using (var archive = new ZipArchive(zip)) Assert.Contains(archive.Entries, e => e.Name.StartsWith("contextindex-", StringComparison.Ordinal));

        var exported = await AuditAsync("logs.exported");
        Assert.Contains(exported, a => a.Details!.Contains("format=csv", StringComparison.Ordinal) && a.Details.Contains("text-filter", StringComparison.Ordinal));
        Assert.DoesNotContain(exported, a => a.Details!.Contains("Export me", StringComparison.Ordinal));
        Assert.NotEmpty(await AuditAsync("logs.downloaded"));
    }

    [Fact]
    public async Task Logs_are_sent_by_email_through_the_configured_smtp_server()
    {
        var (service, scope) = await ServiceAsync();
        using var _ = scope;
        await using var smtp = new FakeSmtpServer();
        var notifications = scope.ServiceProvider.GetRequiredService<NotificationSettingsStore>();
        var settings = (await notifications.GetAsync()).Clone();
        if (string.IsNullOrEmpty(settings.Email.Host))
            Assert.False((await service.EmailAsync(WebTestFactory.Admin, new LogMailRequest { To = "ops@example.org", Query = new LogQuery() }, CancellationToken.None)).Sent);
        settings.Email = new EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.org",
        };
        await notifications.SaveAsync(settings, "test", null);
        factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.Tests.Mail").LogWarning("Mail me");

        Assert.False((await service.EmailAsync(WebTestFactory.Admin, new LogMailRequest { To = "not an address", Query = new LogQuery() }, CancellationToken.None)).Sent);
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var admin = await db.Users.SingleAsync(u => u.UserName == "admin", TestContext.Current.CancellationToken);
        admin.NormalizedEmail = "OPS@EXAMPLE.ORG";
        admin.Email = "ops@example.org";
        db.NotificationUserSettings.Add(new() { UserId = admin.Id, Language = "ar" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var sent = await service.EmailAsync(WebTestFactory.Admin, new LogMailRequest { To = "ops@example.org", Query = new LogQuery { Text = "Mail me" } }, CancellationToken.None);
        Assert.True(sent.Sent, sent.Error);
        var message = Assert.Single(smtp.Messages);
        Assert.Contains(message.To, t => t.Contains("ops@example.org", StringComparison.Ordinal));
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes(message.Data));
        using var mime = await MimeKit.MimeMessage.LoadAsync(raw, TestContext.Current.CancellationToken);
        Assert.Contains("سجلات", mime.Subject);
        Assert.Contains("تصدير السجلات", mime.TextBody);
        Assert.Contains("dir=\"rtl\"", mime.HtmlBody);
        Assert.Equal("application/zip", Assert.Single(mime.Attachments).ContentType.MimeType);
        var emailed = Assert.Single(await AuditAsync("logs.emailed"), a => a.Success);
        Assert.Equal("ops@example.org", emailed.Target);
    }
}

/// <summary>A host whose configured log level is Warning (as some installations and the E2E server use).</summary>
public sealed class WarningLevelFactory : WebTestFactory
{
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["Logging:LogLevel:Default"] = "Warning" };
}

public sealed class SecurityLogLevelTests(WarningLevelFactory factory) : IClassFixture<WarningLevelFactory>
{
    [Fact]
    public async Task Audit_events_reach_the_security_log_even_when_the_configured_level_is_warning()
    {
        await factory.EnsureAdminAsync();
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent { Actor = "level-check", Action = "user.password-changed", Target = "level-check" });
        var service = scope.ServiceProvider.GetRequiredService<LogStoreService>();
        await service.Store.FlushAsync();
        Assert.Contains(service.Query(WebTestFactory.Admin, new LogQuery { Stream = LogStreams.Security }, null, 50).Entries,
            e => e.Actor == "level-check" && e.Action == "user.password-changed");
        // The application log keeps the configured level.
        Assert.DoesNotContain(service.Query(WebTestFactory.Admin, new LogQuery(), null, 200).Entries, e => e.Level == "Information" && e.Category != "ContextIndex.Modules.Identity.AuditLog");
    }
}
