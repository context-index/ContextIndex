// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ContextIndex.Media.Videos;

/// <summary>One render of one composition in one language.</summary>
public sealed record RenderRequest(VideoProject Project, VideoComposition Composition, string Language, string OutputFile, IReadOnlyDictionary<string, object?> Props);

/// <summary>
/// The engine adapter of a video project. The registry, the dependency tracking, the change detection and the commands only talk to
/// this interface; adding another engine (for example Revideo) means one more adapter registered in <see cref="VideoRenderers"/> and the
/// project's sources under tools/media/&lt;engine&gt; with <c>renderer</c> set in the registry.
/// </summary>
public interface IVideoRenderer
{
    string Name { get; }

    /// <summary>The composition ids the project defines (asks the engine; <paramref name="publicDir"/>: static files to bundle with it).</summary>
    IReadOnlyList<string> ListCompositions(string repositoryRoot, VideoProject project, string? publicDir);

    /// <summary>Renders one composition to a file; returns the exit code (0: the file is written).</summary>
    int Render(string repositoryRoot, RenderRequest request, Action<string> log);

    /// <summary>The process that opens the engine's preview for a composition.</summary>
    ProcessStartInfo Preview(string repositoryRoot, VideoProject project, VideoComposition? composition);
}

public static class VideoRenderers
{
    private static readonly Dictionary<string, IVideoRenderer> All = new(StringComparer.Ordinal) { ["remotion"] = new RemotionRenderer() };

    public static IVideoRenderer For(VideoProject project) =>
        All.TryGetValue(project.Renderer, out var renderer) ? renderer : throw new InvalidOperationException($"No renderer adapter '{project.Renderer}' (known: {string.Join(", ", All.Keys)}).");

    /// <summary>Registers another adapter (tests, or a new engine).</summary>
    public static void Register(IVideoRenderer renderer) => All[renderer.Name] = renderer;
}

/// <summary>
/// Remotion (https://www.remotion.dev, licence: see tools/media/README.md): <c>remotion compositions|render|studio</c> (the project's CLI) in the
/// project folder, with the composition's own public folder (<c>--public-dir</c>), the props as a JSON file, H.264 at the registry's
/// CRF; a composition with a separate voice track is rendered muted and the voice is muxed in with ffmpeg (fade at the end).
/// </summary>
public sealed class RemotionRenderer : IVideoRenderer
{
    public string Name => "remotion";

    public IReadOnlyList<string> ListCompositions(string repositoryRoot, VideoProject project, string? publicDir)
    {
        // The shared fonts load when the bundle loads: list with a composition's static folder (after npm run fetch-inputs).
        string[] args = publicDir is null ? [Cli, "compositions", project.Entry, "--quiet"] : [Cli, "compositions", project.Entry, "--quiet", $"--public-dir={publicDir}"];
        var (exit, output) = Run(ProjectDir(repositoryRoot, project), "node", args, capture: true);
        if (exit != 0) throw new InvalidOperationException("remotion compositions failed:\n" + output);
        return output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(id => char.IsLetter(id[0]) && id.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')).ToList(); // --quiet: ids separated by white space
    }

    public int Render(string repositoryRoot, RenderRequest request, Action<string> log)
    {
        var dir = ProjectDir(repositoryRoot, request.Project);
        var output = Path.GetFullPath(request.OutputFile);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var props = Path.Combine(Path.GetTempPath(), $"media-props-{Guid.NewGuid():N}.json");
        File.WriteAllText(props, JsonSerializer.Serialize(request.Props));
        try
        {
            var mux = request.Composition.Render.MuxAudio;
            var picture = mux is null ? output : Path.ChangeExtension(output, ".picture.mp4");
            var args = new List<string>
            {
                Cli, "render", request.Project.Entry, request.Composition.CompositionId, picture,
                $"--codec={request.Composition.Render.Codec}", $"--crf={request.Composition.Render.Crf}", $"--props={props}",
                $"--public-dir={request.Composition.PublicDir}",
            };
            if (mux is not null) args.Add("--muted");
            log($"remotion {string.Join(' ', args.Skip(1))}");
            var (exit, _) = Run(dir, "node", args, capture: false);
            if (exit != 0 || mux is null) return exit;
            var voice = Path.Combine(dir, request.Composition.PublicDir, mux);
            var duration = Probe(picture);
            var fade = Math.Max(0, duration - request.Composition.Render.FadeOutSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var (muxExit, _) = Run(dir, "ffmpeg", ["-v", "error", "-y", "-i", picture, "-i", voice, "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
                "-af", $"afade=t=out:st={fade}:d={request.Composition.Render.FadeOutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                "-t", duration.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), "-movflags", "+faststart", output], capture: false);
            File.Delete(picture);
            return muxExit;
        }
        finally
        {
            File.Delete(props);
        }
    }

    public ProcessStartInfo Preview(string repositoryRoot, VideoProject project, VideoComposition? composition)
    {
        var info = new ProcessStartInfo("node") { WorkingDirectory = ProjectDir(repositoryRoot, project), UseShellExecute = false };
        foreach (var a in new[] { Cli, "studio", project.Entry }) info.ArgumentList.Add(a);
        if (composition is not null) info.ArgumentList.Add($"--public-dir={composition.PublicDir}");
        return info;
    }

    private static string ProjectDir(string root, VideoProject project) => Path.Combine(root, project.Path.TrimEnd('/'));

    /// <summary>The project's own Remotion CLI (node_modules, installed with npm ci): the version of the lockfile, no global install.</summary>
    private const string Cli = "node_modules/@remotion/cli/remotion-cli.js";

    private static double Probe(string file)
    {
        var (_, output) = Run(Path.GetDirectoryName(file)!, "ffprobe", ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", file], capture: true);
        return double.Parse(output.Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static (int Exit, string Output) Run(string directory, string file, IEnumerable<string> args, bool capture)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = capture, RedirectStandardError = capture };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException(file + " could not be started");
        var output = new StringBuilder();
        if (capture)
        {
            var err = process.StandardError.ReadToEndAsync();
            output.Append(process.StandardOutput.ReadToEnd());
            output.Append(err.Result);
        }
        process.WaitForExit();
        return (process.ExitCode, output.ToString());
    }
}
