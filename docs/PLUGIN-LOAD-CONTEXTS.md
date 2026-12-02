<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Plugin load contexts are not collectible

Maintainers' note (2026-12-02). Plugins are loaded into their own `AssemblyLoadContext`, **not collectible**
(`PluginLoader.PluginLoadContext`). Updating, revoking or removing a plugin still works without a restart (the analyzer catalog is
swapped atomically, runs in progress finish with the version they started with), but the code of the earlier version stays in memory,
unused, until ContextIndex restarts. The Plugins page lists such versions under *Unload pending – restart required to free memory.*

## Why

Collecting a collectible load context corrupts the memory of the process on **.NET 10.0.15 and 11.0.0** (CoreCLR, Windows x64; the code
is platform-independent). The defect is fixed upstream in [dotnet/runtime#134983](https://github.com/dotnet/runtime/pull/134983)
(*Fix collectible thread-static lifetime and index reuse*, main) and backported to release/11.0 (#136478) and release/10.0 (#136481);
no released runtime contains the fix yet.

Mechanism (source of `v11.0.0`, `src/coreclr/vm/threadstatics.cpp` and `loaderallocator.cpp`):

1. A thread that touches a thread-static field of a collectible type (for example `SharedArrayPool<T>.t_tlsBuckets` behind
   `ArrayPool<T>.Shared`, which LINQ's `ToArray()` uses, with `T` built from a plugin type) gets a per-thread loader handle
   `Thread::pLoaderHandles[index]` in that type's `LoaderAllocator`.
2. When the collectible context is collected, `FreeTLSIndicesForLoaderAllocator` marks its thread-static indices as cleared, and
   `GetTLSIndexForThreadStatic` hands them to the next collectible type at once (`FindClearedIndex`), possibly of another, live context.
   The per-thread `pLoaderHandles[index]` of surviving threads are not cleared.
3. When such a thread exits, `FreeLoaderAllocatorHandlesForTLSData` frees `pLoaderHandles[index]` in the `LoaderAllocator` of the type
   that now owns the index: `LoaderAllocator::FreeHandle` nulls a slot of the **live** context's handle table that belongs to something
   else and puts it on the free list.
4. What that slot kept alive is collected. When it was the GC-statics array of a type, `DynamicStaticsInfo::m_pGCStatics` (a raw
   pointer, kept up to date by a weak interior handle that is now cleared) points to reused memory: reading a static field returns other
   objects' data, writing one corrupts the GC heap.

## Symptoms

Seen in a plugin test suite that starts about 20 test hosts in one process (each loads its own copy of the plugin and is disposed, which
lets its collectible context be finalized and collected), more often in parallel runs:

- `AccessViolationException` in `SegmentedArrayBuilder<T>.Expand` (LINQ `Where(...).ToArray()`), `Enumerable.All`, `Select(...).ToArray()`;
- `Internal CLR error (0x80131506)` in the garbage collector or in `JsonSerializer.SerializeToUtf8Bytes`;
- wrong results inside a plugin call (for example *Delegate to an instance method cannot have null 'this'*), which persist until the
  process ends; every test passes on its own.

A crash dump (.NET 11.0.0) shows the chain: the faulting instruction dereferenced the value returned by
`ArrayPool<ValueTuple<A, int, B>>.Shared` (`A`, `B` plugin types), `0x0061006C002E0061` (UTF-16 `a.la`); the type's `m_pGCStatics`
pointed into the characters of a live string; the weak interior handle that tracks it was allocated but null; the
`SharedArrayPool<ValueTuple<A, int, B>>` instance no longer existed while its `<>c` (kept by a `Gen2GcCallback`) did; `!verifyheap`
found the heap itself consistent.

## Reproduction

Standalone (no ContextIndex code), a class library `Plug` with generic thread statics and generic statics over its own types:

```csharp
public sealed class K0; public sealed class K1; // ... K9
public sealed class Marker(string name) { public string Name { get; } = name; }
public static class Holder<T> { public static readonly Marker Value = new("holder:" + typeof(T).Name); }
public static class PerThread<T>
{
    [ThreadStatic] private static Marker? slot;
    public static void Touch() { slot ??= new Marker("tls"); ArrayPool<(T?, int)>.Shared.Return(ArrayPool<(T?, int)>.Shared.Rent(32)); }
}
// Work.Touch(n): PerThread<ValueTuple<Ki, Kj>>.Touch() for n pairs (MakeGenericType);
// Work.Verify(n): counts Holder<ValueTuple<Ki, Kj>>.Value fields that are not the Marker they were initialised with.
```

Host program (one round; it fails in the first one):

1. Load copy A (`new AssemblyLoadContext("A", isCollectible: true)`, `LoadFromStream`); four dedicated threads call `Work.Touch(60)`;
   the threads stay alive (idle) and keep no reference to A.
2. `A.Unload()`; `GC.Collect(); GC.WaitForPendingFinalizers()` until a weak reference to A's assembly is dead, then four more times
   (the finalizer thread destroys the native `LoaderAllocator` and clears its indices).
3. Load copy B the same way; the main thread calls `Work.Verify(60)` (allocates B's statics) and `Work.Touch(60)` (B takes A's indices).
4. Stop the four threads (they exit).
5. Allocate garbage and run `GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true)`; call `Work.Verify(60)` on B.

Result: `Fatal error. Internal CLR error. (0x80131506)` in `GC.Collect` in 3 of 3 runs on 11.0.0 and 2 of 2 on 10.0.15; the same program
with `isCollectible: false` passes 3 of 3 (10 rounds each).

In this repository, `PluginLoadContextStressTests` (integration tests, opt-in: `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1`) run the same
pattern through `PluginRuntime`: 200 activations and deactivations of a plugin that uses LINQ `Where(...).ToArray()`,
System.Text.Json, `ArrayPool<T>` and thread statics over its own types, called from thread-pool threads, the main thread and threads
that exit after the next copy took over; every round checks the copy's static fields and results after compacting collections. With
collectible contexts it crashed the test process in 3 of 3 runs within 20 rounds (`AccessViolationException` in
`CastHelpers.IsInstanceOfClass`, `RuntimeType.GetField` and a reflection call, each reading a static field of the plugin); with the
current loader it passes all 200 rounds. A second test starts six test hosts in sequence, as a plugin test suite does; it did not crash
in-process before the change either (a disposed host and its copy stay reachable for a while, so no copy was collected in time) and
guards the original failure mode.

## Consequences and when to revisit

- Memory: each update, revocation or removal without a restart leaves the earlier version's assemblies and compiled code in memory until
  the next restart. Test processes keep one copy per test host.
- A plugin's static fields now live as long as the process; a plugin that keeps host services in a static field keeps them alive.
- `LoadedPlugin.ContextReference`, `PluginRuntime.PendingUnloads` and the unload tracking still work for collectible contexts; once the
  minimum supported runtime contains the fix above, `PluginLoadContext` can be made collectible again (and the stress tests rerun
  without the opt-in).
