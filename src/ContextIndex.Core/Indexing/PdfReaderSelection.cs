// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Indexing;

/// <summary>
/// Which reader the PDF analyzer of a host uses (<see cref="Settings.SystemSettings.AttachmentPdfEngineReader"/>): the in-process reader
/// (default), or the engine's reader, which reads every file in a helper process with limits. One instance per host (a singleton); the
/// settings store sets it whenever it reads or saves the settings.
/// </summary>
public sealed class PdfReaderSelection
{
    private volatile bool useEngine;

    public bool UseEngineReader
    {
        get => useEngine;
        set => useEngine = value;
    }
}
