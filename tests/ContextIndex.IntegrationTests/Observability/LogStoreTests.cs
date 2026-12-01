// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.Observability;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Observability;

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A log store in a temporary folder with a logger factory on top (no web host).</summary>
internal sealed class LogStoreHarness : IAsyncDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ci-logstore-" + Guid.NewGuid().ToString("N")[..10]);
    public ManualTime Time { get; } = new(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));
    public NotificationCenter Notifications { get; } = new();
    public LogStore Store { get; }
    public LogStoreReader Reader { get; }
    public ILoggerFactory Factory { get; }

    public LogStoreHarness(Action<LocalLogSettings>? configure = null)
    {
        Directory.CreateDirectory(Root);
        var settings = new ObservabilitySettings();
        settings.LocalLogs.MinimumLevel = "Debug";
        configure?.Invoke(settings.LocalLogs);
        Store = new LogStore(new ObservabilityConfiguration { DefaultLogDirectory = Path.Combine(Root, "logs"), Configured = settings }, Notifications, Time);
        Reader = new LogStoreReader(Store);
        Factory = LoggerFactory.Create(b => { b.SetMinimumLevel(LogLevel.Trace); b.AddProvider(Store); });
    }

    public string Folder => Path.Combine(Root, "logs");

    public async Task MaintainAsync()
    {
        await Store.FlushAsync();
        // Maintenance runs on the writer thread at least every 5 seconds; force it.
        await Store.ConfigureAsync(Store.Settings);
        await Task.Delay(700);
        await Store.FlushAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Factory.Dispose();
        Store.Dispose();
        await Task.Yield();
        try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

public sealed class LogStoreTests
{
    [Fact]
    public async Task Entries_are_json_lines_with_context_and_secrets_are_redacted()
    {
        await using var h = new LogStoreHarness();
        var logger = h.Factory.CreateLogger("ContextIndex.Tests.Writer");
        using (logger.BeginScope(new List<KeyValuePair<string, object?>> { new(LogScopeKeys.UserId, "user-42"), new(LogScopeKeys.Channel, "api"), new(LogScopeKeys.ProjectId, "shop"), new("Custom", "value") }))
        {
            logger.LogWarning(new EventId(7, "Seven"), "Calling with key {Key} and Bearer abcdefghijklmnop1234 password=hunter2hunter2", "cix_abcdefghijklmnopqrstuvwx");
            logger.LogWarning("Setup from a non-local address requires this one-time token: b5822244bbba851064d70610c45dd039");
            // The first-run setup token as the setup (item 121) announces it: message and structured value.
            ContextIndex.Infrastructure.Setup.SetupTokenBanner.Show(new ContextIndex.Modules.Identity.IssuedSetupToken("QWERT-ZUIOP-ASDFG-HJKLY", DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddMinutes(30)), "/account/setup", h.Factory.CreateLogger("ContextIndex.Web.Security.SetupTokenAnnouncer"), null, colors: false);
            logger.LogError(new InvalidOperationException("token sk-proj-abcdefghijklmnopqrstuvwxyz in exception"), "Failed");
        }
        h.Factory.CreateLogger("System.Net.Http.HttpClient.Default.LogicalHandler").LogWarning("GET https://example.org/?key=secret");
        h.Factory.CreateLogger("ContextIndex.Tests.Writer").LogTrace("below the minimum");
        await h.Store.FlushAsync();

        var file = Directory.GetFiles(h.Folder, "contextindex-*.jsonl").Single();
        var text = await ReadSharedAsync(file);
        Assert.DoesNotContain("cix_abcdefghijklmnopqrstuvwx", text);
        Assert.DoesNotContain("abcdefghijklmnop1234", text);
        Assert.DoesNotContain("hunter2hunter2", text);
        Assert.DoesNotContain("b5822244bbba851064d70610c45dd039", text);
        Assert.DoesNotContain("QWERT-ZUIOP-ASDFG-HJKLY", text);
        Assert.Contains("First-run setup token: [REDACTED]", text);
        Assert.DoesNotContain("sk-proj-abcdefghijklmnopqrstuvwxyz", text);
        Assert.DoesNotContain("example.org", text);
        Assert.DoesNotContain("below the minimum", text);
        Assert.Contains("one-time token: [REDACTED]", Assert.Single(h.Reader.Query(new LogQuery { Text = "one-time token" }, null, 10).Entries).Message);
        var error = Assert.Single(h.Reader.Query(new LogQuery { MinLevel = "Error" }, null, 10).Entries);
        Assert.Equal("Error", error.Level);
        Assert.Contains("InvalidOperationException", error.Exception);
        var warning = Assert.Single(h.Reader.Query(new LogQuery { Text = "Calling with key" }, null, 10).Entries);
        Assert.Equal(("user-42", "api", "shop", 7, "Seven"), (warning.UserId, warning.Channel, warning.ProjectId, warning.EventId, warning.EventName));
        Assert.Equal("value", warning.Scope["Custom"]);
        Assert.Contains("[REDACTED]", warning.Message);
        Assert.Equal("ContextIndex.Tests.Writer", warning.Category);
    }

    [Fact]
    public async Task Files_rotate_by_size_and_day_and_are_compressed_and_readable()
    {
        await using var h = new LogStoreHarness(s => s.MaxFileSizeMb = 1);
        var logger = h.Factory.CreateLogger("ContextIndex.Tests.Rotation");
        var padding = new string('x', 2000);
        for (var i = 0; i < 1200; i++) logger.LogInformation("Entry {Index} {Padding}", i, padding);
        await h.Store.FlushAsync();
        h.Time.Now = h.Time.Now.AddDays(1);
        logger.LogInformation("Next day entry");
        await h.Store.FlushAsync();
        await WaitAsync(() => Directory.GetFiles(h.Folder, "*.jsonl.gz").Length >= 2);
        var files = LogFiles.List(h.Folder, LogStreams.Application, h.Store.ActivePath(LogStreams.Application));
        Assert.Contains(files, f => f.Compressed && f.Day == new DateOnly(2026, 11, 20));
        Assert.Contains(files, f => f.Active && f.Day == new DateOnly(2026, 11, 21));
        Assert.Empty(Directory.GetFiles(h.Folder, "*.tmp"));

        // Paging over compressed and active files returns every entry once, newest first.
        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = h.Reader.Query(new LogQuery(), cursor, 250);
            seen.AddRange(page.Entries.Select(e => e.Message));
            cursor = page.Next;
        }
        while (cursor is not null);
        Assert.Equal(1201, seen.Count);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Equal("Next day entry", seen[0]);
        Assert.StartsWith("Entry 0 ", seen[^1]);
    }

    [Fact]
    public async Task A_flush_covers_every_entry_logged_before_it_while_other_threads_keep_logging()
    {
        await using var h = new LogStoreHarness();
        var noise = h.Factory.CreateLogger("ContextIndex.Tests.Noise");
        var logger = h.Factory.CreateLogger("ContextIndex.Tests.Flush");
        using var stop = new CancellationTokenSource();
        var flood = Task.Run(() =>
        {
            for (var n = 0; !stop.IsCancellationRequested; n++)
            {
                noise.LogInformation("Noise {Index}", n);
                if (n % 50 == 0) Thread.Sleep(1);
            }
        });
        try
        {
            for (var i = 0; i < 5; i++)
            {
                logger.LogInformation("Flush marker {Index}", i);
                await h.Store.FlushAsync();
                Assert.Single(h.Reader.Query(new LogQuery { Text = "Flush marker " + i }, null, 10).Entries);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await flood;
        }
    }

    [Fact]
    public void A_redaction_that_times_out_runs_again_and_then_replaces_the_text()
    {
        var calls = 0;
        Assert.Equal("checked", LogRedactor.Guarded("secret", _ => ++calls == 1 ? throw new RegexMatchTimeoutException() : "checked"));
        Assert.Equal(2, calls);
        Assert.Equal(LogRedactor.Unchecked, LogRedactor.Guarded("secret", _ => throw new RegexMatchTimeoutException()));
    }

    [Fact]
    public async Task Nothing_is_deleted_by_default_and_retention_deletes_only_when_set()
    {
        await using var h = new LogStoreHarness();
        Directory.CreateDirectory(h.Folder);
        var old = Path.Combine(h.Folder, "contextindex-20240101-001.jsonl.gz");
        await WriteGzipAsync(old, "{\"ts\":\"2024-01-01T00:00:00.000Z\",\"level\":\"Information\",\"category\":\"x\",\"message\":\"very old\"}\n");
        h.Factory.CreateLogger("ContextIndex.Tests").LogInformation("current");
        await h.MaintainAsync();
        Assert.True(File.Exists(old), "kept forever by default");

        var settings = h.Store.Settings.Clone();
        settings.Retention.RetentionDays = 30;
        await h.Store.ConfigureAsync(settings);
        await h.MaintainAsync();
        Assert.False(File.Exists(old));
    }

    [Fact]
    public async Task A_reached_size_cap_stops_and_warns_by_default_and_deletes_oldest_only_when_chosen()
    {
        await using var h = new LogStoreHarness(s => { s.MaxFileSizeMb = 1; s.Retention.MaxTotalSizeMb = 1; });
        Directory.CreateDirectory(h.Folder);
        var older = Path.Combine(h.Folder, "contextindex-20261101-001.jsonl.gz");
        await File.WriteAllBytesAsync(older, new byte[1_200_000]);
        await h.MaintainAsync();
        Assert.True(h.Store.Status.Streams.Single(s => s.Stream == LogStreams.Application).CapReached);
        Assert.Contains(h.Notifications.Transient, n => n.Kind == "logs.store_full");
        h.Factory.CreateLogger("ContextIndex.Tests").LogInformation("not stored while full");
        await h.Store.FlushAsync();
        Assert.True(File.Exists(older));
        Assert.Empty(h.Reader.Query(new LogQuery { Text = "not stored while full" }, null, 10).Entries);

        var settings = h.Store.Settings.Clone();
        settings.Retention.SizeCapAction = LogSizeCapActions.DeleteOldest;
        await h.Store.ConfigureAsync(settings);
        await h.MaintainAsync();
        Assert.False(File.Exists(older));
        Assert.False(h.Store.Status.Streams.Single(s => s.Stream == LogStreams.Application).CapReached);
        Assert.DoesNotContain(h.Notifications.Transient, n => n.Kind == "logs.store_full");
    }

    [Fact]
    public async Task An_unwritable_folder_falls_back_to_the_default_folder_with_a_warning()
    {
        await using var h = new LogStoreHarness();
        var blocker = Path.Combine(h.Root, "not-a-folder");
        await File.WriteAllTextAsync(blocker, "a file where the folder should be");
        var settings = h.Store.Settings.Clone();
        settings.Directory = blocker;
        await h.Store.ConfigureAsync(settings);
        h.Factory.CreateLogger("ContextIndex.Tests").LogWarning("still stored");
        await h.MaintainAsync();
        Assert.True(h.Store.Status.FallbackActive);
        Assert.Equal(h.Folder, h.Store.Status.Folder);
        Assert.Contains(h.Notifications.Transient, n => n.Kind == "logs.folder_unavailable");
        Assert.Single(h.Reader.Query(new LogQuery { Text = "still stored" }, null, 10).Entries);
        Assert.False(LogStore.IsWritable(blocker, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public async Task Filters_search_by_level_text_time_trace_user_project_channel_and_category()
    {
        await using var h = new LogStoreHarness();
        var a = h.Factory.CreateLogger("ContextIndex.Modules.Indexing.Pipeline");
        var b = h.Factory.CreateLogger("ContextIndex.Api.Search");
        using (var activity = new System.Diagnostics.Activity("test").Start())
        {
            using (b.BeginScope(new List<KeyValuePair<string, object?>> { new(LogScopeKeys.UserId, "u1"), new(LogScopeKeys.Channel, "mcp"), new(LogScopeKeys.ProjectId, "shop") }))
                b.LogError("Search failed for alpha");
            var trace = activity.TraceId.ToHexString();
            a.LogInformation("Indexed beta");
            h.Time.Now = h.Time.Now.AddHours(2);
            a.LogDebug("Debug gamma");
            await h.Store.FlushAsync();
            Assert.Equal(3, h.Reader.Query(new LogQuery { TraceId = trace }, null, 10).Entries.Count);
        }
        Assert.Single(h.Reader.Query(new LogQuery { MinLevel = "Warning" }, null, 10).Entries);
        Assert.Single(h.Reader.Query(new LogQuery { Text = "ALPHA" }, null, 10).Entries);
        Assert.Single(h.Reader.Query(new LogQuery { UserId = "u1" }, null, 10).Entries);
        Assert.Single(h.Reader.Query(new LogQuery { ProjectId = "shop", Channel = "mcp" }, null, 10).Entries);
        Assert.Equal(2, h.Reader.Query(new LogQuery { Category = "ContextIndex.Modules.Indexing" }, null, 10).Entries.Count);
        Assert.Single(h.Reader.Query(new LogQuery { From = h.Time.Now.AddMinutes(-1) }, null, 10).Entries);
        Assert.Equal(2, h.Reader.Query(new LogQuery { To = h.Time.Now.AddHours(-1) }, null, 10).Entries.Count);
        Assert.Equal("background", h.Reader.Query(new LogQuery { Text = "beta" }, null, 1).Entries.Single().Channel);

        // Live tail: only entries after the cursor.
        var (_, latest) = h.Reader.Newer(new LogQuery(), null);
        a.LogWarning("Tail delta");
        await h.Store.FlushAsync();
        var (newer, _) = h.Reader.Newer(new LogQuery(), latest);
        Assert.Equal("Tail delta", Assert.Single(newer).Message);
    }

    [Fact]
    public async Task Security_entries_form_a_hash_chain_that_detects_tampering()
    {
        await using var h = new LogStoreHarness();
        var audit = h.Factory.CreateLogger("ContextIndex.Modules.Identity.AuditLog");
        for (var i = 0; i < 5; i++)
            audit.LogInformation("AUDIT {Action} by {Actor} on {Target} success={Success} ip={Ip}", "login.failed", "mallory", "mallory", false, "10.0.0." + i);
        h.Factory.CreateLogger("ContextIndex.Tests").LogInformation("not a security entry");
        await h.Store.RotateAsync(LogStreams.Security);
        var entries = h.Reader.Query(new LogQuery { Stream = LogStreams.Security }, null, 10).Entries;
        Assert.Equal(5, entries.Count);
        Assert.All(entries, e => Assert.Equal(("login.failed", "mallory", false), (e.Action, e.Actor, e.Success)));
        Assert.DoesNotContain(entries, e => e.Message.Contains("not a security entry", StringComparison.Ordinal));
        var report = SecurityChain.Verify(h.Folder);
        Assert.True(report.Intact);
        Assert.Equal(5, report.Entries);

        // Change one entry: the chain breaks there.
        var file = Directory.GetFiles(Path.Combine(h.Folder, "security"), "*.jsonl.gz").Single();
        var lines = (await ReadGzipAsync(file)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines[2] = lines[2].Replace("10.0.0.2", "10.0.0.9", StringComparison.Ordinal);
        await WriteGzipAsync(file, string.Join('\n', lines) + "\n");
        Assert.False(SecurityChain.Verify(h.Folder).Intact);

        // New entries continue the chain after a restart (state file).
        var last = SecurityChain.HashOf(Encoding.UTF8.GetBytes(lines[^1]));
        Assert.Equal(last, SecurityChain.LastHash(Path.Combine(h.Folder, "security")));
    }

    internal static async Task<string> ReadSharedAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    internal static async Task WriteGzipAsync(string path, string content)
    {
        await using var file = File.Create(path);
        await using var gzip = new GZipStream(file, CompressionLevel.Fastest);
        await gzip.WriteAsync(Encoding.UTF8.GetBytes(content));
    }

    internal static async Task<string> ReadGzipAsync(string path)
    {
        await using var file = File.OpenRead(path);
        await using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        return await reader.ReadToEndAsync();
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(100);
        Assert.True(condition());
    }
}
