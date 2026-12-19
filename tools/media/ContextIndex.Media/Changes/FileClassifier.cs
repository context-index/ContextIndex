// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Media.Changes;

public sealed record FileClass(string Path, string Kind, string Reason);

/// <summary>
/// Classifies a changed file by the rules of <see cref="MediaConfig.Rules"/> (first match wins; the defaults below when the configuration
/// has none). The kinds are described at <see cref="FileRule"/>. A path no rule matches is <c>global</c>: it cannot be mapped, so every
/// screenshot is treated as affected and the reason says so.
/// </summary>
public sealed class FileClassifier(MediaConfig config)
{
    public static readonly IReadOnlyList<FileRule> DefaultRules =
    [
        new() { Pattern = "tools/media/screenshots/**", Kind = "none", Reason = "screenshot registry and index (written by the tool)" },
        new() { Pattern = "tools/media/videos/**", Kind = "none", Reason = "video registry and index (written by the tool)" },
        new() { Pattern = "tools/media/dependencies/**", Kind = "none", Reason = "dependency graph (written by the tool)" },
        new() { Pattern = "tools/media/remotion/**", Kind = "video", Reason = "video project source" },
        new() { Pattern = "tools/media/**", Kind = "none", Reason = "the media tool itself" },
        new() { Pattern = "tools/showcase/templates/docs/**", Kind = "compose", Reason = "composition of the documentation images" },
        new() { Pattern = "tools/showcase/Docs/DocsComposer.cs", Kind = "compose", Reason = "composition of the documentation images" },
        new() { Pattern = "tools/showcase/Composer.cs", Kind = "compose", Reason = "composition of the documentation images" },
        new() { Pattern = "tools/showcase/Docs/DocsHighlights.cs", Kind = "none", Reason = "explainer-video highlights (not a documentation screenshot)" },
        new() { Pattern = "tools/showcase/Docs/GpuLease.cs", Kind = "none", Reason = "process coordination of the generator (renders nothing)" },
        new() { Pattern = "tools/showcase/**", Kind = "none", Reason = "README showcase generator (not part of the documentation screenshots)" },
        new() { Pattern = "src/ContextIndex.Web/Components/**", Kind = "ui", Reason = "UI component" },
        new() { Pattern = "src/ContextIndex.Web/wwwroot/**", Kind = "ui", Reason = "static UI asset (style sheet, script, font, image)" },
        new() { Pattern = "src/ContextIndex.Web/Resources/**", Kind = "ui", Reason = "UI strings" },
        new() { Pattern = "src/ContextIndex.Web/UiLanguages.cs", Kind = "ui", Reason = "UI languages" },
        new() { Pattern = "src/ContextIndex.Web/Program.cs", Kind = "global", Reason = "web host startup: may change any page, not mappable to components" },
        new() { Pattern = "src/ContextIndex.Web/ContextIndexWebHost.cs", Kind = "global", Reason = "web host configuration: may change any page, not mappable to components" },
        new() { Pattern = "src/ContextIndex.Web/ServiceHosting.cs", Kind = "global", Reason = "web host configuration: may change any page, not mappable to components" },
        new() { Pattern = "src/ContextIndex.Web/appsettings*.json", Kind = "global", Reason = "web host defaults: may change any page" },
        new() { Pattern = "src/ContextIndex.Web/*.csproj", Kind = "global", Reason = "web project build (packages, embedded files)" },
        new() { Pattern = "src/ContextIndex.Web/**/*.cs", Kind = "ui", Reason = "web type used by components (mapped by type references)" },
        new() { Pattern = "src/ContextIndex.Web/**", Kind = "none", Reason = "web project file that renders nothing" },
        new() { Pattern = "src/**", Kind = "backend", Reason = "server code outside the web UI: renders nothing itself" },
        new() { Pattern = "Directory.Packages.props", Kind = "global", Reason = "package versions (Blazor, ASP.NET Core) may change any page" },
        new() { Pattern = "Directory.Build.props", Kind = "global", Reason = "build settings of every project" },
        new() { Pattern = "global.json", Kind = "global", Reason = ".NET SDK version" },
        new() { Pattern = "tests/**", Kind = "none", Reason = "tests" },
        new() { Pattern = "docs-site/**", Kind = "none", Reason = "documentation site" },
        new() { Pattern = "docs/**", Kind = "none", Reason = "documentation" },
        new() { Pattern = "**/*.md", Kind = "none", Reason = "documentation" },
        new() { Pattern = ".github/**", Kind = "none", Reason = "CI" },
        new() { Pattern = "scripts/**", Kind = "none", Reason = "release and maintenance scripts" },
        new() { Pattern = "deploy/**", Kind = "none", Reason = "deployment" },
        new() { Pattern = "docker/**", Kind = "none", Reason = "container build" },
        new() { Pattern = "samples/**", Kind = "none", Reason = "plugin samples" },
        new() { Pattern = "examples/**", Kind = "none", Reason = "examples" },
        new() { Pattern = "contrib/**", Kind = "none", Reason = "contributor files" },
        new() { Pattern = "tools/release/**", Kind = "none", Reason = "release tool" },
        new() { Pattern = "*.yaml", Kind = "none", Reason = "compose files" },
        new() { Pattern = "start-contextindex.*", Kind = "none", Reason = "Docker start files" },
        new() { Pattern = "*.sln", Kind = "none", Reason = "solution" },
        new() { Pattern = "*.slnLaunch", Kind = "none", Reason = "solution" },
        new() { Pattern = ".gitignore", Kind = "none", Reason = "Git settings" },
        new() { Pattern = ".gitattributes", Kind = "none", Reason = "Git settings" },
        new() { Pattern = "dotnet-tools.json", Kind = "none", Reason = "local tools" },
    ];

