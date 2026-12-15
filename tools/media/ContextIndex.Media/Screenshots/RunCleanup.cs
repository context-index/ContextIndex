// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Screenshots;

/// <summary>
/// Deletes the temporary files of a screenshot run as early as it is safe, so a long run does not fill the disk: the staged and the
/// previous image of a variant and its raw capture once the variant is committed, the generator's per-step data directories when its
/// process has ended, and the whole staging folder when the run is finished. Never touches the published images, the models
/// installation (<c>&lt;work&gt;/data</c>), the clones, or the capture manifest. A file that cannot be deleted is logged and left.
/// </summary>
public sealed class RunCleanup(string workDirectory, string stagingDirectory, string targetDirectory, bool keepCaptures, Action<string> log)
{
    /// <summary>The generator's per-step data directories (<c>data-setup</c>, <c>data-admin</c>, …): each step makes its own fresh, so none outlives its process.</summary>
    public const string StepDataPattern = "data-*";

    private string StagedImages => Path.Combine(stagingDirectory, "screenshots");
    private string Previous => Path.Combine(stagingDirectory, "previous");

    /// <summary>A variant is committed (published, registry and journal written): its temporary files are no longer needed.</summary>
    public void VariantCommitted(PlannedVariant variant, string imageFile)
    {
        var relative = imageFile.Replace('/', Path.DirectorySeparatorChar);
        DeleteFile(Path.Combine(StagedImages, relative));
        DeleteFile(Path.Combine(Previous, relative));
        if (!keepCaptures) DeleteFile(variant.CapturePath(workDirectory));
    }

    /// <summary>The generator process of a run has ended: its per-step data directories are not needed again.</summary>
    public void PruneStepData()
    {
        foreach (var data in Directory.Exists(workDirectory) ? Directory.EnumerateDirectories(workDirectory, StepDataPattern) : Array.Empty<string>())
            DeleteDirectory(data);
    }

    /// <summary>The comparison of an earlier generator run would be read as the next run's.</summary>
    public void ForgetComparison() => DeleteFile(Path.Combine(StagedImages, "compare.json"));

    /// <summary>Everything the run itself made that is not needed between two generator runs (the disk guard's emergency, and the start of a run).</summary>
    public void OwnTemporaryFiles()
    {
        DeleteDirectory(StagedImages);
        DeleteDirectory(Previous);
        PruneStepData();
        // The half-written files of an interrupted publish: next to the published images and the registry.
        var images = Path.Combine(targetDirectory, "img");
        foreach (var temp in Directory.Exists(images) ? Directory.EnumerateFiles(images, "*" + AtomicFile.TemporarySuffix, SearchOption.AllDirectories) : Array.Empty<string>())
            DeleteFile(temp);
    }

    /// <summary>The run is finished: the staging folder (images, previous images, staged metadata) is not needed again.</summary>
    public void RunFinished() => DeleteDirectory(stagingDirectory);

    private void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"cleanup: cannot delete {path}: {ex.Message}");
        }
    }

    private void DeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            // Git marks object files read-only.
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"cleanup: cannot delete {path}: {ex.Message}");
        }
    }
}
