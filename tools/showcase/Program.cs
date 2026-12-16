// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;

namespace ContextIndex.Showcase
{
    // Documentation screenshots (docs-site/):
    //   dotnet run --project tools/showcase -c Release -- --scenario docs [--work <dir>] [--cache <dir>] [--site <dir>] [--screenshots <dir>]
    //       [--langs en,de,fr,es,it,pt,tr,el,ar] [--themes light,dark] [--compare-with <dir of the previous images>]
    //       [--postgres-admin <connection string>] [--chat-models id,id] [--docs-steps setup,models,troubleshooting] [--hash-embeddings]
    //       [--compose-only | --check-markers] [--only setup/,ai-models/card]
    //       [--docs-style classic|aurora|studio|spotlight] [--docs-insets projects/list,…] [--docs-format webp|png]
    //       [--docs-highlights <highlights.json> --out <dir>]
    public static class ShowcaseProgram
    {
        public static async Task<int> Main(string[] args)
        {
            // The media tool (tools/media): `dotnet run --project tools/showcase -- media status|affected|regenerate …`.
            if (args.Length > 0 && args[0] == "media") return ContextIndex.Media.Cli.MediaCli.Execute(args[1..]);
            var options = ShowcaseOptions.Parse(args);
            var stopwatch = Stopwatch.StartNew();
            void Log(string message) => Console.WriteLine($"[{stopwatch.Elapsed:mm\\:ss}] {message}");

            Log($"Work directory: {options.WorkDirectory}");
            Directory.CreateDirectory(options.WorkDirectory);

            try
            {
                await new Docs.DocsScenario(options, Log).RunAsync();
            }
            catch (InvalidOperationException refused) when (!options.ComposeOnly && !options.CheckMarkers && IsRefusal(refused))
            {
                // Every step ran and the capture manifest is saved; only the refused captures (a marked region not on its picture, a
                // table cut off at the side) are wrong. The others are composed, and the exit code tells the media tool to fail only
                // the screenshots without an image (it removes the old captures before a recapture, so a refused one has none).
                Log(refused.Message);
                await new Docs.DocsComposer(options, Path.Combine(options.WorkDirectory, "docs-captures"), Log).RunAsync();
                Log($"Done with refused captures (exit code {ContextIndex.Media.Screenshots.ScreenshotRegenerator.RefusedCapturesExitCode})");
                return ContextIndex.Media.Screenshots.ScreenshotRegenerator.RefusedCapturesExitCode;
            }
            Log("Done");
            return 0;
        }

        /// <summary>
        /// The error DocsScenario.RunAsync raises after all steps when captures were refused ("<n> capture(s) refused:"), before it composes.
        /// Recognised here, outside the capture code, so that handling it does not change the fingerprint of any screenshot.
        /// </summary>
        internal static bool IsRefusal(InvalidOperationException ex) =>
            System.Text.RegularExpressions.Regex.IsMatch(ex.Message, @"^\d+ capture\(s\) refused:");
    }

    public sealed record ShowcaseOptions
    {
        public required string RepositoryRoot { get; init; }
        public required string ToolDirectory { get; init; }
        public required string WorkDirectory { get; init; }
        public required string OutputDirectory { get; init; }
        public required string CacheDirectory { get; init; }
        public bool ReuseData { get; init; }
        public bool ComposeOnly { get; init; }
        /// <summary>Docs scenario: compose every image from the existing captures and check its markers, write nothing (<c>--check-markers</c>).</summary>
        public bool CheckMarkers { get; init; }
        public bool HashEmbeddings { get; init; }
        public string? Only { get; init; }
        /// <summary>Capture steps to run (dashboard, search, graph, developers, models, chat, arabic); null: all.</summary>
        public IReadOnlySet<string>? Steps { get; init; }
        /// <summary><c>readme</c> (default): the README compositions; <c>docs</c>: the documentation screenshots (Docs/DocsScenario.cs).</summary>
        public string Scenario { get; init; } = "docs";
        /// <summary>The documentation site (default <c>docs-site</c>): metadata to src/data/screenshots.json.</summary>
        public string SiteDirectory { get; init; } = "";
        /// <summary>
        /// The checkout of the screenshot branch <c>docs-screenshots</c> (default <c>&lt;site&gt;/screenshots</c>, made by
        /// docs-site/scripts/fetch-screenshots.mjs --worktree): images to its <c>img/docs</c>.
        /// </summary>
        public string ScreenshotsDirectory { get; init; } = "";
        /// <summary>Docs scenario: the UI languages of this run (<c>--langs de,fr</c>); null: all nine. Other languages' images are kept.</summary>
        public IReadOnlyList<string>? Languages { get; init; }
        /// <summary>Docs scenario: the themes of this run (<c>--themes dark</c>); null: light and dark. Other themes' captures are kept.</summary>
        public IReadOnlyList<string>? Themes { get; init; }
        /// <summary>
        /// Docs scenario: a folder with the previous images (same relative paths, <c>img/docs/…</c>). Every composed image is compared
        /// with its previous one pixel by pixel in the browser; the result goes to <c>&lt;screenshots&gt;/compare.json</c> (tools/media keeps
        /// the previous file when nothing visible changed).
        /// </summary>
        public string? CompareWith { get; init; }
        /// <summary>Superuser connection string of a PostgreSQL server for the failing setup checks (temporary roles, dropped afterwards).</summary>
        public string? PostgresAdmin { get; init; }
        /// <summary>Catalog ids of the chat models of the docs scenario (default Docs.DocsScenario.DefaultChatModels).</summary>
        public IReadOnlyList<string>? ChatModels { get; init; }
        /// <summary>Docs scenario steps (setup, models); null: all.</summary>
        public IReadOnlySet<string>? DocsSteps { get; init; }
        /// <summary>Visual style of the documentation screenshots (templates/docs/styles.css): aurora (default, the published look), classic, studio, spotlight.</summary>
        public string DocsStyle { get; init; } = "aurora";
        /// <summary>Screenshot names (prefixes) whose small marked controls get zoomed close-ups under the window (not classic).</summary>
        public IReadOnlyList<string>? DocsInsets { get; init; }
        /// <summary>Image format of the documentation screenshots: webp (default, quality 0.80) or png (lossless, for reviews).</summary>
        public string DocsFormat { get; init; } = "webp";

