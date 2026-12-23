// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Media.Screenshots;

/// <summary>
/// <c>tools/media/screenshots/screenshots.registry.json</c>: the single source of truth about every documentation screenshot: what it
/// shows, how it is captured, what it depends on, and every published variant with its checksum, the dependency fingerprint it was
/// generated from, the commit and date, and its validity. Maintained by the media tool (<c>scan</c>, <c>regenerate</c>, <c>baseline</c>,
/// <c>ingest</c>); <c>SCREENSHOT_INDEX.md</c> is generated from it.
/// </summary>
public sealed class ScreenshotRegistry
{
    public int Schema { get; set; } = 1;
    public string About { get; set; } =
        "Generated and maintained by tools/media (dotnet run --project tools/media/ContextIndex.Media -- scan|status|regenerate). Do not edit variants by hand; see tools/media/README.md.";
    public List<LanguageInfo> Languages { get; set; } = [];
    /// <summary>Every theme a variant may have (the light theme, and the dark theme of the Dark Mode plugin's page).</summary>
    public List<string> Themes { get; set; } = [];
    /// <summary>The themes of a screenshot without a list of its own (<see cref="ShotEntry.Themes"/>); null: every theme of <see cref="Themes"/>.</summary>
    public List<string>? DefaultThemes { get; set; }
    public StorageInfo Storage { get; set; } = new();
    public CaptureSettings Capture { get; set; } = new();
    /// <summary>The commit whose sources the fingerprints were last computed from (<c>scan</c>).</summary>
    public string? ScannedAt { get; set; }
    public List<ShotEntry> Shots { get; set; } = [];

    public ShotEntry? Find(string id) => Shots.FirstOrDefault(s => s.Id == id);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static ScreenshotRegistry Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<ScreenshotRegistry>(File.ReadAllText(path), Json) ?? new() : new();

    public static ScreenshotRegistry Parse(string json) => JsonSerializer.Deserialize<ScreenshotRegistry>(json, Json) ?? new();

    public string ToJson()
    {
        Shots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return Infrastructure.JsonFormat.Write(JsonSerializer.SerializeToNode(this, Json));
    }

    /// <summary>Atomic and flushed: an interrupted run, a crash or a blue screen never leaves a half-written registry.</summary>
    public void Save(string path) => Infrastructure.AtomicFile.WriteAllText(path, ToJson());
}

public sealed class LanguageInfo
{
    public string Code { get; set; } = "";
    public string Direction { get; set; } = "ltr";
}

public sealed class StorageInfo
{
    public string Repository { get; set; } = "";
    public string Branch { get; set; } = "";
    public string Pattern { get; set; } = "";
    public string Metadata { get; set; } = "";
    public string Policy { get; set; } =
        "Images are binaries and live in the images repository only (this branch is the generator's working set, one commit per language; a tag is a published set); sources, registries and the site metadata are on main of the product's repository.";
}

/// <summary>The fixed capture settings that make the screenshots reproducible.</summary>
public sealed class CaptureSettings
{
    public string Browser { get; set; } = "";
    public string Viewport { get; set; } = "";
    public double DeviceScaleFactor { get; set; }
    public string TimeZone { get; set; } = "";
    public string Motion { get; set; } = "";
    public string Fonts { get; set; } = "";
    public string Data { get; set; } = "";
    public string Format { get; set; } = "";
}

