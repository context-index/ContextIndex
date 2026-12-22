// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Indexing;

/// <summary>
/// Which reader the PDF analyzer of a host uses (<see cref="Settings.SystemSettings.AttachmentPdfEngineReader"/>): the engine's reader, which
/// reads every file in a helper process with limits (default), or the previous in-process reader (kept switchable for one release). One instance
/// per host (a singleton); the settings store sets it whenever it reads or saves the settings. Inputs of lower trust (chat uploads) are read
/// inside <see cref="UntrustedInput"/>: always with the engine's reader, whatever the setting says.
/// </summary>
public sealed class PdfReaderSelection
{
    private static readonly AsyncLocal<bool> untrusted = new();
    private volatile bool useEngine = true;

    /// <summary>The setting of the host (default true).</summary>
    public bool UseEngineReader
    {
        get => useEngine;
        set => useEngine = value;
    }

    /// <summary>True when the engine's reader reads now: the setting, or an <see cref="UntrustedInput"/> scope.</summary>
    public bool EngineReaderNow => useEngine || untrusted.Value;

    /// <summary>True inside an <see cref="UntrustedInput"/> scope: the PDF reader then never reuses a helper process (one per file).</summary>
    public static bool InUntrustedInput => untrusted.Value;

    /// <summary>Until disposed, PDF files of this call (and the calls it starts) are read by the engine's reader in a helper process.</summary>
    public static IDisposable UntrustedInput()
    {
        var before = untrusted.Value;
        untrusted.Value = true;
        return new Scope(() => untrusted.Value = before);
    }

    private sealed class Scope(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