        public string CapturesDirectory => Path.Combine(WorkDirectory, "captures");

        public static ShowcaseOptions Parse(string[] args)
        {
            string? Value(string name)
            {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            var tool = FindToolDirectory();
            var repo = Path.GetFullPath(Path.Combine(tool, "..", ".."));
            var scenario = Value("--scenario") ?? "docs";
            if (scenario != "docs") throw new ArgumentException("Expected --scenario docs.");
            var work = Path.GetFullPath(Value("--work") ?? Path.Combine(repo, "artifacts", "docs-screenshots"));
            return new ShowcaseOptions
            {
                RepositoryRoot = repo,
                ToolDirectory = tool,
                WorkDirectory = work,
                OutputDirectory = Path.GetFullPath(Value("--out") ?? Path.Combine(repo, "docs", "images", "showcase")),
                // The embedding model download (135 MB) is kept between runs; the data directory is always fresh.
                CacheDirectory = Path.GetFullPath(Value("--cache") ?? Path.Combine(work, "cache")),
                ReuseData = args.Contains("--reuse-data"),
                ComposeOnly = args.Contains("--compose-only"),
                CheckMarkers = args.Contains("--check-markers"),
                HashEmbeddings = args.Contains("--hash-embeddings"),
                Only = Value("--only"),
                Steps = Value("--steps")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(),
                Scenario = scenario,
                SiteDirectory = Path.GetFullPath(Value("--site") ?? Path.Combine(repo, "docs-site")),
                ScreenshotsDirectory = Path.GetFullPath(Value("--screenshots") ?? Path.Combine(Value("--site") ?? Path.Combine(repo, "docs-site"), "screenshots")),
                Languages = Value("--langs")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                Themes = Value("--themes")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                CompareWith = Value("--compare-with") is { } compare ? Path.GetFullPath(compare) : null,
                PostgresAdmin = Value("--postgres-admin") ?? Environment.GetEnvironmentVariable("CONTEXTINDEX_DOCS_POSTGRES_ADMIN"),
                ChatModels = Value("--chat-models")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                DocsSteps = Value("--docs-steps")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(),
                DocsStyle = Value("--docs-style") is { } docsStyle
                    ? docsStyle is "classic" or "aurora" or "studio" or "spotlight" ? docsStyle
                        : throw new ArgumentException("--docs-style must be classic, aurora, studio or spotlight.")
                    : "aurora",
                DocsInsets = Value("--docs-insets")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                DocsFormat = Value("--docs-format") is { } docsFormat
                    ? docsFormat is "webp" or "png" ? docsFormat : throw new ArgumentException("--docs-format must be webp or png.")
                    : "webp",
            };
        }

        private static string FindToolDirectory()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.Showcase.csproj"))) return dir.FullName;
                var nested = Path.Combine(dir.FullName, "tools", "showcase");
                if (File.Exists(Path.Combine(nested, "ContextIndex.Showcase.csproj"))) return nested;
            }
            throw new InvalidOperationException("tools/showcase not found above " + AppContext.BaseDirectory);
        }
    }
}
