// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The chat models of a generator run, one run at a time. Several generator processes (one language each) share this machine; the chat
/// models of one of them take its GPUs and, for the integrated GPU, its system memory. When several apps loaded models at once, how
/// their loads were placed depended on the others (one language's pinned model on the integrated GPU, another's on the CPU, a third's
/// on the dedicated GPU), and the screenshots and logs of the languages differed. Under the lease every language loads its models
/// alone, in the same way. (On a machine with little free memory the pinned model does not fit on the integrated GPU and runs on the
/// dedicated one: the state that ai-models/card-pinned documents.)
/// <para>
/// The lease is a lock file next to the shared model cache, held from before the first model load of a step until its host is disposed
/// (declare it before the host). The other processes go on indexing, capturing the administration pages or composing, and wait without
/// a running app (and with their unused heap given back) once they need the lease.
/// </para>
/// </summary>
public sealed class GpuLease(string cacheDirectory, Action<string> log, string what) : IAsyncDisposable
{
    private FileStream? held;

    /// <summary>
    /// Gives this process's unused heap back to the system (a waiting process keeps nearly a gigabyte after its host stopped), for the
    /// lease holder's loads.
    /// </summary>
    private static void ReleaseMemory() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    public async Task AcquireAsync()
    {
        if (held is not null) return;
        Directory.CreateDirectory(cacheDirectory);
        var path = Path.Combine(cacheDirectory, "docs-gpu.lock");
        var waited = DateTime.UtcNow;
        var logged = false;
        ReleaseMemory();
        while (true)
        {
            try
            {
                held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                break;
            }
            catch (IOException)
            {
                if (!logged) log($"  {what}: waiting for another generator process to finish with the chat models");
                logged = true;
                await Task.Delay(2000);
            }
        }
        if (logged) log($"  {what}: chat models free after {DateTime.UtcNow - waited:mm\\:ss}");
    }

    public ValueTask DisposeAsync()
    {
        held?.Dispose();
        held = null;
        return ValueTask.CompletedTask;
    }
}
