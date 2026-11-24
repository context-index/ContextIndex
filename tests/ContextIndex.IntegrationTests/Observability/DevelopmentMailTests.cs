using ContextIndex.Infrastructure.Logging;
using ContextIndex.IntegrationTests.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>A development host started by the Aspire AppHost (ContextIndex:DevMail set) with a fake SMTP server standing in for MailDev.</summary>
public sealed class DevelopmentMailFactory : WebTestFactory
{
    public FakeSmtpServer Smtp { get; } = new();

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["ContextIndex:DevMail:SmtpHost"] = "127.0.0.1",
        ["ContextIndex:DevMail:SmtpPort"] = Smtp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["ContextIndex:DevMail:WebUrl"] = "http://127.0.0.1:1080",
    };

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Smtp.DisposeAsync();
    }
}

public sealed class DevelopmentMailTests(DevelopmentMailFactory factory) : IClassFixture<DevelopmentMailFactory>
{
    [Fact]
    public async Task Empty_smtp_settings_get_the_development_mail_server_and_mail_works_out_of_the_box()
    {
        await factory.EnsureAdminAsync();
        var store = factory.Services.GetRequiredService<NotificationSettingsStore>();
        var mail = new DevelopmentMail(factory.Services.GetRequiredService<IConfiguration>(), store, NullLogger<DevelopmentMail>.Instance);
        // The hosted service may have applied it already; either way the settings now name the development server.
        await mail.ApplyAsync(CancellationToken.None);
        store.Invalidate();
        var email = (await store.GetAsync()).Email;
        Assert.Equal(("127.0.0.1", factory.Smtp.Port, SmtpSecurityModes.None, true), (email.Host, email.Port, email.Security, email.Enabled));
        Assert.Equal(DevelopmentMail.FromAddress, email.FromAddress);

        using (var scope = factory.Services.CreateScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<LogStoreService>().EmailAsync(WebTestFactory.Admin,
                new LogMailRequest { To = "dev@example.org", Query = new LogQuery() }, CancellationToken.None);
            Assert.True(result.Sent, result.Error);
        }
        Assert.Single(factory.Smtp.Messages);

        // Saved settings that name a server are never overwritten.
        var saved = (await store.GetAsync()).Clone();
        saved.Email.Host = "smtp.example.org";
        saved.Email.Port = 587;
        saved.Email.Security = SmtpSecurityModes.StartTls;
        await store.SaveAsync(saved, "admin", null);
        Assert.False(await mail.ApplyAsync(CancellationToken.None));
        store.Invalidate();
        Assert.Equal("smtp.example.org", (await store.GetAsync()).Email.Host);
    }
}
