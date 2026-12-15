// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>
/// A generator that fails halfway still saves its capture manifest (<c>DocsScenario</c> saves it in a <c>finally</c>) before it exits,
/// but composes nothing. The captures it took are then good: composing them (<c>--compose-only</c>) keeps the work of the run and
/// only the captures it did not reach fail. A generator that was killed (out of memory, a crash of the machine) did not save the
/// manifest, so its new capture files have no entry that describes them; those must be taken again.
/// </summary>
public static class CaptureSalvage
{
    /// <summary>The manifest in <paramref name="captureDirectory"/> was written after <paramref name="generatorStartedUtc"/>: by the run that just failed.</summary>
    public static bool ManifestSavedSince(string captureDirectory, DateTime generatorStartedUtc)
    {
        var manifest = Path.Combine(captureDirectory, "manifest.json");
        return File.Exists(manifest) && File.GetLastWriteTimeUtc(manifest) >= generatorStartedUtc;
    }
}
