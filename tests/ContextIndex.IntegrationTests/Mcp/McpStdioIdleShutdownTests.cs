// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Mcp;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Mcp;

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>
/// Unit-level coverage of the idle-timeout fallback (<see cref="StdioActivityTracker"/>, <see cref="StdioIdleShutdownService"/>,
/// <see cref="ActivityTrackingStdinStream"/>) plus an end-to-end check that the stdio server still exits promptly on an
/// abrupt, non-protocol stdin close (beta.9 ticket: "automatically close idle MCP processes").
/// </summary>
public sealed class McpStdioIdleShutdownTests
{
    [Fact]
    public void Tracker_starts_not_idle_and_resets_on_activity()
    {
        var clock = new ManualTime(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var tracker = new StdioActivityTracker(clock);
        Assert.Equal(TimeSpan.Zero, tracker.IdleFor());

        clock.Now = clock.Now.AddMinutes(90);
        Assert.Equal(TimeSpan.FromMinutes(90), tracker.IdleFor());

        tracker.RecordActivity();
        Assert.Equal(TimeSpan.Zero, tracker.IdleFor());
    }

    [Fact]
    public void CheckIdle_is_false_before_the_timeout_and_true_at_or_after_it()
    {
        var clock = new ManualTime(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var tracker = new StdioActivityTracker(clock);
        var timeout = TimeSpan.FromHours(2);
        var logger = NullLogger.Instance;

        clock.Now = clock.Now.Add(timeout).AddSeconds(-1);
        Assert.False(StdioIdleShutdownService.CheckIdle(tracker, timeout, logger));

        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(StdioIdleShutdownService.CheckIdle(tracker, timeout, logger));

        // Activity afterwards resets the clock the next check is measured against.
        tracker.RecordActivity();
        Assert.False(StdioIdleShutdownService.CheckIdle(tracker, timeout, logger));
    }

    [Fact]
    public async Task ActivityTrackingStdinStream_records_activity_on_reads_but_not_on_eof()
    {
        var clock = new ManualTime(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var tracker = new StdioActivityTracker(clock);
        await using var inner = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        await using var stream = new ActivityTrackingStdinStream(inner, tracker);

        clock.Now = clock.Now.AddMinutes(10);
        Assert.Equal(TimeSpan.FromMinutes(10), tracker.IdleFor());

        var buffer = new byte[16];
        var read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
        Assert.Equal(5, read);
        Assert.Equal(TimeSpan.Zero, tracker.IdleFor());

        // The stream is now at EOF: reading it again must not refresh the clock (nothing to notice an EOF-only read for).
        clock.Now = clock.Now.AddMinutes(10);
        read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
        Assert.Equal(0, read);
        Assert.Equal(TimeSpan.FromMinutes(10), tracker.IdleFor());
    }

    /// <summary>
    /// The documented contract of the SDK's stdio transport ("the server runs as a single-session service that exits when the
    /// stdin stream is closed") must still hold with the activity-tracking stdin wrapper in place: closing stdin abruptly,
    /// the way a crashed or force-killed parent would (no MCP "shutdown" request, no graceful client disconnect), must still
    /// make the process exit promptly rather than linger as an orphan.
    /// </summary>
    [Fact]
    public async Task Stdio_server_exits_promptly_when_stdin_is_closed_without_a_protocol_shutdown()
    {
        var env = await TestEnvironment.CreateAsync();
        await using var disposeEnv = env;

        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(McpStdioFixture.CliAssembly());
        psi.ArgumentList.Add("mcp");
        psi.ArgumentList.Add("--data");
        psi.ArgumentList.Add(env.DataDirectory);

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stderr = new StringBuilder();
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (stderr) stderr.AppendLine(e.Data); };
        Assert.True(process.Start());
        process.BeginErrorReadLine();
        try
        {
            // A real request, so the process is demonstrably past startup and genuinely serving, before the abrupt close.
            await process.StandardInput.WriteLineAsync(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test","version":"1.0"}}}""");
            await process.StandardInput.FlushAsync(TestContext.Current.CancellationToken);
            await process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);

            // Abrupt close: no "notifications/cancelled", no clean client disposal, just the pipe going away (what a crashed
            // or force-killed parent leaves behind at the OS level).
            process.StandardInput.Close();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }

        Assert.True(process.HasExited, "The stdio MCP server did not exit after its stdin was closed. Stderr: " + stderr);
        Assert.Equal(0, process.ExitCode);
    }
}
