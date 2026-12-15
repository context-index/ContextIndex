// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;

namespace ContextIndex.Media.Infrastructure;

/// <summary>
/// Writes a file so that a crash, a power loss or a blue screen never leaves a half-written target: the content goes to a temporary
/// file next to it, is flushed to the disk (a rename alone can survive a crash while the data does not, which leaves an empty file),
/// and only then replaces the target in one rename. A leftover temporary file is harmless and removed by the next run.
/// </summary>
public static class AtomicFile
{
    public const string TemporarySuffix = ".tmp";

    public static void WriteAllText(string path, string text) =>
        Write(path, stream => stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text)));

    public static void Copy(string source, string target) =>
        Write(target, stream =>
        {
            using var input = File.OpenRead(source);
            input.CopyTo(stream);
        });

    private static void Write(string path, Action<FileStream> fill)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + TemporarySuffix;
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fill(stream);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}
