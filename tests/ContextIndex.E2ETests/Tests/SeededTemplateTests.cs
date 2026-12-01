// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Data.Sqlite;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The copy of the <see cref="SeededTemplate"/> every seeded fixture starts on. Transient files that appear and vanish in the template
/// while it is copied (SQLite's <c>-wal</c>/<c>-shm</c> companions, temporary files of a scanner or indexer: a vanished
/// <c>CONTEXTINDEX.DB-SHM.tmp</c> once failed whole test classes at 0 ms) are never copied and never fail the copy, and the copy holds the
/// complete seeded state without them.
/// </summary>
public sealed class SeededTemplateTests
{
    private const int Copies = 40;

    [Fact]
    public async Task Copies_ignore_transient_files_that_vanish_while_the_template_is_copied()
    {
        var template = await SeededTemplate.GetAsync();
        Assert.SkipWhen(template is null, "This environment does not store the installation in SQLite files.");
        var data = Path.Combine(template.Root, "data");
        // Only names a copy skips: they never reach another fixture's copy that runs at the same time.
        var transient = Enumerable.Range(0, 16).Select(i => Path.Combine(data, $"CHURN{i}.DB-SHM.tmp"))
            .Concat(Enumerable.Range(0, 4).Select(i => Path.Combine(data, $"churn{i}.db-wal")))
            .ToList();
        using var stop = new CancellationTokenSource();
        var churned = 0;
        var churn = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (var file in transient) TryIo(() => File.WriteAllBytes(file, new byte[4096]));
                foreach (var file in transient) TryIo(() => File.Delete(file));
                churned++;
            }
        });
        var roots = new List<string>();
        try
        {
            for (var i = 0; i < Copies; i++)
            {
                var root = Path.Combine(Path.GetTempPath(), "ci-e2e-copy-" + Guid.NewGuid().ToString("N")[..10]);
                roots.Add(root);
                template.CopyTo(root);
                var copied = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToList();
                Assert.DoesNotContain(copied, f => f!.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    || f.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || f.EndsWith("-shm", StringComparison.OrdinalIgnoreCase));
                Assert.Equal(2, ProjectCount(Path.Combine(root, "data", "contextindex.db")));
            }
        }
        finally
        {
            await stop.CancelAsync();
            await churn;
            foreach (var file in transient) TryIo(() => File.Delete(file));
            foreach (var root in roots) TryIo(() => Directory.Delete(root, true));
        }
        Assert.True(churned > 0);
    }

    /// <summary>The seeded projects in a copy's management database, read without its write-ahead log (which is not copied).</summary>
    private static long ProjectCount(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM ci_projects";
        return (long)command.ExecuteScalar()!;
    }

    private static void TryIo(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another iteration or the copy holds the file for a moment.
        }
    }
}