public sealed class ShotEntry
{
    /// <summary>Stable identifier <c>&lt;area&gt;/&lt;name&gt;</c> (also the site's screenshot name and the image file stem).</summary>
    public string Id { get; set; } = "";
    public string Area { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary><c>page</c> (the whole window from the top) or <c>detail</c> (one component, cropped exactly).</summary>
    public string Kind { get; set; } = "";
    /// <summary>The address the capture shows (page view) or was taken on (detail view).</summary>
    public string? Route { get; set; }
    /// <summary>The capture selector of a detail view, or the address of a page view.</summary>
    public string Target { get; set; } = "";
    /// <summary><c>testid</c>, <c>id</c>, <c>class</c>, <c>route</c> or <c>unresolved</c>: how the target was mapped to components.</summary>
    public string SelectorKind { get; set; } = "";
    public string Step { get; set; } = "";
    public CaptureRef Capture { get; set; } = new();
    /// <summary>The UI state shown (from the capture code's comment).</summary>
    public string? State { get; set; }
    /// <summary>The demo data the capture needs.</summary>
    public string? DemoData { get; set; }
    public List<string> Marks { get; set; } = [];
    public ComponentDeps Components { get; set; } = new();
    /// <summary>The stable catalog ids (<c>data-ui-id</c>) in the picture: the features the screenshot shows.</summary>
    public List<string> UiIds { get; set; } = [];
    public DependencySummary Dependencies { get; set; } = new();
    public Evidence? Evidence { get; set; }
    /// <summary>Documentation pages that show the screenshot.</summary>
    public List<string> Docs { get; set; } = [];
    /// <summary>Video compositions that use the screenshot (from the video registry).</summary>
    public List<string> Videos { get; set; } = [];
    public string Command { get; set; } = "";
    /// <summary>The variants this screenshot needs (null: every language of the registry; its default themes).</summary>
    public List<string>? Languages { get; set; }
    public List<string>? Themes { get; set; }
    public SortedDictionary<string, VariantEntry> Variants { get; set; } = new(StringComparer.Ordinal);
}

public sealed class CaptureRef
{
    public string File { get; set; } = "";
    public int Line { get; set; }
    public string Method { get; set; } = "";
    public bool Dynamic { get; set; }
}

public sealed class ComponentDeps
{
    /// <summary>The components the capture target resolves to (the element shown, or the page component).</summary>
    public List<string> Primary { get; set; } = [];
    /// <summary>The layout of a page view (its top bar, sidebar and menus are in the picture).</summary>
    public string? Layout { get; set; }
    /// <summary>Every component in the picture: the primary ones, their children and the layout's, transitively (shared components included).</summary>
    public List<string> All { get; set; } = [];
    /// <summary>The source files of the primary components.</summary>
    public List<string> Sources { get; set; } = [];
}

/// <summary>Sizes of the dependency sets the fingerprints are computed from (the sets themselves: <c>media deps &lt;id&gt;</c>).</summary>
public sealed class DependencySummary
{
    public int Components { get; set; }
    public int TypeFiles { get; set; }
    public int ResourceKeys { get; set; }
    public int StyleRules { get; set; }
    public int DesignTokens { get; set; }
    public int ScriptBlocks { get; set; }
    public List<string> Fonts { get; set; } = [];
    public List<string> Assets { get; set; } = [];
    /// <summary><c>static</c> (source analysis) or <c>runtime</c> (also the elements and texts recorded during the last capture).</summary>
    public string Evidence { get; set; } = "static";
}

/// <summary>What the last capture recorded inside the picture: test ids, classes, data attributes and the resource keys of the texts.</summary>
public sealed class Evidence
{
    public string CapturedAt { get; set; } = "";
    public List<string> Variants { get; set; } = [];
    public List<string> TestIds { get; set; } = [];
    public List<string> UiIds { get; set; } = [];
    public List<string> Classes { get; set; } = [];
    public List<string> DataAttributes { get; set; } = [];
    public List<string> Keys { get; set; } = [];
}

public sealed class VariantEntry
{
    public string File { get; set; } = "";
    public string Direction { get; set; } = "ltr";
    public string? Sha256 { get; set; }
    public long? Bytes { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    /// <summary>The dependency fingerprint the image was generated from: <c>code.style.text.data.capture.compose</c> (short hashes).</summary>
    public string? Fingerprint { get; set; }
    public string? Generated { get; set; }
    public string? Commit { get; set; }
    /// <summary><c>valid</c>, <c>outdated</c>, <c>missing</c>, <c>failed</c>.</summary>
    public string Status { get; set; } = "missing";
    /// <summary>Why the variant is outdated (the changed fingerprint parts) or why its last generation failed.</summary>
    public string? Reason { get; set; }
    /// <summary>Another variant of this screenshot whose image is byte-identical (a candidate for a language-independent asset).</summary>
    public string? SameAs { get; set; }
    /// <summary>How the published image was captured (<see cref="RenderModes"/>); null: software.</summary>
    public string? Renderer { get; set; }
}

public static class Statuses
{
    public const string Valid = "valid";
    public const string Outdated = "outdated";
    public const string Missing = "missing";
    public const string Failed = "failed";
}
