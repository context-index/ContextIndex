// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Core.Auditing;

/// <summary>Who performs the actions of the current flow, and how they arrived.</summary>
/// <param name="Channel">ui, api, mcp, cli, system or agent (<see cref="AuditChannels"/>).</param>
/// <param name="Actor">The user's display name (as in <c>AccessScope.DisplayName</c>), "system" or "cli:&lt;operating-system user&gt;".</param>
/// <param name="ActorId">The user id, when a user acts.</param>
/// <param name="Credential">"apikey:&lt;id&gt;" or "oauth:&lt;client id&gt;" when the caller did not use a sign-in session.</param>
/// <param name="IpAddress">The client address, where available.</param>
public sealed record AuditActor(string Channel, string Actor, string? ActorId = null, string? Credential = null, string? IpAddress = null)
{
    /// <summary>The system itself: scheduler, background services, startup.</summary>
    public static readonly AuditActor System = new(AuditChannels.System, "system");

    /// <summary>The command-line tool run by an operating-system user ("cli:&lt;user&gt;").</summary>
    public static AuditActor Cli(string? operatingSystemUser) =>
        new(AuditChannels.Cli, "cli:" + (string.IsNullOrWhiteSpace(operatingSystemUser) ? "unknown" : operatingSystemUser.Trim()));
}

/// <summary>
/// The ambient audit context of the current asynchronous flow. Entry points set the actor once (the HTTP pipeline per request, the
/// Blazor circuit per UI event, the CLI per command), so services audit without passing the caller through every method; flows that
/// no entry point started (scheduler, background services, startup) are audited as <see cref="AuditActor.System"/>.
/// <see cref="Track"/> counts the events written in a flow (the HTTP endpoint guard writes an event when the endpoint wrote none).
/// </summary>
public static class AuditContext
{
    private static readonly AsyncLocal<Frame?> CurrentFrame = new();

    /// <summary>The actor of the current flow, or null when no entry point set one (the system).</summary>
    public static async ValueTask<AuditActor?> CurrentAsync()
    {
        for (var frame = CurrentFrame.Value; frame is not null; frame = frame.Parent)
            if (frame.Resolve is not null) return await frame.ActorAsync();
        return null;
    }

    /// <summary>Sets the actor of the current flow until the returned scope is disposed.</summary>
    public static IDisposable Begin(AuditActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return Begin(() => Task.FromResult(actor));
    }

    /// <summary>
    /// Sets the actor of the current flow, resolved on the first audited action only (an HTTP request that changes nothing never
    /// resolves it), until the returned scope is disposed.
    /// </summary>
    public static IDisposable Begin(Func<Task<AuditActor>> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        var frame = new Frame(CurrentFrame.Value, resolve);
        CurrentFrame.Value = frame;
        return frame;
    }

    /// <summary>Counts the audit events written in the current flow until the returned tracker is disposed.</summary>
    public static AuditTracker Track()
    {
        var frame = new Frame(CurrentFrame.Value, null);
        CurrentFrame.Value = frame;
        return new AuditTracker(frame);
    }

    /// <summary>Called by the audit log for every written event: counts it in every tracker of the flow.</summary>
    public static void NotifyWritten()
    {
        for (var frame = CurrentFrame.Value; frame is not null; frame = frame.Parent) Interlocked.Increment(ref frame.Written);
    }

    /// <summary>Fills what the writer left empty from the ambient actor (or the system) and stores the time in UTC.</summary>
    public static async ValueTask<AuditEvent> CompleteAsync(AuditEvent auditEvent)
    {
        // A writer that names the system as the actor (automatic unloads, scheduled checks) speaks for the system channel.
        var actor = auditEvent.Actor == AuditActor.System.Actor ? AuditActor.System : await CurrentAsync() ?? AuditActor.System;
        if (string.IsNullOrWhiteSpace(auditEvent.Actor))
        {
            auditEvent.Actor = actor.Actor;
            auditEvent.ActorId ??= actor.ActorId;
        }
        else if (auditEvent.ActorId is null && actor.ActorId is not null && (auditEvent.Actor == actor.Actor || auditEvent.Actor == actor.ActorId))
        {
            auditEvent.ActorId = actor.ActorId;
        }
        // Local processes (the CLI, the stdio MCP server) act without a user: their scopes carry the placeholder id "local".
        if (auditEvent.ActorId == "local") auditEvent.ActorId = null;
        auditEvent.Channel ??= actor.Channel;
        auditEvent.Credential ??= actor.Credential;
        auditEvent.IpAddress ??= actor.IpAddress;
        auditEvent.Timestamp = auditEvent.Timestamp.ToUniversalTime();
        return auditEvent;
    }

    internal sealed class Frame(Frame? parent, Func<Task<AuditActor>>? resolve) : IDisposable
    {
        private Task<AuditActor>? actor;

        public Frame? Parent { get; } = parent;
        public Func<Task<AuditActor>>? Resolve { get; } = resolve;
        public int Written;

        public Task<AuditActor> ActorAsync() => actor ??= Resolve!();

        public void Dispose()
        {
            // Restores the parent only when this frame is still the current one (a flow that forked keeps its own value).
            if (ReferenceEquals(CurrentFrame.Value, this)) CurrentFrame.Value = Parent;
        }
    }
}

/// <summary>Counts the audit events written in a flow (see <see cref="AuditContext.Track"/>).</summary>
public sealed class AuditTracker : IDisposable
{
    private readonly AuditContext.Frame frame;

    internal AuditTracker(AuditContext.Frame frame) => this.frame = frame;

    /// <summary>The number of events written since the tracker started.</summary>
    public int Written => Volatile.Read(ref frame.Written);

    public void Dispose() => frame.Dispose();
}
