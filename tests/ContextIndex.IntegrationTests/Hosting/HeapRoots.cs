// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Runtime;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// What keeps an object alive: the paths from the GC roots (a thread's stack, a static, a strong handle, the finalizer queue) to it, read from a
/// dump of this process (ClrMD), so that a leak test names its cause instead of only counting. Slow (a dump of the whole process), so only
/// for a failure.
/// </summary>
internal static class HeapRoots
{
    private const int MaxPaths = 3;
    private const int MaxLinks = 60;

    /// <summary>The root paths of the still reachable targets, or why they could not be read; never throws.</summary>
    public static string Describe(IReadOnlyList<WeakReference> references, TimeSpan limit)
    {
        var handles = new List<GCHandle>();
        var dump = Path.Combine(Path.GetTempPath(), $"ci-heaproots-{Environment.ProcessId}-{Guid.NewGuid():N}.dmp");
        try
        {
            foreach (var reference in references)
                if (WeakHandle(reference) is { } handle) handles.Add(handle);
            if (handles.Count == 0) return "(the objects were collected meanwhile)";
            using var cancel = new CancellationTokenSource(limit);
            new DiagnosticsClient(Environment.ProcessId).WriteDump(DumpType.WithHeap, dump);
            using var target = DataTarget.LoadDump(dump);
            using var runtime = target.ClrVersions[0].CreateRuntime();
            var heap = runtime.Heap;
            // The weak handles made here find the objects in the snapshot (an address read in this process could move before the snapshot).
            var addresses = handles.Select(h => (ulong)GCHandle.ToIntPtr(h)).ToHashSet();
            var objects = runtime.EnumerateHandles().Where(h => addresses.Contains(h.Address) && !h.Object.IsNull).Select(h => h.Object.Address).ToList();
            if (objects.Count == 0) return "(the objects were not found in the snapshot)";
            var text = new StringBuilder();
            var paths = 0;
            foreach (var (root, chain) in new GCRoot(heap, objects).EnumerateRootPaths(cancel.Token))
            {
                text.AppendLine().Append("Root path ").Append(++paths).Append(": ").Append(Describe(root));
                // A static field is a strong handle to its type's statics array: name the field that holds the path's next object.
                if (root is ClrHandle && chain?.Next is { } held && StaticFieldHolding(runtime, held.Object) is { } field) text.Append(", static field ").Append(field);
                text.AppendLine();
                AppendChain(text, heap, chain);
                if (paths == MaxPaths) break;
            }
            return paths == 0 ? "(no root path found in the snapshot)" : text.ToString();
        }
        catch (Exception ex)
        {
            return $"(the root paths could not be read: {ex.GetType().Name}: {ex.Message})";
        }
        finally
        {
            foreach (var handle in handles) handle.Free();
            try { File.Delete(dump); }
            catch (IOException) { /* Best effort: a temporary file. */ }
        }
    }

    /// <summary>A weak handle of the reference's target (in a frame of its own: no strong reference stays on the caller's stack).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GCHandle? WeakHandle(WeakReference reference) => reference.Target is { } target ? GCHandle.Alloc(target, GCHandleType.Weak) : null;

    private static string Describe(ClrRoot root) => root switch
    {
        ClrStackRoot stack => $"stack of managed thread {stack.StackFrame?.Thread?.ManagedThreadId} in {stack.StackFrame?.Method?.Signature ?? stack.StackFrame?.FrameName}",
        ClrHandle handle => $"{handle.HandleKind} handle",
        _ => root.RootKind.ToString(),
    };

    private static string? StaticFieldHolding(ClrRuntime runtime, ulong address)
    {
        foreach (var domain in runtime.AppDomains)
        foreach (var module in domain.Modules)
        foreach (var type in module.EnumerateTypesWithStaticFields())
        foreach (var field in type.StaticFields)
            if (field.IsObjectReference && field.IsInitialized(domain) && field.ReadObject(domain).Address == address) return $"{type.Name}.{field.Name}";
        return null;
    }

    private static void AppendChain(StringBuilder text, ClrHeap heap, GCRoot.ChainLink? link)
    {
        var links = new List<ulong>();
        for (; link is not null; link = link.Next) links.Add(link.Object);
        for (var i = 0; i < links.Count; i++)
        {
            if (links.Count > MaxLinks && i == MaxLinks / 2)
            {
                text.Append("    ... ").Append(links.Count - MaxLinks).AppendLine(" more ...");
                i = links.Count - MaxLinks / 2;
            }
            var obj = heap.GetObject(links[i]);
            text.Append("    ").Append(obj.Type?.Name ?? "?").Append(Detail(obj));
            if (i + 1 < links.Count) text.Append(" -> ").Append(Field(obj, links[i + 1]));
            text.AppendLine();
        }
    }

    /// <summary>What says more than the type: a thread's name, a delegate's method.</summary>
    private static string Detail(ClrObject obj)
    {
        try
        {
            if (obj.Type?.Name == "System.Threading.Thread" && obj.TryReadStringField("_name", null, out var name)) return $" (\"{name}\")";
            if (obj.IsDelegate && obj.AsDelegate().GetDelegateTarget()?.Method is { } method) return $" ({method.Signature})";
        }
        catch (Exception)
        {
            // Best effort: the type name is enough.
        }
        return "";
    }

    private static string Field(ClrObject obj, ulong next)
    {
        foreach (var reference in obj.EnumerateReferencesWithFields(carefully: true, considerDependantHandles: true))
        {
            if (reference.Object.Address != next) continue;
            if (reference.IsDependentHandle) return "(dependent handle)";
            if (reference.IsArrayElement) return "[]";
            return reference.Field?.Name ?? "?";
        }
        return "?";
    }
}
