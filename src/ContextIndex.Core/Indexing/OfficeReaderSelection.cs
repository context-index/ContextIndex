// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Indexing;

/// <summary>
/// Which reader the Word, PowerPoint and Excel analyzers of a host use (<see cref="Settings.SystemSettings.AttachmentOfficeEngineReader"/>): the
/// reader of ContextIndex Engine (default), or the previous reader (Open XML SDK, kept switchable for one release). One instance per host (a
/// singleton); the settings store sets it whenever it reads or saves the settings. Inputs of lower trust (chat uploads, read inside
/// <see cref="PdfReaderSelection.UntrustedInput"/>) are always read by the engine's reader, whatever the setting says.
/// </summary>
public sealed class OfficeReaderSelection
{
    private volatile bool useEngine = true;

    /// <summary>The setting of the host (default true).</summary>
    public bool UseEngineReader
    {
        get => useEngine;
        set => useEngine = value;
    }

    /// <summary>True when the engine's reader reads now: the setting, or a <see cref="PdfReaderSelection.UntrustedInput"/> scope.</summary>
    public bool EngineReaderNow => useEngine || PdfReaderSelection.InUntrustedInput;
}
