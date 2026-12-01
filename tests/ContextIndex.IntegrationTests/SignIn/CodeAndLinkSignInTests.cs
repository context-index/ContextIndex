// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.IntegrationTests.Notifications;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using static ContextIndex.IntegrationTests.SignIn.SignInTestKit;

namespace ContextIndex.IntegrationTests.SignIn;

/// <summary>
/// Codes by e-mail, sign-in links and codes by SMS: offered only while their channel works, 6 digits valid 10 minutes and once, limited resends,
/// links bound to the browser that asked for them, the same answer for unknown accounts, the HTML layout, and the SMS providers' requests.
/// </summary>
public sealed class CodeAndLinkSignInTests
{
    /// <summary>A server with a public address, and every SMS provider request captured instead of sent.</summary>
    private sealed class Factory : WebTestFactory
    {
        public ConcurrentQueue<(HttpRequestMessage Request, string Body)> SmsRequests { get; } = new();
        public HttpStatusCode SmsStatus { get; set; } = HttpStatusCode.Created;

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:PublicBaseUrl"] = "http://localhost" };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddHttpClient(SmsSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new CaptureHandler(this));

        private sealed class CaptureHandler(Factory factory) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                factory.SmsRequests.Enqueue((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
                return new HttpResponseMessage(factory.SmsStatus) { Content = new StringContent("{}") };
            }
        }
    }

