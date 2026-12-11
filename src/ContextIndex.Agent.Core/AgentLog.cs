// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Agent;

/// <summary>
/// The agent's log: one file per day (<c>agent-YYYYMMDD.log</c>) in the log directory, kept for 7 days. Every line passes through
/// <see cref="SecretPatterns.Redact"/>, so a device token (<c>cid_…</c>) or another secret never reaches the file; file contents are never
/// logged. Local paths appear only in this local log. Optionally mirrored to a writer (<c>run</c> in the foreground).
/// </summary>
public sealed class AgentLog
{
    public const int RetentionDays = 7;
    private readonly string? directory;
    private readonly object gate = new();

    public AgentLog(string? directory, TextWriter? mirror = null)
    {
        this.directory = directory;
        Mirror = mirror;
        if (directory is not null) Prune(directory, DateTime.UtcNow);
    }

    /// <summary>A log that writes nowhere (tests, commands that must not create files).</summary>
    public static AgentLog None { get; } = new(null);

    /// <summary>Also writes each line here (without the time stamp).</summary>
    public TextWriter? Mirror { get; set; }

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        var text = SecretPatterns.Redact(message.ReplaceLineEndings(" "), out _);
        lock (gate)
        {
            Mirror?.WriteLine(level == "INFO" ? text : level.ToLowerInvariant() + ": " + text);
            if (directory is null) return;
            try
            {
                AgentPaths.CreatePrivateDirectory(directory);
                var now = DateTime.UtcNow;
                var file = Path.Combine(directory, "agent-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
                File.AppendAllText(file, now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) + " " + level + " " + text + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A full disk or a missing permission must not stop the sync.
            }
        }
    }

    /// <summary>Deletes log files older than <see cref="RetentionDays"/> days.</summary>
    internal static void Prune(string directory, DateTime now)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            foreach (var file in Directory.EnumerateFiles(directory, "agent-*.log"))
            {
                var stamp = Path.GetFileNameWithoutExtension(file)["agent-".Length..];
                if (DateTime.TryParseExact(stamp, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)
                    && day < now.Date.AddDays(-RetentionDays))
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Pruning is best effort.
        }
    }
}
