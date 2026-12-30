// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Mcp;

/// <summary>
/// The last time a byte was read from the stdio MCP server's stdin, for <see cref="StdioIdleShutdownService"/>. The normal
/// shutdown path (documented by the SDK's <c>WithStdioServerTransport</c>: "the server runs as a single-session service that
/// exits when the stdin stream is closed") already stops the process as soon as the parent closes the pipe or dies in a way
/// that closes it. This tracker exists only for the idle-timeout fallback, for the rare case where the pipe's write end is
/// never actually closed at the OS level (e.g. a duplicated handle survives the parent).
/// </summary>
public sealed class StdioActivityTracker(TimeProvider time)
{
    private long lastActivityTicks = time.GetUtcNow().UtcTicks;

    /// <summary>Call every time a read from stdin returns at least one byte.</summary>
    public void RecordActivity() => Interlocked.Exchange(ref lastActivityTicks, time.GetUtcNow().UtcTicks);

    /// <summary>How long it has been since the last recorded activity (since construction, if none yet).</summary>
    public TimeSpan IdleFor() => time.GetUtcNow() - new DateTimeOffset(Interlocked.Read(ref lastActivityTicks), TimeSpan.Zero);
}

/// <summary>Wraps stdin so every successful read is recorded on <see cref="StdioActivityTracker"/>, without changing read, EOF or
/// cancellation behaviour. Mirrors the SDK's own internal stdin wrapper: Windows console/pipe streams do not reliably honour a
/// <see cref="CancellationToken"/> or cancel I/O on <see cref="Dispose(bool)"/>, so reads are wrapped in <see cref="Task.WaitAsync(CancellationToken)"/>.</summary>
internal sealed class ActivityTrackingStdinStream(Stream inner, StdioActivityTracker activity) : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        if (read > 0) activity.RecordActivity();
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await inner.ReadAsync(buffer, offset, count, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        if (read > 0) activity.RecordActivity();
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var pending = inner.ReadAsync(buffer, cancellationToken);
        var read = pending.IsCompletedSuccessfully ? pending.Result : await pending.AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        if (read > 0) activity.RecordActivity();
        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush() { }
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
/// Defensive fallback, in addition to the normal stdin-EOF shutdown: stops the stdio MCP server if no byte has been read from
/// stdin for <see cref="IdleTimeout"/>. Covers the case where the parent process is gone but, for some reason outside this
/// process's control (e.g. a duplicated pipe handle kept alive by another process), stdin's write end was never actually
/// closed, so no EOF ever arrives. The timeout is intentionally generous: a real, still-attached client can legitimately go
/// a long time between tool calls.
/// </summary>
public sealed class StdioIdleShutdownService(StdioActivityTracker activity, IHostApplicationLifetime lifetime, ILogger<StdioIdleShutdownService> logger, TimeProvider? time = null)
    : BackgroundService
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(2);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval, time ?? TimeProvider.System);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (!CheckIdle(activity, IdleTimeout, logger)) continue;
                lifetime.StopApplication();
                return;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>True (and logged) once <paramref name="activity"/> has recorded nothing for at least <paramref name="timeout"/>.</summary>
    internal static bool CheckIdle(StdioActivityTracker activity, TimeSpan timeout, ILogger logger)
    {
        var idleFor = activity.IdleFor();
        if (idleFor < timeout) return false;
        logger.LogWarning(
            "No MCP request was read from stdin for {IdleFor}; stopping. The parent process is likely gone without stdin being closed.",
            idleFor);
        return true;
    }
}
