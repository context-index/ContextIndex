// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using ContextIndex.Api;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>What the database step of the setup page shows after a post: the entered values (never the password) and the checks.</summary>
public sealed record SetupDatabaseEntry
{
    public string? Host { get; init; }
    public int Port { get; init; } = 5432;
    public string? Username { get; init; }
    public string? DatabaseName { get; init; }
    public string SslMode { get; init; } = ConnectorSslModes.Prefer;
    public ConnectorTestReport? Report { get; init; }
    /// <summary>"Use PostgreSQL" was refused because a check did not pass.</summary>
    public bool Refused { get; init; }
    /// <summary>Validation and other user-facing errors (English service messages).</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];
}

/// <summary>
/// Results of the setup page's database step for the redirect that shows them (short-lived, in memory, at most
/// <see cref="Capacity"/>; keyed by an unguessable id). Holds no password.
/// </summary>
public sealed class SetupDatabaseResults(TimeProvider? timeProvider = null)
{
    public const int Capacity = 200;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (SetupDatabaseEntry Entry, DateTimeOffset Expires)> entries = new(StringComparer.Ordinal);

    public string Add(SetupDatabaseEntry entry)
    {
        var now = time.GetUtcNow();
        foreach (var (key, value) in entries)
            if (value.Expires <= now) entries.TryRemove(key, out _);
        while (entries.Count >= Capacity && entries.Keys.FirstOrDefault() is { } oldest) entries.TryRemove(oldest, out _);
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        entries[id] = (entry, now + Lifetime);
        return id;
    }

    public SetupDatabaseEntry? Get(string? id) =>
        id is not null && entries.TryGetValue(id, out var value) && value.Expires > time.GetUtcNow() ? value.Entry : null;
}

/// <summary>
/// The database step of the first-run setup (<c>/account/setup</c>): only while no user exists, antiforgery-protected forms,
/// the setup token and the sign-in rate limit, like the administrator form. Choosing another database
/// saves the selection and restarts the host in the same process (<see cref="HostRestart"/>); the page waits for the new host.
/// The entered values (the password encrypted) stay in this browser's draft (<see cref="SetupDrafts"/>), so a failed test loses nothing.
/// </summary>
public static class SetupDatabaseStep
{
    public const string IntentTest = "test";
    public const string IntentPostgres = "postgresql";
    public const string IntentSqlite = "sqlite";

    /// <summary>Longer passwords are refused by the connector validation (and not kept).</summary>
    private const int MaxPasswordLength = 1024;

    public static void MapSetupDatabaseEndpoints(this RouteGroupBuilder account)
    {
        account.MapPost("/setup/database", async (HttpContext http, SetupService setup, ISetupTokenStore tokens, FirstRunDatabaseSetup databases,
            SetupDrafts drafts, HostRestart restart, Core.Auditing.IAuditLog audit, [FromForm] string? intent, [FromForm] string? host, [FromForm] string? port,
            [FromForm] string? username, [FromForm] string? password, [FromForm] string? databaseName, [FromForm] string? sslMode,
            [FromForm] string? setupToken) =>
        {
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            var candidate = SetupTokenProof.Candidate(http, setupToken);
            if (await AccountEndpoints.RejectSetupTokenAsync(tokens.Verify(candidate), audit, "database step") is { } tokenError)
                return Results.Redirect("/account/setup?error=" + tokenError);
            SetupTokenProof.Remember(http, candidate!);
            if (databases.LockedByConfiguration) return Results.LocalRedirect("/account/setup?step=" + SetupSteps.Database);
            if (intent == IntentSqlite)
            {
                // The PostgreSQL values are not needed any more: the kept password ends here.
                drafts.Update(http, d => d with { Database = new SetupDatabaseDraft() });
                if (databases.CurrentProvider == DatabaseProvider.Sqlite) return Results.LocalRedirect("/account/setup?step=" + SetupSteps.Usage);
                await databases.UseSqliteAsync(http.RequestAborted);
                restart.Request("first-run setup selected SQLite");
                return Results.LocalRedirect("/account/setup?restarting=" + restart.BootId);
            }

            // An empty password field uses the password kept (encrypted) from an earlier post of this browser.
            var kept = drafts.Find(http)?.Database.ProtectedPassword;
            var entry = new SetupDatabaseDraft
            {
                Host = host?.Trim(), Username = username?.Trim(), DatabaseName = databaseName?.Trim() ?? "",
                Port = int.TryParse(port, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0,
                SslMode = ConnectorSslModes.All.Contains(sslMode ?? "") ? sslMode! : ConnectorSslModes.Prefer,
                ProtectedPassword = string.IsNullOrEmpty(password) ? kept : password.Length > MaxPasswordLength ? null : drafts.Protect(password),
            };
            var request = new FirstRunPostgresRequest
            {
                Host = entry.Host, Port = entry.Port, Username = entry.Username, DatabaseName = entry.DatabaseName, SslMode = entry.SslMode,
                Password = string.IsNullOrEmpty(password) ? drafts.Unprotect(kept) : password,
            };
            try
            {
                if (intent == IntentPostgres)
                {
                    var result = await databases.UsePostgresAsync(request, http.RequestAborted);
                    if (result.Saved)
                    {
                        // Saved in the selection (encrypted): the draft's copy of the values and the password end here.
                        drafts.Update(http, d => d with { Database = new SetupDatabaseDraft() });
                        restart.Request("first-run setup selected PostgreSQL");
                        return Results.LocalRedirect("/account/setup?restarting=" + restart.BootId);
                    }
                    entry = entry with { Report = result.Report, Refused = true };
                }
                else
                {
                    entry = entry with { Report = await databases.TestAsync(request, http.RequestAborted) };
                }
            }
            catch (ValidationException ex)
            {
                entry = entry with { Issues = ex.Errors.SelectMany(e => e.Value.Select(message => new SetupIssue(e.Key, message))).Distinct().ToList() };
            }
            catch (Exception ex) when (SafeErrors.IsUserFacing(ex))
            {
                entry = entry with { Issues = [new SetupIssue(null, ex.Message)] };
            }
            var draft = drafts.Update(http, d => d with { Database = entry, Result = d.Result + 1 });
            return Results.LocalRedirect("/account/setup?database=postgresql&result=" + draft.Result.ToString(CultureInfo.InvariantCulture));
        }).Audited("database.selection-saved", "management database").RequireRateLimiting(RateLimiting.AuthPolicy);

        // Polled by the restarting page: a different boot id means the new host answers.
        account.MapGet("/setup/status", (HostRestart restart) => Results.Json(new { boot = restart.BootId })).AllowAnonymous();
    }
}
