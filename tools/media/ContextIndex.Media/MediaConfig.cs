// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media;

/// <summary>
/// The configuration of the media tool (<c>tools/media/media.config.json</c>): where the UI sources, the capture code, the registries and
/// the published images are, which capture step a capture method belongs to, the demo-data inputs of every step, and the rules that
/// classify a changed file (UI source mapped by the dependency graph, capture code, composition, video source, backend without media
/// work, unmappable and therefore conservative). Every value has a default for this repository.
/// </summary>
public sealed class MediaConfig
{
    public const string DefaultPath = "tools/media/media.config.json";

    public WebConfig Web { get; init; } = new();
    public CaptureConfig Capture { get; init; } = new();
    public ScreenshotStorageConfig Screenshots { get; init; } = new();
    public VideoConfig Videos { get; init; } = new();
    public CatalogConfig Catalog { get; init; } = new();
    public TranslationConfig Translations { get; init; } = new();

    /// <summary>Rules for changed files, first match wins (see <see cref="FileRule"/>).</summary>
    public List<FileRule> Rules { get; init; } = [];

    /// <summary>Two images count as the same when at most this fraction of their pixels differ by more than <see cref="PixelTolerance"/>.</summary>
    public double DifferentPixelRatio { get; init; } = 0.0005;

    /// <summary>Largest difference of a colour channel (0-255) that still counts as the same pixel (WebP and anti-aliasing noise).</summary>
    public int PixelTolerance { get; init; } = 10;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static MediaConfig Load(IRepoFiles files)
    {
        var text = files.ReadText(DefaultPath);
        return text is null ? new MediaConfig() : JsonSerializer.Deserialize<MediaConfig>(text, Json) ?? new MediaConfig();
    }

    public static MediaConfig LoadFrom(string repositoryRoot)
    {
        var path = Path.Combine(repositoryRoot, DefaultPath);
        return File.Exists(path) ? JsonSerializer.Deserialize<MediaConfig>(File.ReadAllText(path), Json) ?? new MediaConfig() : new MediaConfig();
    }
}

public sealed class WebConfig
{
    public string Components { get; init; } = "src/ContextIndex.Web/Components/";
    public string WwwRoot { get; init; } = "src/ContextIndex.Web/wwwroot/";
    public string Resources { get; init; } = "src/ContextIndex.Web/Resources/";
    /// <summary>The resource sets of the UI (base names of the .resx files).</summary>
    public List<string> ResourceSets { get; init; } = ["SharedResource"];
    /// <summary>The C# file that lists the UI languages (<c>new("de", "Deutsch", "ch.svg", false)</c>); the .resx suffixes are the fallback.</summary>
    public string Languages { get; init; } = "src/ContextIndex.Web/UiLanguages.cs";
    /// <summary>The document shell (head, global style sheets and scripts) and the router: part of every screenshot.</summary>
    public List<string> Shell { get; init; } = ["src/ContextIndex.Web/Components/App.razor", "src/ContextIndex.Web/Components/Routes.razor"];
    public string DefaultLayout { get; init; } = "MainLayout";
    /// <summary>C# sources outside the components whose types components use (a change maps to the components that name the type).</summary>
    public List<string> TypeSources { get; init; } = ["src/ContextIndex.Web/"];
    /// <summary>Type names never followed as dependencies (the host, the router's assembly marker).</summary>
    public List<string> IgnoredTypes { get; init; } = ["Program", "ContextIndexWebHost", "ServiceHosting", "SharedResource"];
}

public sealed class CaptureConfig
{
    /// <summary>The capture code of the documentation screenshots (<c>shots.PageAsync</c> / <c>shots.DetailAsync</c> calls).</summary>
    public List<string> Code { get; init; } = ["tools/showcase/Docs/"];

    /// <summary>Capture step of a capture method: file (prefix) and optional method name, first match wins.</summary>
    public List<StepRule> Steps { get; init; } =
    [
        new() { File = "tools/showcase/Docs/DocsScenario.cs", Method = "SetupAsync", Step = "setup" },
        new() { File = "tools/showcase/Docs/DocsScenario.cs", Method = "AfterSetupAsync", Step = "setup" },
        new() { File = "tools/showcase/Docs/DocsScenario.cs", Method = "CentralSetupAsync", Step = "setup" },
        new() { File = "tools/showcase/Docs/DocsScenario.cs", Method = "ContainerSetupAsync", Step = "setup" },
        new() { File = "tools/showcase/Docs/DocsScenario", Step = "models" },
        new() { File = "tools/showcase/Docs/DocsPartC", Step = "admin" },
        new() { File = "tools/showcase/Docs/DocsWorkspace.cs", Step = "workspace" },
        new() { File = "tools/showcase/Docs/ShotsTroubleshooting.cs", Step = "troubleshooting" },
    ];

    /// <summary>Steps that need the working installation of the models step in the work folder (<c>--reuse-data</c>).</summary>
    public List<string> StepsNeedingModels { get; init; } = ["admin", "workspace", "troubleshooting"];