    private static async Task SmtpAsync(WebTestFactory factory, FakeSmtpServer smtp)
    {
        var store = factory.Services.GetRequiredService<NotificationSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.Email = new EmailChannelSettings { Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "ci@example.com" };
        await store.SaveAsync(settings, "test", null);
        using var scope = factory.Services.CreateScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<NotificationAdminService>().TestEmailAsync(WebTestFactory.Admin, "admin@example.com", CancellationToken.None)).Success);
    }

    private static async Task<MimeMessage> MailAsync(FakeSmtpServer smtp, int count)
    {
        for (var i = 0; i < 100 && smtp.Messages.Count < count; i++) await Task.Delay(100);
        Assert.True(smtp.Messages.Count >= count, $"Expected {count} e-mail(s), got {smtp.Messages.Count}.");
        return MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(smtp.Messages.ToArray()[count - 1].Data)));
    }

    private static string CodeIn(string? text) => Regex.Match(text ?? "", @"\b(\d{6})\b").Groups[1].Value;

    private static async Task<string> UserWithEmailAsync(WebTestFactory factory, string name)
    {
        var id = await factory.CreateUserAsync(name, Roles.Reader);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(id))!;
        user.Email = name + "@example.com";
        await users.UpdateAsync(user);
        return id;
    }

    [Fact]
    public async Task Codes_by_e_mail_are_set_up_with_a_confirmed_address_and_sign_in_once()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await using var smtp = new FakeSmtpServer();
        var id = await UserWithEmailAsync(factory, "emma");
        var scope = await ScopeAsync(factory, id);
        using (var services = factory.Services.CreateScope())
        {
            // Without working e-mail it cannot be set up.
            var methods = services.ServiceProvider.GetRequiredService<SignInMethodService>();
            Assert.False((await methods.OverviewAsync(scope, CancellationToken.None)).EmailCodesAvailable);
            var unavailable = await Assert.ThrowsAsync<ValidationException>(() => methods.StartEmailAsync(scope, Proof, "en", CancellationToken.None));
            Assert.Contains("email", unavailable.Errors.Keys);
        }
        await SmtpAsync(factory, smtp);
        var before = smtp.Messages.Count;
        using (var services = factory.Services.CreateScope())
        {
            var methods = services.ServiceProvider.GetRequiredService<SignInMethodService>();
            await Assert.ThrowsAsync<ValidationException>(() => methods.StartEmailAsync(scope, SignInProof.None, "en", CancellationToken.None));
            Assert.Equal("e•••@example.com", await methods.StartEmailAsync(scope, Proof, "en", CancellationToken.None));
            var verify = await MailAsync(smtp, before + 1);
            Assert.Equal("Confirm your e-mail address for ContextIndex", verify.Subject);
            Assert.IsType<MultipartAlternative>(verify.Body);
            await Assert.ThrowsAsync<ValidationException>(() => methods.AddCodeMethodAsync(scope, SignInMethodKinds.Email, null, "000000", CancellationToken.None));
            var added = await methods.AddCodeMethodAsync(scope, SignInMethodKinds.Email, null, CodeIn(verify.TextBody), CancellationToken.None);
            Assert.Equal("e•••@example.com", added.Target);
        }

        var client = Client(factory);
        Assert.StartsWith("/account/two-factor", await PasswordAsync(client, "emma", WebTestFactory.UserPassword), StringComparison.Ordinal);
        var page = await client.GetStringAsync("/account/two-factor");
        Assert.Contains("data-testid=\"two-factor-send\"", page, StringComparison.Ordinal);
        var methodId = Regex.Match(page, "name=\"methodId\" value=\"([0-9a-f]{32})\"").Groups[1].Value;
        var sent = await PostAsync(client, "/account/two-factor", "/account/two-factor/send", new() { ["method"] = "email", ["methodId"] = methodId });
        Assert.Equal($"/account/two-factor?method=email&methodId={methodId}&sent=1", sent);
        var mail = await MailAsync(smtp, before + 2);
        Assert.Equal("Your ContextIndex sign-in code", mail.Subject);
        Assert.Equal(["emma@example.com"], mail.To.Mailboxes.Select(m => m.Address));
        var code = CodeIn(mail.TextBody);
        Assert.Contains(code, mail.HtmlBody, StringComparison.Ordinal);
        // A second code right away: refused (wait 30 seconds).
        Assert.Contains("error=too-soon", await PostAsync(client, "/account/two-factor", "/account/two-factor/send", new() { ["method"] = "email", ["methodId"] = methodId }),
            StringComparison.Ordinal);
        Assert.EndsWith("error=invalid", await SecondStepAsync(client, "email", code == "000000" ? "111111" : "000000", methodId), StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(client, "email", code, methodId));
        // Used once.
        var other = Client(factory, "203.0.113.30");
        await PasswordAsync(other, "emma", WebTestFactory.UserPassword);
        Assert.EndsWith("error=invalid", await SecondStepAsync(other, "email", code, methodId), StringComparison.Ordinal);
        var audit = await AuditAsync(factory);
        Assert.Contains(audit, e => e.Action == "user.verification-code-sent" && e.ActorId == id && e.Details!.Contains("kind=email; to e•••@example.com", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.code-sent" && e.ActorId == id && e.Success);
        Assert.Contains(audit, e => e.Action == "login.succeeded" && e.ActorId == id && e.Details == "factors: password + email");
        Assert.All(audit, e => Assert.DoesNotContain(code, e.Details ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sign_in_links_work_once_only_in_the_browser_that_asked_and_answer_the_same_for_unknown_accounts()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await using var smtp = new FakeSmtpServer();
        var id = await UserWithEmailAsync(factory, "liam");
        await SmtpAsync(factory, smtp);
        var browser = Client(factory);
        // Off by default: neither offered nor accepted.
        Assert.DoesNotContain("data-testid=\"login-sign-in-link\"", await browser.GetStringAsync("/account/login"), StringComparison.Ordinal);
        Assert.Contains("data-testid=\"sign-in-link-unavailable\"", await browser.GetStringAsync("/account/sign-in-link"), StringComparison.Ordinal);
        await SetPolicyAsync(factory, p => p.AllowSignInLinks = true);
        Assert.Contains("data-testid=\"login-sign-in-link\"", await browser.GetStringAsync("/account/login"), StringComparison.Ordinal);

        var before = smtp.Messages.Count;
        Assert.Equal("/account/sign-in-link?sent=1", await PostAsync(browser, "/account/sign-in-link", "/account/sign-in-link", new() { ["nameOrEmail"] = "nobody@example.com" }));
        Assert.Equal("/account/sign-in-link?sent=1", await PostAsync(browser, "/account/sign-in-link", "/account/sign-in-link", new() { ["nameOrEmail"] = "LIAM" }));
        var mail = await MailAsync(smtp, before + 1);
        await Task.Delay(300);
        Assert.Equal(before + 1, smtp.Messages.Count);
        Assert.Equal("Your ContextIndex sign-in link", mail.Subject);
        var link = Regex.Match(mail.TextBody ?? "", @"http://localhost/account/sign-in-link/confirm\?token=[A-Za-z0-9_%-]+").Value;
        Assert.NotEmpty(link);
        var path = new Uri(link).PathAndQuery;

        // Opening the link signs nobody in (a mail scanner uses nothing up); another browser is refused and the link stays valid.
        var page = await browser.GetStringAsync(path);
        Assert.Contains("data-testid=\"sign-in-link-confirm-form\"", page, StringComparison.Ordinal);
        Assert.False(await SignedInAsync(browser));
        var token = Uri.UnescapeDataString(Query(path, "token")!);
        var forwarded = Client(factory, "203.0.113.31");
        Assert.Equal("/account/sign-in-link/confirm?error=browser", await PostAsync(forwarded, path, "/account/sign-in-link/confirm", new() { ["token"] = token }));
        Assert.False(await SignedInAsync(forwarded));
        Assert.Equal("/", await PostAsync(browser, path, "/account/sign-in-link/confirm", new() { ["token"] = token }));
        Assert.True(await SignedInAsync(browser));
        Assert.Equal("/account/sign-in-link/confirm?error=invalid", await PostAsync(browser, "/account/sign-in-link", "/account/sign-in-link/confirm", new() { ["token"] = token }));

        // With a second factor, the link is the first step only.
        var key = await AddAuthenticatorAsync(factory, id);
        var second = Client(factory, "203.0.113.32");
        await PostAsync(second, "/account/sign-in-link", "/account/sign-in-link", new() { ["nameOrEmail"] = "liam@example.com" });
        var next = Regex.Match((await MailAsync(smtp, before + 2)).TextBody ?? "", @"http://localhost/account/sign-in-link/confirm\?token=[A-Za-z0-9_%-]+").Value;
        var nextPath = new Uri(next).PathAndQuery;
        Assert.Equal("/account/two-factor?returnUrl=%2F", await PostAsync(second, nextPath, "/account/sign-in-link/confirm",
            new() { ["token"] = Uri.UnescapeDataString(Query(nextPath, "token")!) }));
        Assert.False(await SignedInAsync(second));
        Assert.Equal("/", await SecondStepAsync(second, "totp", AuthenticatorApp.Code(key, DateTimeOffset.UtcNow)));

        var audit = await AuditAsync(factory);
        Assert.Contains(audit, e => e.Action == "login.link-requested" && !e.Success && e.Details!.StartsWith("no enabled local account", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.link-requested" && e.Success && e.ActorId == id);
        Assert.Contains(audit, e => e.Action == "login.link-failed" && e.Details!.StartsWith("the link was opened in another browser", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.succeeded" && e.ActorId == id && e.Details == "factors: sign-in link");
        Assert.Contains(audit, e => e.Action == "login.succeeded" && e.ActorId == id && e.Details == "factors: sign-in link + totp");
        Assert.All(audit, e => Assert.DoesNotContain(token, e.Details ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sms_codes_need_a_tested_provider_and_never_stand_alone_for_administrators()
    {
        await using var factory = new Factory();
        var adminId = await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("sara", Roles.Reader);
        var admin = WebTestFactory.Admin;
        await SetPolicyAsync(factory, p =>
        {
            p.AllowSms = true;
            p.Sms = new SmsProviderSettings { Provider = SmsProviders.Twilio, TwilioAccountSid = "AC0123456789abcdef", TwilioFrom = "+41790000000" };
        });
        using (var services = factory.Services.CreateScope())
        {
            var sms = services.ServiceProvider.GetRequiredService<SmsAdministration>();
            await sms.SetSecretAsync(admin, SignInSecrets.TwilioAuthToken, "twilio-secret-token", CancellationToken.None);
            Assert.False(await services.ServiceProvider.GetRequiredService<ISmsSender>().AvailableAsync());
            Assert.True((await sms.TestAsync(admin, "+41 79 111 22 33", CancellationToken.None)).Success);
            Assert.True(await services.ServiceProvider.GetRequiredService<ISmsSender>().AvailableAsync());
        }
        var (request, body) = Assert.Single(factory.SmsRequests);
        Assert.Equal("https://api.twilio.com/2010-04-01/Accounts/AC0123456789abcdef/Messages.json", request.RequestUri!.ToString());
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("AC0123456789abcdef:twilio-secret-token")), request.Headers.Authorization!.ToString());
        Assert.Contains("To=%2B41791112233", body, StringComparison.Ordinal);
        Assert.Contains("From=%2B41790000000", body, StringComparison.Ordinal);
        // The secret is stored encrypted and never in the policy or the audit.
        using (var services = factory.Services.CreateScope())
        {
            var settings = await services.ServiceProvider.GetRequiredService<IIdentityDb>().Settings.AsNoTracking().ToListAsync();
            Assert.DoesNotContain(settings, s => s.Value.Contains("twilio-secret-token", StringComparison.Ordinal));
        }
        Assert.All(await AuditAsync(factory), e => Assert.DoesNotContain("twilio-secret-token", e.Details ?? "", StringComparison.Ordinal));

        var scope = await ScopeAsync(factory, id);
        string methodId;
        using (var services = factory.Services.CreateScope())
        {
            var methods = services.ServiceProvider.GetRequiredService<SignInMethodService>();
            var invalid = await Assert.ThrowsAsync<ValidationException>(() => methods.StartSmsAsync(scope, Proof, "079 111", "en", CancellationToken.None));
            Assert.Contains("phone", invalid.Errors.Keys);
            Assert.Equal("+41 ••••••• 44", await methods.StartSmsAsync(scope, Proof, "+41 79 222 33 44", "en", CancellationToken.None));
            var text = Uri.UnescapeDataString(factory.SmsRequests.Last().Body.Replace('+', ' '));
            var added = await methods.AddCodeMethodAsync(scope, SignInMethodKinds.Sms, "Mobile", CodeIn(text), CancellationToken.None);
            methodId = added.Id;
            // An administrator without another second factor cannot use SMS.
            var adminScope = await ScopeAsync(factory, adminId);
            var alone = await Assert.ThrowsAsync<ValidationException>(() => methods.StartSmsAsync(adminScope, Proof, "+41 79 333 44 55", "en", CancellationToken.None));
            Assert.Contains("phone", alone.Errors.Keys);
        }
        var client = Client(factory);
        await PasswordAsync(client, "sara", WebTestFactory.UserPassword);
        Assert.Equal($"/account/two-factor?method=sms&methodId={methodId}&sent=1",
            await PostAsync(client, "/account/two-factor", "/account/two-factor/send", new() { ["method"] = "sms", ["methodId"] = methodId }));
        var message = Uri.UnescapeDataString(factory.SmsRequests.Last().Body.Replace('+', ' '));
        Assert.Contains("is your sign-in code", message, StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(client, "sms", CodeIn(message), methodId));

        // A failing provider (the next test SMS fails): SMS codes are no longer sent, the page says so.
        factory.SmsStatus = HttpStatusCode.Unauthorized;
        using (var services = factory.Services.CreateScope())
            Assert.False((await services.ServiceProvider.GetRequiredService<SmsAdministration>().TestAsync(admin, "+41 79 111 22 33", CancellationToken.None)).Success);
        Assert.False(await factory.Services.GetRequiredService<ISmsSender>().AvailableAsync());
        var other = Client(factory, "203.0.113.33");
        await PasswordAsync(other, "sara", WebTestFactory.UserPassword);
        Assert.Contains("error=unavailable", await PostAsync(other, "/account/two-factor", "/account/two-factor/send", new() { ["method"] = "sms", ["methodId"] = methodId }),
            StringComparison.Ordinal);
        // Changed settings need a new test.
        factory.SmsStatus = HttpStatusCode.Created;
        using (var services = factory.Services.CreateScope())
            Assert.True((await services.ServiceProvider.GetRequiredService<SmsAdministration>().TestAsync(admin, "+41 79 111 22 33", CancellationToken.None)).Success);
        await SetPolicyAsync(factory, p => p.Sms.TwilioFrom = "+41790000001");
        Assert.False(await factory.Services.GetRequiredService<ISmsSender>().AvailableAsync());
        var audit = await AuditAsync(factory);
        Assert.Contains(audit, e => e.Action == "sign-in.sms-tested" && e.Success && e.Details!.StartsWith("test SMS to +41 ••••••• 33", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "sign-in.secret-stored" && e.Target == SignInSecrets.TwilioAuthToken);
        Assert.Contains(audit, e => e.Action == "sign-in.sms-tested" && !e.Success && e.Details!.Contains("HTTP 401", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.code-sent" && !e.Success && e.Details!.Contains("kind=sms; SMS is not working", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_http_gateway_fills_the_templates_escaped_and_sends_the_authorization_header()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        await SetPolicyAsync(factory, p =>
        {
            p.AllowSms = true;
            p.Sms = new SmsProviderSettings
            {
                Provider = SmsProviders.Http, HttpUrl = "https://sms.example.com/send?to={to}", HttpBody = "{\"text\":\"{message}\",\"to\":\"{to}\"}", HttpAuthHeader = "X-Api-Key",
            };
        });
        using var services = factory.Services.CreateScope();
        var sms = services.ServiceProvider.GetRequiredService<SmsAdministration>();
        await sms.SetSecretAsync(WebTestFactory.Admin, SignInSecrets.SmsHttpAuthValue, "gateway-key", CancellationToken.None);
        Assert.True((await sms.TestAsync(WebTestFactory.Admin, "+1 415 555 0100", CancellationToken.None)).Success);
        var (request, body) = Assert.Single(factory.SmsRequests);
        Assert.Equal("https://sms.example.com/send?to=%2B14155550100", request.RequestUri!.AbsoluteUri);
        Assert.Equal("gateway-key", request.Headers.GetValues("X-Api-Key").Single());
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal("+14155550100", json.GetProperty("to").GetString());
        Assert.StartsWith("ContextIndex: test message", json.GetProperty("text").GetString(), StringComparison.Ordinal);

        // Invalid settings are refused with field keys.
        var store = factory.Services.GetRequiredService<SignInPolicyStore>();
        var bad = (await store.GetAsync()).Clone();
        bad.Sms.HttpUrl = "http://sms.example.com/send";
        bad.Sms.HttpBody = null;
        var error = await Assert.ThrowsAsync<ValidationException>(() => store.SaveAsync(bad, "test", null));
        Assert.Contains("sms.httpUrl", error.Errors.Keys);
    }
}
