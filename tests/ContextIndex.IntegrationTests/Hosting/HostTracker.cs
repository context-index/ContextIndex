// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// Counts the hosts this test process built and how many of them are still reachable (weak references), so a leak of disposed hosts is
/// measured instead of guessed: every <c>WebApplicationFactory</c> and generic host reports itself through the hosting diagnostic
/// listener (<c>HostBuilt</c>), the composed backends of <see cref="TestEnvironment"/> register their service provider.
/// </summary>
/// <remarks>
/// With <c>CONTEXTINDEX_TEST_MEMPROBE</c> set to a file path, a background thread appends a line every
/// <c>CONTEXTINDEX_TEST_MEMPROBE_SECONDS</c> (default 30): the managed heap before and after a forced full compacting collection, the
/// collection's duration, the process working set and the hosts built and still alive. Diagnosis only (the forced collections cost time).
/// </remarks>
internal static class HostTracker
{
    private static readonly Lock Gate = new();
    private static readonly List<WeakReference> Hosts = [];
    private static int built;

    /// <summary>Hosts built so far in this process.</summary>
    public static int Built => Volatile.Read(ref built);

    /// <summary>Records a host (or a composed service provider) to watch.</summary>
    public static void Track(object host)
    {
        lock (Gate)
        {
            built++;
            Hosts.Add(new WeakReference(host));
            if (Hosts.Count % 256 == 0) Hosts.RemoveAll(h => !h.IsAlive);
        }
    }

    /// <summary>Hosts that are still reachable (call after a full collection for a meaningful number).</summary>
    public static int Alive()
    {
        lock (Gate)
        {
            Hosts.RemoveAll(h => !h.IsAlive);
            return Hosts.Count;
        }
    }

    /// <summary>A full blocking, compacting collection including finalizers (twice: finalizers release more).</summary>
    public static void CollectFully()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    /// <summary>
    /// Keeps the process-wide file watcher thread (".NET File Watcher": Linux inotify, macOS FSEvents) running from the start. The first
    /// <see cref="FileSystemWatcher"/> starts it with the execution context of its caller and it lives while any watcher exists: started by a
    /// host being built (configuration reload, project folders), it kept that host reachable through its asynchronous locals for as long as other
    /// tests had watchers (HostLeakTests on ubuntu-latest: Thread ".NET File Watcher" -> _executionContext -> HostFactoryResolver+HostingListener
    /// -> Host). Started here without a context and never stopped, it holds none.
    /// </summary>
    internal static FileSystemWatcher? WatcherThreadAnchor { get; private set; }

    [ModuleInitializer]
    internal static void Start()
    {
        try
        {
            using (ExecutionContext.SuppressFlow())
                WatcherThreadAnchor = new FileSystemWatcher(AppContext.BaseDirectory) { NotifyFilter = NotifyFilters.FileName, EnableRaisingEvents = true };
        }
        catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            // No watcher on this system: then no test host starts the thread either.
        }
        DiagnosticListener.AllListeners.Subscribe(new ListenerObserver());
        var path = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MEMPROBE");
        if (string.IsNullOrWhiteSpace(path)) return;
        var seconds = int.TryParse(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MEMPROBE_SECONDS"), out var s) && s > 0 ? s : 30;
        var started = Stopwatch.StartNew();
        var thread = new Thread(() =>
        {
            while (true)
            {
                Thread.Sleep(TimeSpan.FromSeconds(seconds));
                try
                {
                    var before = GC.GetTotalMemory(false);
                    var pause = Stopwatch.StartNew();
                    CollectFully();
                    pause.Stop();
                    var after = GC.GetTotalMemory(false);
                    using var process = Process.GetCurrentProcess();
                    File.AppendAllText(path, $"+{started.Elapsed.TotalSeconds:0}s heapBefore={before >> 20}MB heapAfterFullGC={after >> 20}MB " +
                                             $"gcMs={pause.ElapsedMilliseconds} rss={process.WorkingSet64 >> 20}MB hostsBuilt={Built} hostsAlive={Alive()}{Environment.NewLine}");
                }
                catch (IOException)
                {
                }
            }
        })
        {
            IsBackground = true, Name = "Test memory probe",
        };
        thread.UnsafeStart();
    }

    private sealed class ListenerObserver : IObserver<DiagnosticListener>
    {
        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.Extensions.Hosting") listener.Subscribe(new HostObserver());
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }

    private sealed class HostObserver : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == "HostBuilt" && value.Value is not null) Track(value.Value);
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