    /// <summary>Steps that load local chat models (the generator takes the GpuLease for them).</summary>
    public List<string> StepsLoadingModels { get; init; } = ["models", "workspace", "troubleshooting"];

    /// <summary>The capture engine: a change re-captures every screenshot.</summary>
    public List<string> Engine { get; init; } =
    [
        "tools/showcase/Docs/DocsShots.cs", "tools/showcase/Docs/ShownPaths.cs", "tools/showcase/PageStyles.cs", "tools/showcase/DemoHost.cs",
        "tools/showcase/Docs/QuietResourceAlerts.cs", "tools/showcase/Docs/DocsResourceProbe.cs",
    ];

    /// <summary>Demo data and scenario inputs of each step (a change re-captures the step's screenshots).</summary>
    public Dictionary<string, List<string>> StepInputs { get; init; } = new()
    {
        ["setup"] = ["tools/showcase/Docs/PostgresFixtures.cs"],
        ["models"] = ["tools/showcase/Docs/RealRepositories.cs", "tools/showcase/DemoSeeder.cs", "tools/showcase/HashEmbeddingProviderFactory.cs"],
        ["admin"] = ["tools/showcase/Docs/RealRepositories.cs", "tools/showcase/Docs/DocsStandIns.cs", "tools/showcase/Docs/LocalMailbox.cs", "tools/showcase/Docs/PostgresFixtures.cs"],
        ["workspace"] = ["tools/showcase/Docs/RealRepositories.cs", "tools/showcase/Docs/DocsStandIns.cs"],
        ["troubleshooting"] = ["tools/showcase/Docs/RealRepositories.cs"],
    };

    /// <summary>
    /// Sources outside the web UI that render a screenshot (id or id prefix to file prefixes): the notification e-mail is built from the
    /// notification module's HTML templates, not from a Razor component.
    /// </summary>
    public Dictionary<string, List<string>> ShotSources { get; init; } = new()
    {
        ["notifications/email-layout"] = ["src/ContextIndex.Modules.Notifications/Channels/Templates/"],
        // The release notes page shows the repository's CHANGELOG.md (compiled into the web app).
        ["release-notes/"] = ["CHANGELOG.md"],
        // The API reference is Scalar's page, localised by the web host (not a Razor component).
        ["api-docs/page"] =
        [
            "src/ContextIndex.Web/ApiReferenceLocalization.cs", "src/ContextIndex.Web/ApiDocsLocalizer.cs", "src/ContextIndex.Web/OpenApiDocumentation.cs",
            "src/ContextIndex.Web/wwwroot/css/api-docs.css", "src/ContextIndex.Web/wwwroot/js/api-docs-csp.js",
            "src/ContextIndex.Web/Resources/ApiDocs*", "src/ContextIndex.Web/Resources/ScalarUi*",
        ],
    };

    /// <summary>The composition of the published images from the captures (frame, backdrop, numbered marks): a change only re-composes.</summary>
    public List<string> Compose { get; init; } =
    [
        "tools/showcase/templates/docs/", "tools/showcase/Docs/DocsComposer.cs", "tools/showcase/Composer.cs",
    ];
}

public sealed class CatalogConfig
{
    /// <summary>The committed text of the catalog (JSON Lines; tools/media/catalog/schema.sql).</summary>
    public string Directory { get; init; } = "tools/media/catalog/";
    /// <summary>
    /// The SQLite database: the main data and query store, committed (binary). Rebuilt from the text after every write and after a merge
    /// conflict (<c>media catalog build</c>); <c>media validate</c> fails when it differs from the text.
    /// </summary>
    public string Database { get; init; } = "tools/media/catalog/media-catalog.sqlite";
}

/// <summary>The translation catalog (tools/media/README.md, "Translation catalog"): which resource sets it tracks and where the docs are.</summary>
public sealed class TranslationConfig
{
    /// <summary>
    /// The resource sets whose keys are tracked (base names of the .resx files in <see cref="WebConfig.Resources"/>). The first set's keys
    /// keep their name, the keys of further sets are <c>Set:Key</c> (as in the screenshot dependencies). A language is tracked for a set
    /// when it has a file of that set.
    /// </summary>
    public List<string> ResourceSets { get; init; } = ["SharedResource", "ApiDocs", "ScalarUi"];
    /// <summary>The English documentation pages (Markdown and MDX).</summary>
    public string Docs { get; init; } = "docs-site/docs/";
    /// <summary>The translated documentation pages of a language (<c>{lang}</c>: the UI language code).</summary>
    public string TranslatedDocs { get; init; } = "docs-site/i18n/{lang}/docusaurus-plugin-content-docs/current/";
    /// <summary>How many screenshots the context of a key lists (the total is recorded as well).</summary>
    public int ScreenshotsPerKey { get; init; } = 8;
}

public sealed class StepRule
{
    public string File { get; init; } = "";
    public string? Method { get; init; }
    public string Step { get; init; } = "";
}

