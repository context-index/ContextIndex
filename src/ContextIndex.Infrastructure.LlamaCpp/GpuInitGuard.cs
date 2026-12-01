// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// Remembers a GPU initialization that never completed: a marker file is written before the Vulkan probe, the native Vulkan backend and
/// loading a model onto the GPU, and removed afterwards. A marker left by an ended process means the driver took the process down; the GPU
/// then stays off (CPU) until an administrator retries, so a broken driver cannot crash the server on every start.
/// </summary>
public sealed class GpuInitGuard(string directory)
{
    private readonly Lock gate = new();
    private bool? previousFailed;
    private string? previousStage;
    private int depth;

    public string MarkerPath => Path.Combine(directory, ".gpu-init");

    /// <summary>A marker of an ended process was found (evaluated once, before this process wrote its own).</summary>
    public bool PreviousAttemptFailed
    {
        get
        {
            lock (gate)
            {
                Evaluate();
                return previousFailed == true;
            }
        }
    }

    /// <summary>What the failed attempt was doing ("probe", "native", "load").</summary>
    public string? PreviousStage
    {
        get
        {
            lock (gate)
            {
                Evaluate();
                return previousStage;
            }
        }
    }

    public void Begin(string stage)
    {
        lock (gate)
        {
            Evaluate();
            depth++;
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(MarkerPath, string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}\n{stage}\n{DateTimeOffset.UtcNow:O}\n"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Without a writable folder the guard cannot help; GPU initialization still runs.
            }
        }
    }

    public void Complete()
    {
        lock (gate)
        {
            depth = Math.Max(0, depth - 1);
            if (depth == 0) Delete();
        }
    }

    /// <summary>The process ends normally (shutdown while a GPU step runs is not a driver failure).</summary>
    public void Abandon()
    {
        lock (gate)
        {
            if (depth == 0) return;
            depth = 0;
            Delete();
        }
    }

    /// <summary>Forgets a failed attempt (an administrator retries the GPU).</summary>
    public void Reset()
    {
        lock (gate)
        {
            previousFailed = false;
            previousStage = null;
            if (depth == 0) Delete();
        }
    }

    private void Evaluate()
    {
        if (previousFailed is not null) return;
        previousFailed = false;
        try
        {
            if (!File.Exists(MarkerPath)) return;
            var lines = File.ReadAllLines(MarkerPath);
            var pid = lines.Length > 0 && int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : 0;
            // Another running process (a second instance on the same data folder) is initializing right now: not a failure.
            if (pid != 0 && pid != Environment.ProcessId && Running(pid)) return;
            previousFailed = true;
            previousStage = lines.Length > 1 ? lines[1] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool Running(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private void Delete()
    {
        try { File.Delete(MarkerPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
