// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Setup;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The first-run setup token: only a hash and the expiry are stored (owner-only file), it expires, a new one replaces the old one (from
/// the setup page, limited to one per minute, and from the command-line tool), and it stops working once the first administrator exists.
/// </summary>
public sealed class SetupTokenTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-setup-token-" + Guid.NewGuid().ToString("N")[..10]);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Only_the_hash_and_the_expiry_are_stored_in_an_owner_only_file()
    {
        var store = new SetupTokenFile(directory, TimeSpan.FromMinutes(30));
        var token = store.Issue();
        Assert.Matches("^[A-KM-NP-Z2-9]{5}(-[A-KM-NP-Z2-9]{5}){3}$", token.Value);
        Assert.Equal(TimeSpan.FromMinutes(30), token.ExpiresAt - token.IssuedAt);
        var content = File.ReadAllText(store.FilePath);
        Assert.DoesNotContain(token.Value, content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(token.Value.Replace("-", "", StringComparison.Ordinal), content, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("\"hash\": \"[0-9a-f]{64}\"", content);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        if (OperatingSystem.IsWindows())
        {
            var acl = new FileInfo(store.FilePath).GetAccessControl();
            Assert.True(acl.AreAccessRulesProtected);
            var everyone = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null);
            var users = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
            foreach (System.Security.AccessControl.FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)))
            {
                Assert.NotEqual(everyone, rule.IdentityReference);
                Assert.NotEqual(users, rule.IdentityReference);
            }
        }
        else
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
        }
    }

    [Fact]
    public void Tokens_are_checked_in_any_case_expire_and_are_replaced_by_a_new_one()
    {
        var clock = new Clock(DateTimeOffset.UtcNow);
        var store = new SetupTokenFile(directory, TimeSpan.FromMinutes(30), clock);
        Assert.Equal(SetupTokenCheck.Missing, store.Verify("AAAAA-BBBBB-CCCCC-DDDDD"));
        Assert.False(store.GetState().Exists);
        var token = store.Issue();
        Assert.Equal(SetupTokenCheck.Valid, store.Verify(token.Value));
        Assert.Equal(SetupTokenCheck.Valid, store.Verify(" " + token.Value.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal) + " "));
        Assert.Equal(SetupTokenCheck.Invalid, store.Verify("AAAAA-BBBBB-CCCCC-DDDDD"));
        Assert.Equal(SetupTokenCheck.Invalid, store.Verify(""));
        Assert.Equal(SetupTokenCheck.Invalid, store.Verify(new string('A', 500)));

        clock.Now += TimeSpan.FromMinutes(31);
        Assert.Equal(SetupTokenCheck.Expired, store.Verify(token.Value));
        Assert.True(store.GetState().Expired);

        var next = store.Issue();
        Assert.Equal(SetupTokenCheck.Invalid, store.Verify(token.Value));
        Assert.Equal(SetupTokenCheck.Valid, store.Verify(next.Value));
        // Another process (the command-line tool) sees the same token.
        Assert.Equal(SetupTokenCheck.Valid, new SetupTokenFile(directory, TimeSpan.FromMinutes(30), clock).Verify(next.Value));
        store.Revoke();
        Assert.Equal(SetupTokenCheck.Missing, store.Verify(next.Value));
    }

    [Fact]
    public void The_banner_shows_the_token_expiry_and_address_with_colours_only_for_a_terminal()
    {
        var token = new IssuedSetupToken("ABCDE-FGHJK-MNPQR-STUVW", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(30));
        var lines = SetupTokenBanner.Lines(token, "http://localhost:5184/account/setup");
        var plain = SetupTokenBanner.Render(lines, colors: false);
        Assert.Contains("ABCDE-FGHJK-MNPQR-STUVW", plain, StringComparison.Ordinal);
        Assert.Contains("http://localhost:5184/account/setup", plain, StringComparison.Ordinal);
        Assert.Contains("Valid for:    30 minutes (until ", plain, StringComparison.Ordinal);
        // The zone is spelled out, so a server on UTC (a container) does not look an hour off to a reader in another zone.
        Assert.Matches(@"until \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC[+-]\d{2}:\d{2}\)", plain);
        Assert.Matches(@"^12:30 UTC[+-]\d{2}:\d{2}$", SetupTokenBanner.ServerTime(new DateTimeOffset(2026, 12, 10, 12, 30, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 10, 12, 30, 0))), "HH:mm"));
        Assert.Contains("contextindex setup-token --new", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\u001b[", plain, StringComparison.Ordinal);
        Assert.Contains("\u001b[", SetupTokenBanner.Render(lines, colors: true), StringComparison.Ordinal);
        var log = new LogCapture();
        var console = new StringWriter();
        SetupTokenBanner.Show(token, null, log.CreateLogger("test"), console, colors: false);
        Assert.Contains("ABCDE-FGHJK-MNPQR-STUVW", console.ToString(), StringComparison.Ordinal);
        Assert.Contains("ABCDE-FGHJK-MNPQR-STUVW", log.AllText, StringComparison.Ordinal);
    }

    private static async Task<string?> PostSetupAsync(HttpClient client, string? setupToken)
    {
        // The token step always has a form (after the token was accepted, /account/setup opens the database step).
        var antiforgery = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup?step=token");
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery, ["userName"] = "owner", ["displayName"] = "Owner",
            ["password"] = WebTestFactory.AdminPassword, ["confirmPassword"] = WebTestFactory.AdminPassword,
        };
        if (setupToken is not null) form["setupToken"] = setupToken;
        return (await client.PostAsync("/account/setup", new FormUrlEncodedContent(form))).Headers.Location?.ToString();
    }

    [Fact]
    public async Task An_expired_token_is_refused_with_its_own_message_and_setup_ends_the_token()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        // A token issued 31 minutes ago.
        var old = new SetupTokenFile(factory.DataDirectory, TimeSpan.FromMinutes(30), new Clock(DateTimeOffset.UtcNow.AddMinutes(-31))).Issue();
        Assert.Equal("/account/setup?error=token-expired", await PostSetupAsync(client, old.Value));
        Assert.Contains("data-testid=\"setup-token-expired\"", await client.GetStringAsync("/account/setup"), StringComparison.Ordinal);

        var token = factory.IssueSetupToken();
        Assert.Equal(WebTestFactory.AfterSetupLocation, await PostSetupAsync(client, token));
        var store = factory.Services.GetRequiredService<ISetupTokenStore>();
        Assert.False(store.GetState().Exists);
        Assert.Equal(SetupTokenCheck.Missing, store.Verify(token));
        using var scope = factory.Services.CreateScope();
        var actions = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Select(a => a.Action).ToListAsync();
        Assert.Contains("setup.token-issued", actions);
        Assert.Contains("setup.token-rejected", actions);
        Assert.Contains("setup.completed", actions);
        Assert.Contains("user.recovery-codes-invalidated", actions);
    }

    [Fact]
    public async Task The_server_issues_a_token_at_start_and_the_setup_page_requests_new_ones_at_most_once_a_minute()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var store = factory.Services.GetRequiredService<ISetupTokenStore>();
        // Issued while the host started (shown in the console banner and the log).
        Assert.True(store.GetState() is { Exists: true, Expired: false });
        var client = factory.CreateClientFrom("203.0.113.40");
        async Task<string?> RequestAsync()
        {
            var antiforgery = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup");
            return (await client.PostAsync("/account/setup/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = antiforgery })))
                .Headers.Location?.ToString();
        }

        Assert.Equal("/account/setup?token=wait", await RequestAsync());
        // The last token is older than a minute: a new one is issued and the previous one stops working.
        var previous = new SetupTokenFile(factory.DataDirectory, TimeSpan.FromMinutes(30), new Clock(DateTimeOffset.UtcNow.AddMinutes(-2))).Issue();
        Assert.Equal("/account/setup?token=issued", await RequestAsync());
        Assert.Equal(SetupTokenCheck.Invalid, store.Verify(previous.Value));
        Assert.Equal("/account/setup?token=wait", await RequestAsync());
        var page = await client.GetStringAsync("/account/setup?token=issued");
        Assert.Contains("data-testid=\"setup-token-issued\"", page, StringComparison.Ordinal);
        Assert.Contains("contextindex setup-token --new", WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var events = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().ToListAsync();
            Assert.Equal(2, events.Count(e => e.Action == "setup.token-issue-refused" && !e.Success));
            Assert.Contains(events, e => e.Action == "setup.token-issued" && e.Details!.Contains("channel=system", StringComparison.Ordinal));
            Assert.Contains(events, e => e.Action == "setup.token-issued" && e.Details!.Contains("renewed", StringComparison.Ordinal) && e.IpAddress is not null);
            Assert.All(events, e => Assert.DoesNotContain(previous.Value, e.Details ?? "", StringComparison.Ordinal));
        }
        // Without the antiforgery token nothing is issued.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/account/setup/token", new FormUrlEncodedContent([]))).StatusCode);
    }

    [Fact]
    public async Task A_token_entered_once_is_remembered_by_the_browser_until_setup_completes()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        var token = factory.IssueSetupToken();
        var antiforgery = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup");
        // The database step with the token (a PostgreSQL test against a closed port): accepted, the browser keeps a proof.
        var database = await client.PostAsync("/account/setup/database", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery, ["intent"] = "test", ["host"] = "127.0.0.1", ["port"] = "1", ["username"] = "x", ["databaseName"] = "x",
            ["setupToken"] = token,
        }));
        Assert.StartsWith("/account/setup?database=postgresql&result=", database.Headers.Location?.ToString(), StringComparison.Ordinal);
        // The setup page now opens on the database step (the token step stays reachable).
        Assert.Contains("data-step=\"database\"", await client.GetStringAsync("/account/setup"), StringComparison.Ordinal);
        Assert.Contains("data-testid=\"setup-token-places\"", await client.GetStringAsync("/account/setup?step=token"), StringComparison.Ordinal);
        // The administrator form without the token: the proof is used.
        Assert.Equal(WebTestFactory.AfterSetupLocation, await PostSetupAsync(client, null));
    }

    [Fact]
    public async Task The_command_line_tool_issues_a_token_the_server_accepts()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var status = await CliRunner.RunAsync(factory.DataDirectory, null, "setup-token");
        Assert.Equal(0, status.ExitCode);
        Assert.Contains("contextindex setup-token --new", status.Output, StringComparison.Ordinal);
        Assert.Contains("valid for", status.Output, StringComparison.Ordinal);

        var issued = await CliRunner.RunAsync(factory.DataDirectory, null, "setup-token", "--new");
        Assert.Equal(0, issued.ExitCode);
        var token = Regex.Match(issued.Output, "Setup token:\\s+([A-Z2-9]{5}(?:-[A-Z2-9]{5}){3})").Groups[1].Value;
        Assert.NotEmpty(token);
        Assert.Equal(SetupTokenCheck.Valid, factory.Services.GetRequiredService<ISetupTokenStore>().Verify(token));
        var client = factory.CreateClientFrom("203.0.113.41");
        Assert.Equal(WebTestFactory.AfterSetupLocation, await PostSetupAsync(client, token));

        var after = await CliRunner.RunAsync(factory.DataDirectory, null, "setup-token", "--new");
        Assert.Equal(2, after.ExitCode);
        Assert.Contains("Setup is complete", after.Error, StringComparison.Ordinal);
        Assert.False(factory.Services.GetRequiredService<ISetupTokenStore>().GetState().Exists);
    }
}