public sealed class ScreenshotStorageConfig
{
    public string Registry { get; init; } = "tools/media/screenshots/screenshots.registry.json";
    public string Index { get; init; } = "tools/media/screenshots/SCREENSHOT_INDEX.md";
    public string Components { get; init; } = "tools/media/dependencies/components.json";
    /// <summary>The public repository of the images, <c>owner/name</c>: they never enter this one.</summary>
    public string Repository { get; init; } = "context-index/contextindex-docs-screenshots";
    /// <summary>The branch of that repository with the generator's working set (the published sets are its tags).</summary>
    public string Branch { get; init; } = "work";
    /// <summary>The local clone of that branch (ignored by Git; <c>npm run fetch-screenshots</c> in docs-site/).</summary>
    public string Checkout { get; init; } = "docs-site/screenshots";
    /// <summary>Path of an image on that branch: <c>{name}</c>, <c>{lang}</c>, <c>{theme}</c>, <c>{ext}</c>.</summary>
    public string Pattern { get; init; } = "img/docs/{name}.{lang}.{theme}.{ext}";
    public string Format { get; init; } = "webp";
    /// <summary>The site's metadata (size and numbered marks of every image).</summary>
    public string SiteMetadata { get; init; } = "docs-site/src/data/screenshots.json";
    /// <summary>The documentation pages that show the screenshots (<c>&lt;Screenshot name="…"</c>).</summary>
    public string Docs { get; init; } = "docs-site/docs/";

    /// <summary>
    /// The themes every screenshot is taken in (owner decision 2026-12-04): the light theme (ContextIndex's own) and the dark theme (the
    /// Dark Mode plugin's, taken with its documentation stand-in tools/showcase/Docs/DocsDarkModePlugin.cs); see <see cref="Screenshots.ScreenshotThemes"/>.
    /// </summary>
    public List<string> Themes { get; init; } = [.. Screenshots.ScreenshotThemes.All];

    /// <summary>Areas whose screenshots are taken in other themes than <see cref="Themes"/> (area → themes). None by default.</summary>
    public Dictionary<string, List<string>> AreaThemes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Screenshots taken in other themes than their area's (id → themes): by default the screenshots that show ContextIndex without a dark
    /// theme, in the light theme only (<see cref="Screenshots.ScreenshotThemes.LightOnly"/>).
    /// </summary>
    public Dictionary<string, List<string>> ShotThemes { get; init; } =
        Screenshots.ScreenshotThemes.LightOnly.ToDictionary(id => id, _ => new List<string> { Screenshots.ScreenshotThemes.Light }, StringComparer.Ordinal);

    /// <summary>Every theme a variant may have: <see cref="Themes"/> and those of <see cref="AreaThemes"/> and <see cref="ShotThemes"/>, in that order.</summary>
    [JsonIgnore]
    public List<string> AllThemes => Themes.Concat(AreaThemes.Values.SelectMany(t => t)).Concat(ShotThemes.Values.SelectMany(t => t))
        .Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The themes of the screenshots of <paramref name="area"/>: the area's own list, else null (<see cref="Themes"/>).</summary>
    public List<string>? ThemesOf(string area) => AreaThemes.TryGetValue(area, out var themes) ? [.. themes] : null;

    /// <summary>The themes of the screenshot <paramref name="id"/>: its own list, else its area's, else null (<see cref="Themes"/>).</summary>
    public List<string>? ThemesOf(string id, string area) => ShotThemes.TryGetValue(id, out var themes) ? [.. themes] : ThemesOf(area);
}

public sealed class VideoConfig
{
    public string Registry { get; init; } = "tools/media/videos/videos.registry.json";
    public string Index { get; init; } = "tools/media/videos/VIDEO_INDEX.md";
    /// <summary>The orphan branch with the binary inputs of the videos (voice, footage, prepared stills).</summary>
    public string AssetsBranch { get; init; } = "media-assets";
    /// <summary>Where rendered videos are written locally (ignored by Git) before they are published as release assets.</summary>
    public string RenderDirectory { get; init; } = "artifacts/media/renders";
    /// <summary>
    /// The GitHub release that holds the rendered videos (replaceable assets, no history growth). It lives in the private repository
    /// context-index/ContextIndex-Media-Production, never in the product repository (which becomes public).
    /// </summary>
    public string ReleaseTag { get; init; } = "media-renders";
}

/// <summary>
/// How a changed file maps to media work. <see cref="Kind"/>:
/// <list type="bullet">
/// <item><c>ui</c>: a UI source of the dependency graph (components, style sheets, scripts, fonts, images, resources): mapped exactly.</item>
/// <item><c>capture</c>, <c>scenario</c>, <c>engine</c>, <c>compose</c>: screenshot generator code (mapped by the capture catalog and the steps).</item>
/// <item><c>video</c>: source of a video project (mapped by the import graph of its compositions).</item>
/// <item><c>none</c>: no media work (documentation, tests, the registries themselves, the site).</item>
/// <item><c>backend</c>: server code that renders nothing itself: no media work (see the README for the limits of this rule).</item>
/// <item><c>global</c>: may change any rendered page and cannot be mapped (web host, build): every screenshot, with the reason.</item>
/// </list>
/// </summary>
public sealed class FileRule
{
    public string Pattern { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? Reason { get; init; }
}
