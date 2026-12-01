// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Events;
using ContextIndex.Core.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Events;

/// <summary>
/// Changes made by another process on the same data directory (the command-line tool in local mode) that a running web host must react
/// to at once: a project created, changed or removed (watchers, configuration-change runs, cancelling the runs of a deleted project) and
/// changed system settings. The CLI writes one small file per change into <c>&lt;data&gt;/signals</c>; the web host reads, republishes as
/// in-process domain events and deletes them every two seconds (<see cref="ExternalChangeSignalWatcher"/>). Without a running web host
/// the files wait for its next start, which reads every project anyway.
/// </summary>
public static class ExternalChangeSignals
{
    public sealed record Signal(string Kind, string Id, string Change, DateTimeOffset At);

    public static string Directory(IDataPaths paths) => Path.Combine(paths.DataDirectory, "signals");

    /// <summary>Writes a signal (best effort: a failure is returned, never thrown, so the change itself is never undone).</summary>
    public static bool TryWrite(IDataPaths paths, IDomainEvent domainEvent)
    {
        var signal = domainEvent switch
        {
            ProjectChanged project => new Signal("project", project.ProjectId, project.Change, DateTimeOffset.UtcNow),
            SettingsChanged settings => new Signal("settings", settings.Section, "changed", DateTimeOffset.UtcNow),
            _ => null,
        };
        return signal is not null && TryWrite(paths, signal);
    }

    /// <summary>
    /// Database infrastructure changed (kind "storage": connectors, defaults, project databases; the server reloads its routes) or a
    /// database change job was queued (kind "storage-job", id = the job: the server runs it).
    /// </summary>
    public static bool TryWrite(IDataPaths paths, string kind, string id, string change) =>
        TryWrite(paths, new Signal(kind, id, change, DateTimeOffset.UtcNow));

    private static bool TryWrite(IDataPaths paths, Signal signal)
    {
        try
        {
            var directory = Directory(paths);
            System.IO.Directory.CreateDirectory(directory);
            var name = $"{DateTimeOffset.UtcNow.UtcTicks:D20}-{Guid.NewGuid():N}";
            var temporary = Path.Combine(directory, name + ".tmp");
            File.WriteAllText(temporary, JsonSerializer.Serialize(signal, JsonSerializerOptions.Web));
            // Renamed when complete: the reader never sees half a file.
            File.Move(temporary, Path.Combine(directory, name + ".json"));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Reads and deletes the waiting signals, oldest first (unreadable files are deleted too).</summary>
    public static IReadOnlyList<Signal> Drain(IDataPaths paths)
    {
        var directory = Directory(paths);
        if (!System.IO.Directory.Exists(directory)) return [];
        var signals = new List<Signal>();
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                if (JsonSerializer.Deserialize<Signal>(File.ReadAllText(file), JsonSerializerOptions.Web) is { Kind.Length: > 0, Id.Length: > 0 } signal)
                    signals.Add(signal);
            }
            catch (JsonException) { }
            catch (IOException) { continue; }
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        // Temporary files of a writer that stopped half-way are removed after a minute.
        foreach (var stale in System.IO.Directory.EnumerateFiles(directory, "*.tmp"))
        {
            try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(stale) > TimeSpan.FromMinutes(1)) File.Delete(stale); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return signals;
    }
}

/// <summary>Domain events of the command-line tool: handled in its own process and signalled to a running web host.</summary>
public sealed class SignallingDomainEventPublisher(DomainEventPublisher inner, IDataPaths paths) : IDomainEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default) where TEvent : IDomainEvent
    {
        await inner.PublishAsync(domainEvent, cancellationToken);
        ExternalChangeSignals.TryWrite(paths, domainEvent);
    }
}

/// <summary>
/// Web host: republishes the changes another process signalled (<see cref="ExternalChangeSignals"/>) as in-process domain events, so the
/// indexing coordinator refreshes its watchers, queues configuration-change runs and cancels the runs of deleted projects, and the
/// settings cache reloads.
/// </summary>
public sealed class ExternalChangeSignalWatcher(IDataPaths paths, IDomainEventPublisher publisher, ISettingsStore settings,
    ILogger<ExternalChangeSignalWatcher> logger, IServiceProvider services) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                foreach (var signal in ExternalChangeSignals.Drain(paths))
                {
                    logger.LogInformation("Change signalled by another process: {Kind} {Id} {Change}", signal.Kind, signal.Id, signal.Change);
                    if (signal.Kind == "project") await publisher.PublishAsync(new ProjectChanged(signal.Id, signal.Change), stoppingToken);
                    else if (signal.Kind is "storage" or "storage-job")
                    {
                        (services.GetService(typeof(Storage.StorageCatalog)) as Storage.StorageCatalog)?.Invalidate();
                        if (signal.Kind == "storage-job" && Guid.TryParse(signal.Id, out var job))
                            (services.GetService(typeof(Storage.StorageJobRunner)) as Storage.StorageJobRunner)?.Enqueue(job);
                    }
                    else if (signal.Kind == "settings")
                    {
                        (settings as Settings.SettingsStore)?.Invalidate();
                        await publisher.PublishAsync(new SettingsChanged(signal.Id), stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Reading the change signals of other processes failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