    private readonly IReadOnlyList<(Regex Pattern, FileRule Rule)> rules =
        (config.Rules.Count > 0 ? config.Rules : DefaultRules).Select(r => (Glob(r.Pattern), r)).ToList();

    public FileClass Classify(string path)
    {
        // The capture code, its engine and the demo data of the steps (from the configuration) before the general rules.
        if (config.Capture.Compose.Any(p => Under(path, p))) return new(path, "compose", "composition of the documentation images");
        foreach (var (shot, sources) in config.Capture.ShotSources)
            if (sources.Any(v => Under(path, v))) return new(path, "ui", "configured source of screenshot " + shot);
        if (config.Capture.Engine.Contains(path)) return new(path, "engine", "capture engine (every screenshot is captured again)");
        var steps = config.Capture.StepInputs.Where(s => s.Value.Contains(path)).Select(s => s.Key).ToList();
        if (steps.Count > 0) return new(path, "scenario", "demo data and scenario of step " + string.Join(", ", steps));
        // A rule for exactly this file (no wildcard) wins over the capture-code folder.
        foreach (var (pattern, rule) in rules.Where(r => !r.Rule.Pattern.Contains('*', StringComparison.Ordinal)))
            if (pattern.IsMatch(path)) return new(path, rule.Kind, rule.Reason ?? rule.Kind);
        if (config.Capture.Code.Any(p => Under(path, p)) && path.EndsWith(".cs", StringComparison.Ordinal))
            return new(path, "capture", "capture code (mapped to the screenshots it captures)");
        foreach (var (pattern, rule) in rules)
            if (pattern.IsMatch(path)) return new(path, rule.Kind, rule.Reason ?? rule.Kind);
        return new(path, "global", "no rule maps this path: treated as able to change any page (conservative)");
    }

    private static bool Under(string path, string prefix) => Infrastructure.RepoPaths.Under(path, prefix);

    /// <summary>A glob: <c>**</c> any path, <c>*</c> any characters inside one segment; a pattern without a slash matches the file name anywhere at the root.</summary>
    public static Regex Glob(string pattern)
    {
        var builder = new System.Text.StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                var slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
                builder.Append(slash ? "(?:.*/)?" : ".*");
                i += slash ? 2 : 1;
            }
            else if (c == '*') builder.Append("[^/]*");
            else if (c == '?') builder.Append("[^/]");
            else builder.Append(Regex.Escape(c.ToString()));
        }
        return new Regex(builder.Append('$').ToString(), RegexOptions.CultureInvariant);
    }
}
