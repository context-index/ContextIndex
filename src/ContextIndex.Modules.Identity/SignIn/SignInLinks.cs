// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>A queued request for a sign-in link (the accounts are looked up in the background, so the answer does not depend on them).</summary>
internal sealed record SignInLinkRequest(string NameOrEmail, byte[] NonceHash, string Culture, string BaseUrl, string? IpAddress);

/// <summary>Why a sign-in link was not accepted (all lead to the same answer on the page).</summary>
public enum SignInLinkOutcome { Accepted, Invalid, OtherBrowser }

/// <summary>
/// Sign-in links by e-mail (docs/SECURITY.md, "Sign-in links"): passwordless, off by default, offered only while e-mail works. A request is
/// answered the same way whether an account exists or not: it is queued and handled in the background. Local, enabled accounts with an e-mail
/// address get a link valid <see cref="Lifetime"/>, used once and bound to the browser that asked for it (a random value in a cookie of that
/// browser; only its hash is kept with the link), so a forwarded or intercepted link does not work elsewhere. At most 3 links per account in
/// 15 minutes. Only hashes of links are kept, in memory. If a second factor is set up, it is still asked after the link.
/// </summary>
public sealed class SignInLinks(IServiceScopeFactory scopes, ILogger<SignInLinks> logger, AccountThrottles throttles, TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    public const string ConfirmPath = "/account/sign-in-link/confirm";

    private sealed record Pending(string UserId, byte[] NonceHash, DateTimeOffset Expires);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Pending> pending = new(StringComparer.Ordinal);
    private readonly Channel<SignInLinkRequest> queue = Channel.CreateBounded<SignInLinkRequest>(
        new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    internal ChannelReader<SignInLinkRequest> Requests => queue.Reader;

    /// <summary>A new browser nonce (stored in the browser's cookie; the server keeps only its hash with the links).</summary>
    public static string NewNonce() => ReauthenticationTokens.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static byte[] HashOf(string value) => SHA256.HashData(Encoding.ASCII.GetBytes(value));

    /// <summary>Queues a request (returns at once; nothing tells whether an account matched). False when sign-in links are not available.</summary>
    public async Task<bool> RequestAsync(string? nameOrEmail, string nonce, string culture, string? fallbackBaseUrl, string? ipAddress, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var mailer = scope.ServiceProvider.GetRequiredService<ISignInMailer>();
        if (!(await scope.ServiceProvider.GetRequiredService<SignInPolicyStore>().GetAsync(cancellationToken)).AllowSignInLinks
            || !await mailer.LinksAvailableAsync(fallbackBaseUrl, cancellationToken))
            return false;
        var value = (nameOrEmail ?? "").Trim();
        if (value.Length is 0 or > 256) return true;
        var baseUrl = (await mailer.LinkBaseUrlAsync(fallbackBaseUrl, cancellationToken))!;
        if (!queue.Writer.TryWrite(new SignInLinkRequest(value, HashOf(nonce), culture, baseUrl, ipAddress)))
            logger.LogWarning("Sign-in link requests are arriving faster than they can be sent; a request was dropped");
        return true;
    }

    /// <summary>Handles one request: finds the local accounts, applies the per-account limit, sends the links and audits.</summary>
    internal async Task ProcessAsync(SignInLinkRequest request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        var mailer = scope.ServiceProvider.GetRequiredService<ISignInMailer>();
        var normalized = users.NormalizeName(request.NameOrEmail);
        var normalizedEmail = users.NormalizeEmail(request.NameOrEmail);
        var accounts = await db.Users.Where(u => u.NormalizedUserName == normalized || (u.NormalizedEmail == normalizedEmail && u.Email != null))
            .OrderBy(u => u.UserName).Take(5).ToListAsync(cancellationToken);
        var recipients = accounts.Where(u => u.IsEnabled && u.ExternalProvider is null && !string.IsNullOrWhiteSpace(u.Email)).ToList();
        if (recipients.Count == 0)
        {
            await audit.WriteAsync(new AuditEvent { Actor = Short(request.NameOrEmail), Action = "login.link-requested", Success = false, IpAddress = request.IpAddress, Channel = AuditChannels.Ui,
                Details = "no enabled local account with an e-mail address matches; nothing sent" }, cancellationToken);
            return;
        }
        foreach (var user in recipients)
        {
            var now = time.GetUtcNow();
            if (!throttles.SignInLinks.Allows(user.Id, now))
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.link-requested", Target = user.UserName, Success = false,
                    IpAddress = request.IpAddress, Channel = AuditChannels.Ui, Details = "limit reached (3 links in 15 minutes); nothing sent" }, cancellationToken);
                continue;
            }
            throttles.SignInLinks.RecordFailure(user.Id, now);
            var token = Issue(user.Id, request.NonceHash);
            var result = await mailer.SendLinkAsync(user, user.Email!, $"{request.BaseUrl}{ConfirmPath}?token={Uri.EscapeDataString(token)}", request.Culture, cancellationToken);
            if (!result.Success) pending.TryRemove(Key(token), out _);
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.link-requested", Target = user.UserName, Success = result.Success,
                IpAddress = request.IpAddress, Channel = AuditChannels.Ui,
                Details = (result.Success ? $"sign-in link sent by e-mail (valid {(int)Lifetime.TotalMinutes} minutes, this browser only)" : "sending the sign-in link failed: " + result.Error)
                          }, cancellationToken);
        }
    }

    /// <summary>A new link token for <paramref name="userId"/>, bound to the browser nonce hash.</summary>
    internal string Issue(string userId, byte[] nonceHash)
    {
        var now = time.GetUtcNow();
        if (pending.Count > 10_000)
            foreach (var (key, value) in pending)
                if (value.Expires <= now) pending.TryRemove(key, out _);
        var token = ReauthenticationTokens.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        pending[Key(token)] = new Pending(userId, nonceHash, now + Lifetime);
        return token;
    }

    /// <summary>
    /// The account of a link opened in the browser with <paramref name="nonce"/>; the link is used up. A link opened in another browser is
    /// refused and stays valid for the browser that asked for it (its nonce has 256 bits, so it cannot be guessed).
    /// </summary>
    public (SignInLinkOutcome Outcome, string? UserId) Redeem(string? token, string? nonce)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128 || !pending.TryGetValue(Key(token), out var entry) || entry.Expires <= time.GetUtcNow())
            return (SignInLinkOutcome.Invalid, null);
        var given = HashOf(nonce is { Length: > 0 and <= 128 } ? nonce : "-");
        if (!CryptographicOperations.FixedTimeEquals(given, entry.NonceHash)) return (SignInLinkOutcome.OtherBrowser, entry.UserId);
        return pending.TryRemove(Key(token), out _) ? (SignInLinkOutcome.Accepted, entry.UserId) : (SignInLinkOutcome.Invalid, null);
    }

    private static string Key(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private static string Short(string value) => value.Length <= 100 ? value : value[..100];
}

/// <summary>Sends the queued sign-in links (web host).</summary>
public sealed class SignInLinkWorker(SignInLinks links, ILogger<SignInLinkWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var request in links.Requests.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await links.ProcessAsync(request, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "A sign-in link request failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
