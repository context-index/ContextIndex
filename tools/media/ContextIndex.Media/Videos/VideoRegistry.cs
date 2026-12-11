// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Media.Videos;

/// <summary>
/// <c>tools/media/videos/videos.registry.json</c>: every video composition with its project and renderer, scenes, the screenshots,
/// footage, audio and UI strings it uses, the UI components it shows or recreates, its render settings, and the rendered output of every
/// language with checksum, fingerprint, date, commit and validity. Engine-agnostic: the <see cref="VideoProject.Renderer"/> names the
/// adapter (<see cref="IVideoRenderer"/>) that lists, renders and previews the project's compositions.
/// </summary>
public sealed class VideoRegistry
{
    public int Schema { get; set; } = 1;
    public string About { get; set; } =
        "Compositions are edited by hand (sources, scenes, inputs); inputs' checksums and outputs are maintained by tools/media (video status|render). See tools/media/README.md.";
    public List<VideoProject> Projects { get; set; } = [];
    public List<VideoComposition> Compositions { get; set; } = [];

    public VideoComposition? Find(string id) => Compositions.FirstOrDefault(c => c.Id == id);
    public VideoProject? Project(string id) => Projects.FirstOrDefault(p => p.Id == id);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static VideoRegistry Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<VideoRegistry>(File.ReadAllText(path), Json) ?? new() : new();

    public static VideoRegistry Parse(string json) => JsonSerializer.Deserialize<VideoRegistry>(json, Json) ?? new();

    public string ToJson() => Infrastructure.JsonFormat.Write(JsonSerializer.SerializeToNode(this, Json));

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToJson());
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class VideoProject
{
    public string Id { get; set; } = "";
    /// <summary>The adapter that drives the project (<c>remotion</c>; another engine adds its own adapter).</summary>
    public string Renderer { get; set; } = "";
    /// <summary>The project folder (repository-relative, with a trailing slash).</summary>
    public string Path { get; set; } = "";
    /// <summary>The entry point the renderer bundles (relative to the project).</summary>
    public string Entry { get; set; } = "";
    /// <summary>Project files whose change affects every composition (lockfile, renderer configuration).</summary>
    public List<string> SharedFiles { get; set; } = [];
    /// <summary>Files that only register compositions (their change affects none by itself).</summary>
    public List<string> RegistrationFiles { get; set; } = [];
    public string? Version { get; set; }
    public string? Licence { get; set; }
}

public sealed class VideoComposition
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Project { get; set; } = "";
    /// <summary>The composition id inside the project (what the renderer renders).</summary>
    public string CompositionId { get; set; } = "";
    /// <summary>The composition's entry file (repository-relative); its import closure is the composition's source.</summary>
    public string Source { get; set; } = "";
    /// <summary>The folder of static inputs the renderer serves for this composition (relative to the project).</summary>
    public string PublicDir { get; set; } = "";
    public string Kind { get; set; } = "";
    public List<string> Languages { get; set; } = [];
    /// <summary>The theme of the UI the video shows: the light theme (ContextIndex has no dark theme of its own; the dark theme is the Dark Mode plugin).</summary>
    public string Theme { get; set; } = "light";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Fps { get; set; }
    public double DurationSeconds { get; set; }
    public RenderSettings Render { get; set; } = new();
    public List<VideoScene> Scenes { get; set; } = [];
    /// <summary>Binary inputs (voice, footage, prepared stills) on the assets branch, and files copied from the repository.</summary>
    public List<VideoInput> Inputs { get; set; } = [];
    /// <summary>UI strings the video shows, per language (resource keys of the web UI).</summary>
    public List<string> Keys { get; set; } = [];
    /// <summary>Narration: the text files (on main) and the voice (see the voice-over documentation of the media production repository).</summary>
    public NarrationInfo? Narration { get; set; }
    public SortedDictionary<string, VideoOutput> Outputs { get; set; } = new(StringComparer.Ordinal);
    public string? Notes { get; set; }
}

public sealed class RenderSettings
{
    public string Codec { get; set; } = "h264";
    public int Crf { get; set; } = 18;
    /// <summary>Input props of the composition; <c>{lang}</c> is replaced by the language of the render.</summary>
    public Dictionary<string, object?> Props { get; set; } = [];
    /// <summary>A voice track muxed in after a muted render (path inside the public folder), with a fade at the end.</summary>
    public string? MuxAudio { get; set; }
    public double FadeOutSeconds { get; set; }
    /// <summary>The output file name; <c>{lang}</c> is replaced.</summary>
    public string Output { get; set; } = "";
}

public sealed class VideoScene
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string? File { get; set; }
    /// <summary>Screenshots shown, with the variant (<c>{lang}</c> for the render language) and how they are used.</summary>
    public List<SceneScreenshot> Screenshots { get; set; } = [];
    /// <summary>Recorded footage (inputs) of the running app.</summary>
    public List<string> Footage { get; set; } = [];
    public List<string> Audio { get; set; } = [];
    /// <summary>UI components the scene shows; recreated ones (animated in the video instead of a screenshot) are marked.</summary>
    public List<SceneComponent> Components { get; set; } = [];
}

public sealed class SceneScreenshot
{
    public string Id { get; set; } = "";
    public string Variant { get; set; } = "{lang}.dark";
    /// <summary><c>published</c> (the composed documentation image) or <c>raw-capture</c> (the unannotated capture, cropped).</summary>
    public string Use { get; set; } = "published";
    /// <summary>The input file it becomes (in the composition's public folder).</summary>
    public string? Input { get; set; }
}

public sealed class SceneComponent
{
    public string Name { get; set; } = "";
    /// <summary>True when the video redraws the component (its look must follow the component, its tokens and its strings).</summary>
    public bool Recreated { get; set; }
    /// <summary>Source files the video depends on directly: what a recreation follows (component, scoped CSS, tokens), or the pages of recorded footage.</summary>
    public List<string> Files { get; set; } = [];
}

public sealed class VideoInput
{
    /// <summary>Path inside the composition's public folder.</summary>
    public string Path { get; set; } = "";
    /// <summary><c>assets-branch</c>, <c>repository</c> (a file of main, copied), <c>screenshots-branch</c> (a published screenshot) or <c>generated</c>.</summary>
    public string Source { get; set; } = "";
    /// <summary>For repository and branch sources: the path there (<c>{lang}</c> replaced).</summary>
    public string? From { get; set; }
    public string? Sha256 { get; set; }
    public long? Bytes { get; set; }
    /// <summary>Per language (an input with <c>{lang}</c>): checksums by language.</summary>
    public SortedDictionary<string, string>? Sha256ByLanguage { get; set; }
    public string? Note { get; set; }
}

public sealed class NarrationInfo
{
    public string Voice { get; set; } = "";
    public List<string> Text { get; set; } = [];
    public string? Reference { get; set; }
}

public sealed class VideoOutput
{
    public string File { get; set; } = "";
    public string? Sha256 { get; set; }
    public long? Bytes { get; set; }
    /// <summary><c>source.inputs.ui.render</c> short hashes.</summary>
    public string? Fingerprint { get; set; }
    public string? Rendered { get; set; }
    public string? Commit { get; set; }
    public string Status { get; set; } = "missing";
    public string? Reason { get; set; }
    /// <summary>Where the published file is (release asset name or a local path for renders not published yet).</summary>
    public string? Location { get; set; }
}
