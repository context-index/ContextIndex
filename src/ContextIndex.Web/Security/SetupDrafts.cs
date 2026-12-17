// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Storage;
using Microsoft.AspNetCore.DataProtection;

namespace ContextIndex.Web.Security;

/// <summary>A problem of a setup step: the field it belongs to (null: the step as a whole) and its text (a resource key or a service message).</summary>
public sealed record SetupIssue(string? Field, string Text, bool IsResourceKey = false);

/// <summary>What the database step keeps between posts. The password only encrypted (<see cref="ProtectedPassword"/>), never in clear text.</summary>
public sealed record SetupDatabaseDraft
{
    public string? Host { get; init; }
    public int Port { get; init; } = 5432;
    public string? Username { get; init; }
    public string DatabaseName { get; init; } = "contextindex";
    public string SslMode { get; init; } = ConnectorSslModes.Prefer;

    /// <summary>
    /// The PostgreSQL password, encrypted with the installation's Data Protection keys (<see cref="SetupDrafts.Protect"/>), so a further test
    /// or "Use PostgreSQL" works without typing it again. Never sent back to the browser, never written to a file or a log.
    /// </summary>
    public string? ProtectedPassword { get; init; }

    /// <summary>The checks of the last test or of a refused "Use PostgreSQL".</summary>
    public ConnectorTestReport? Report { get; init; }

    /// <summary>"Use PostgreSQL" was refused because a check did not pass.</summary>
    public bool Refused { get; init; }

    /// <summary>Validation and other user-facing errors of the last post.</summary>
    public IReadOnlyList<SetupIssue> Issues { get; init; } = [];
}

/// <summary>What the administrator step keeps after a refused post (never the passwords).</summary>
public sealed record SetupAdministratorDraft
{
    public string UserName { get; init; } = "admin";
    public string DisplayName { get; init; } = "Administrator";
    public IReadOnlyList<SetupIssue> Issues { get; init; } = [];
}

/// <summary>The choice of the models step, applied when the administrator is created.</summary>
public sealed record SetupModelsDraft
{
    public string? Embedding { get; init; }
    public string? Chat { get; init; }
    public bool LicensesAccepted { get; init; }
    public IReadOnlyList<SetupIssue> Issues { get; init; } = [];
}

/// <summary>The values a browser entered on the setup page so far: kept on the server, so no post, error or reload loses them.</summary>
public sealed record SetupDraft
{
    public SetupDatabaseDraft Database { get; init; } = new();
    /// <summary>Null until the models step was posted.</summary>
    public SetupModelsDraft? Models { get; init; }
    public SetupAdministratorDraft Administrator { get; init; } = new();
    /// <summary>The usage statistics choice of its step (both pre-selected, as the step shows them).</summary>
    public bool UsageStatistics { get; init; } = true;
    public bool FeatureUsage { get; init; } = true;

    /// <summary>
    /// Number of the last post. The redirect after a post names it (<c>result=n</c>): the page shows the issues and the test result of
    /// that post (also after a reload of the same address), but not on a later visit of the step.
    /// </summary>
    public int Result { get; init; }
}

