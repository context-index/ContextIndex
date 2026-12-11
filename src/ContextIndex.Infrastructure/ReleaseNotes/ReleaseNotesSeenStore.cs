// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.ReleaseNotes;

/// <summary>What a user has seen of the release notes (the in-app "What's new", docs/UPDATES.md).</summary>
/// <param name="SeenVersion">The installed version (without build metadata) whose release notes the user last opened.</param>
/// <param name="NoticeDismissedVersion">The version whose "ContextIndex was updated" notice the user dismissed.</param>
public sealed record ReleaseNotesSeen(string? SeenVersion, string? NoticeDismissedVersion, DateTimeOffset UpdatedAt);

/// <summary>Per-user release notes state (one small row per user in the management database's <c>ci_settings</c>).</summary>
public interface IReleaseNotesSeenStore
{
    Task<ReleaseNotesSeen?> GetAsync(string userId, CancellationToken cancellationToken);

    /// <summary>Records that the user has seen the notes of <paramref name="version"/> (opening the page, or the first visit of a user).</summary>
    Task<ReleaseNotesSeen> MarkSeenAsync(string userId, string version, CancellationToken cancellationToken);

    /// <summary>Records that the user dismissed the update notice for <paramref name="version"/> (the badge stays until the page is opened).</summary>
    Task<ReleaseNotesSeen> DismissNoticeAsync(string userId, string version, CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="IReleaseNotesSeenStore"/> on the existing key/value settings table: key <c>release-notes.seen:&lt;user id&gt;</c>, a JSON
/// value. No schema change, works on SQLite and PostgreSQL; the row holds two version strings and a time stamp, nothing else.
/// </summary>
public sealed class ReleaseNotesSeenStore(ContextIndexDbContext db) : IReleaseNotesSeenStore
{
    public const string KeyPrefix = "release-notes.seen:";
    private const int MaxVersionLength = 128;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim WriteGate = new(1, 1);

    /// <summary>The settings key of a user (user ids longer than the key column allows are hashed).</summary>
    public static string KeyFor(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return KeyPrefix.Length + userId.Length <= 128
            ? KeyPrefix + userId
            : KeyPrefix + "sha256-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(userId)));
    }

    public async Task<ReleaseNotesSeen?> GetAsync(string userId, CancellationToken cancellationToken)
    {
        var key = KeyFor(userId);
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        return row is null ? null : Read(row.Value);
    }

    public Task<ReleaseNotesSeen> MarkSeenAsync(string userId, string version, CancellationToken cancellationToken) =>
        UpdateAsync(userId, current => current with { SeenVersion = Clean(version) }, cancellationToken);

    public Task<ReleaseNotesSeen> DismissNoticeAsync(string userId, string version, CancellationToken cancellationToken) =>
        UpdateAsync(userId, current => current with { NoticeDismissedVersion = Clean(version) }, cancellationToken);

    private async Task<ReleaseNotesSeen> UpdateAsync(string userId, Func<ReleaseNotesSeen, ReleaseNotesSeen> change, CancellationToken cancellationToken)
    {
        // Writes are rare (once per user and version): one at a time in this process, so that several tabs opened at once neither race
        // on inserting the row nor overwrite each other's change. Other processes (a second web host) are covered by the retry below.
        await WriteGate.WaitAsync(cancellationToken);
        try
        {
            return await UpdateCoreAsync(userId, change, cancellationToken);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    private async Task<ReleaseNotesSeen> UpdateCoreAsync(string userId, Func<ReleaseNotesSeen, ReleaseNotesSeen> change, CancellationToken cancellationToken)
    {
        var key = KeyFor(userId);
        for (var attempt = 0; ; attempt++)
        {
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
            var current = (row is null ? null : Read(row.Value)) ?? new ReleaseNotesSeen(null, null, DateTimeOffset.UtcNow);
            var next = change(current) with { UpdatedAt = DateTimeOffset.UtcNow };
            var json = JsonSerializer.Serialize(next, Json);
            if (row is null) db.Settings.Add(row = new SettingEntry { Key = key, Value = json, UpdatedBy = "release-notes" });
            else
            {
                row.Value = json;
                row.UpdatedAt = next.UpdatedAt;
            }
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return next;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Two tabs recorded the first visit at the same time (duplicate key): read the other write and apply ours on top.
                db.ChangeTracker.Clear();
            }
        }
    }

    private static ReleaseNotesSeen? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ReleaseNotesSeen>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Clean(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        var value = version.Trim();
        return value.Length > MaxVersionLength ? value[..MaxVersionLength] : value;
    }
}