/// <summary>
/// The setup page's drafts (<see cref="SetupDraft"/>): in memory, keyed by an unguessable id in an HttpOnly, SameSite=Strict cookie for
/// the setup pages that holds only that id, at most <see cref="Capacity"/> drafts, each for <see cref="Lifetime"/> after its last use
/// and never beyond the setup (removed when the administrator is created; a restart of the host empties the store). The only secret
/// a draft holds is the PostgreSQL password of the database step, encrypted with Data Protection; the administrator's password is
/// never kept (it is used for the one request that creates the account).
/// </summary>
public sealed partial class SetupDrafts(IDataProtectionProvider protection, TimeProvider? timeProvider = null)
{
    public const string CookieName = "ContextIndex.SetupDraft";
    public const int Capacity = 200;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private const string PasswordPurpose = "ContextIndex.Setup.DraftPassword.v1";

    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly IDataProtector protector = protection.CreateProtector(PasswordPurpose);
    private readonly ConcurrentDictionary<string, (SetupDraft Draft, DateTimeOffset Expires)> drafts = new(StringComparer.Ordinal);

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    /// <summary>The draft of this browser, or null (none, expired or removed).</summary>
    public SetupDraft? Find(HttpContext http)
    {
        if (IdOf(http) is not { } id || !drafts.TryGetValue(id, out var value)) return null;
        var now = time.GetUtcNow();
        if (value.Expires <= now)
        {
            drafts.TryRemove(id, out _);
            return null;
        }
        drafts.TryUpdate(id, (value.Draft, now + Lifetime), value);
        return value.Draft;
    }

    /// <summary>Changes the draft of this browser (a new one, and its cookie, when it has none) and returns the changed draft.</summary>
    public SetupDraft Update(HttpContext http, Func<SetupDraft, SetupDraft> change)
    {
        var now = time.GetUtcNow();
        var id = IdOf(http);
        if (id is null || !drafts.ContainsKey(id))
        {
            Prune(now);
            id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            http.Response.Cookies.Append(CookieName, id, new CookieOptions
            {
                HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/account/setup", IsEssential = true, Secure = http.Request.IsHttps,
            });
            // The id of this request too: a second update in the same request finds the draft.
            http.Items[CookieName] = id;
        }
        var updated = drafts.AddOrUpdate(id, _ => (change(new SetupDraft()), now + Lifetime), (_, old) => (change(old.Draft), now + Lifetime));
        return updated.Draft;
    }

    /// <summary>Ends the draft of this browser (setup complete): removed from memory, the cookie deleted.</summary>
    public void Remove(HttpContext http)
    {
        if (IdOf(http) is { } id) drafts.TryRemove(id, out _);
        http.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/account/setup" });
    }

    /// <summary>Number of drafts in memory (tests).</summary>
    public int Count => drafts.Count;

    public string Protect(string password) => protector.Protect(password);

    /// <summary>The kept password, or null (none, or the keys changed).</summary>
    public string? Unprotect(string? protectedPassword)
    {
        if (string.IsNullOrEmpty(protectedPassword)) return null;
        try
        {
            return protector.Unprotect(protectedPassword);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static string? IdOf(HttpContext http)
    {
        if (http.Items.TryGetValue(CookieName, out var own) && own is string current) return current;
        return http.Request.Cookies.TryGetValue(CookieName, out var value) && value is not null && IdPattern().IsMatch(value) ? value : null;
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, value) in drafts)
            if (value.Expires <= now) drafts.TryRemove(key, out _);
        while (drafts.Count >= Capacity && drafts.OrderBy(d => d.Value.Expires).Select(d => d.Key).FirstOrDefault() is { } oldest) drafts.TryRemove(oldest, out _);
    }

    /// <summary>
    /// True for a host that names this machine (localhost, 127.0.0.0/8, ::1): inside a container that is the container itself, not the
    /// machine that runs Docker (the setup page then shows how to reach the database instead).
    /// </summary>
    public static bool IsLoopbackHost(string? host)
    {
        var value = host?.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(value)) return false;
        if (value == "localhost" || value.EndsWith(".localhost", StringComparison.Ordinal)) return true;
        return IPAddress.TryParse(value.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }

    /// <summary>
    /// True when ContextIndex runs in a container (<c>DOTNET_RUNNING_IN_CONTAINER=true</c>, set by the official image; from the configuration
    /// or the process environment, as the plugin catalog reads it).
    /// </summary>
    public static bool InContainer(IConfiguration? configuration) =>
        string.Equals(configuration?["DOTNET_RUNNING_IN_CONTAINER"] ?? Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true",
            StringComparison.OrdinalIgnoreCase);
}
