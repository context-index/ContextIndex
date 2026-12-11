// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ContextIndex.Analyzers.Manifests;

/// <summary>
/// Package manifests of the other ecosystems: npm/pnpm/yarn (<c>package.json</c>, <c>pnpm-workspace.yaml</c>), Dart/Flutter
/// (<c>pubspec.yaml</c>, <c>melos.yaml</c>), Go (<c>go.mod</c>, <c>go.work</c>), Rust (<c>Cargo.toml</c>), Maven (<c>pom.xml</c>),
/// Gradle (<c>settings.gradle(.kts)</c>, <c>build.gradle(.kts)</c>; best effort, regular expressions, nothing is executed) and
/// Python (<c>pyproject.toml</c>: PEP 621, Poetry, uv workspaces). Only names, versions, paths and member lists are read.
/// </summary>
internal static partial class PackageManifests
{
    private const int MaxItems = 2000;

    /// <summary>Name of a unit without a declared name: its directory, or the source folder for the root.</summary>
    internal static string FallbackName(string directory, string sourceName) =>
        directory.Length == 0 ? sourceName : directory[(directory.LastIndexOf('/') + 1)..];

    private static ManifestUnit Unit(ParsedManifest parsed, string ecosystem, string name, int line)
    {
        var unit = new ManifestUnit
        {
            Ecosystem = ecosystem, Name = name, ManifestPath = parsed.Path, Directory = parsed.Directory, StartLine = line, EndLine = parsed.LastLine,
            QualifiedName = parsed.Path,
        };
        parsed.Units.Add(unit);
        return unit;
    }

    private static int LastLine(string text) => Math.Max(1, text.Count(c => c == '\n') + 1);

    // ───────────────────────── npm / pnpm / yarn ─────────────────────────

    private static readonly (string Section, string? Scope)[] NpmSections =
        [("dependencies", null), ("devDependencies", "dev"), ("peerDependencies", "peer"), ("optionalDependencies", "optional")];

    private static readonly HashSet<string> NpmWebFrameworks = new(StringComparer.OrdinalIgnoreCase)
    {
        "next", "nuxt", "@angular/core", "@sveltejs/kit", "express", "fastify", "@nestjs/core", "koa", "@hapi/hapi", "@remix-run/node", "astro", "gatsby",
    };

    public static ParsedManifest PackageJson(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        ManifestValue root;
        try { root = JsonLite.Parse(text); }
        catch (FormatException ex)
        {
            parsed.Problems.Add("package.json is malformed: " + ex.Message);
            return parsed;
        }
        if (!root.IsTable) return parsed;
        var nameValue = root["name"];
        var unit = Unit(parsed, Ecosystems.Npm, nameValue?.Text is { Length: > 0 } n ? n : FallbackName(parsed.Directory, sourceName), nameValue?.Line ?? 1);
        unit.MatchName = nameValue?.Text;
        unit.QualifiedName = nameValue?.Text ?? path;
        unit.Description = root.String("description");
        if (root.String("version") is { } version) unit.Properties["version"] = version;
        if (root.String("private") is "true") unit.Properties["private"] = "true";
        var workspaces = root["workspaces"];
        var patterns = (workspaces?.Items is not null ? workspaces : workspaces?["packages"])?.Strings().ToList() ?? [];
        if (patterns.Count > 0)
        {
            unit.IsContainer = true;
            unit.ProjectType = ProjectTypes.Workspace;
            foreach (var (pattern, line) in patterns.Take(MaxItems)) AddMember(parsed, unit, pattern, line, Ecosystems.Npm);
        }
        var names = new List<string>();
        foreach (var (section, scope) in NpmSections)
        {
            foreach (var (name, line, value) in root[section]?.Entries ?? [])
            {
                if (parsed.Dependencies.Count >= MaxItems) break;
                var spec = value.Text ?? "";
                names.Add(name);
                if (spec.StartsWith("workspace:", StringComparison.Ordinal))
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Workspace = true, Scope = scope, Via = "workspace" });
                else if (spec.StartsWith("file:", StringComparison.Ordinal) || spec.StartsWith("link:", StringComparison.Ordinal) || spec.StartsWith("portal:", StringComparison.Ordinal))
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { LocalPath = spec[(spec.IndexOf(':') + 1)..], Scope = scope, Via = "path" });
                else
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Version = spec.Length == 0 ? null : spec, Scope = scope });
            }
        }
        if (!unit.IsContainer)
        {
            unit.ProjectType = root["bin"] is not null ? ProjectTypes.Console
                : names.Contains("electron", StringComparer.OrdinalIgnoreCase) ? ProjectTypes.Desktop
                : names.Any(NpmWebFrameworks.Contains) ? ProjectTypes.Web
                : names.Any(d => d is "jest" or "vitest" or "mocha" or "@playwright/test" or "cypress") && TestNameRegex().IsMatch(unit.Name) ? ProjectTypes.Test
                : ProjectTypes.Library;
        }
        var frameworks = names.Where(d => d is "react" or "vue" or "svelte" or "@angular/core" or "next" or "nuxt" or "express" or "@nestjs/core" or "electron" or "typescript").ToList();
        if (frameworks.Count > 0) unit.Properties["frameworks"] = string.Join(';', frameworks.Take(6));
        return parsed;
    }

    /// <summary><c>pnpm-workspace.yaml</c>: the workspace members of the <c>package.json</c> next to it.</summary>
    public static ParsedManifest PnpmWorkspace(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var root = YamlLite.Parse(text, out var error);
        if (error is not null) parsed.Problems.Add("pnpm-workspace.yaml is malformed: " + error);
        var unit = Unit(parsed, Ecosystems.Npm, FallbackName(parsed.Directory, sourceName), 1);
        unit.IsContainer = true;
        unit.ContainerOnly = true;
        unit.ProjectType = ProjectTypes.Workspace;
        unit.Properties["mergeIntoSibling"] = "package.json";
        foreach (var (pattern, line) in root["packages"]?.Strings().Take(MaxItems) ?? []) AddMember(parsed, unit, pattern, line, Ecosystems.Npm);
        return parsed;
    }

    private static void AddMember(ParsedManifest parsed, ManifestUnit container, string pattern, int line, string? ecosystem)
    {
        var exclude = pattern.StartsWith('!');
        parsed.Members.Add(new ManifestMember(container, exclude ? pattern[1..] : pattern, line) { BaseDirectory = parsed.Directory, Exclude = exclude, Ecosystem = ecosystem });
    }

    [GeneratedRegex(@"(?:^|[.\-_/])(?:tests?|e2e|specs?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TestNameRegex();

    // ───────────────────────── Dart / Flutter ─────────────────────────

    public static ParsedManifest Pubspec(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var root = YamlLite.Parse(text, out var error);
        if (error is not null) parsed.Problems.Add("pubspec.yaml is malformed: " + error);
        if (!root.IsTable || root.Entries!.Count == 0) return parsed;
        var nameValue = root["name"];
        var unit = Unit(parsed, Ecosystems.Dart, nameValue?.Text is { Length: > 0 } n ? n : FallbackName(parsed.Directory, sourceName), nameValue?.Line ?? 1);
        unit.MatchName = nameValue?.Text;
        unit.QualifiedName = nameValue?.Text ?? path;
        unit.Description = root.String("description");
        if (root.String("version") is { } version) unit.Properties["version"] = version;
        // Pub workspaces (Dart 3.6+): "workspace:" lists the member directories.
        if (root["workspace"]?.Strings().ToList() is { Count: > 0 } members)
        {
            unit.IsContainer = true;
            foreach (var (member, line) in members.Take(MaxItems)) AddMember(parsed, unit, member, line, Ecosystems.Dart);
        }
        var flutter = false;
        foreach (var (section, scope) in new[] { ("dependencies", (string?)null), ("dev_dependencies", "dev") })
        {
            foreach (var (name, line, value) in root[section]?.Entries ?? [])
            {
                if (parsed.Dependencies.Count >= MaxItems) break;
                if (value.IsTable && value["sdk"] is not null)
                {
                    if (name == "flutter") flutter = true;
                    continue;
                }
                if (value.IsTable && value.String("path") is { } local)
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { LocalPath = local, Scope = scope, Via = "path" });
                else if (value.IsTable && value["git"] is not null)
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Version = "git", Scope = scope });
                else
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Version = value.IsTable ? value.String("version") : value.Text, Scope = scope });
            }
        }
        if (flutter) unit.Properties["frameworks"] = "flutter";
        unit.ProjectType = unit.IsContainer ? ProjectTypes.Workspace
            : root["executables"] is not null ? ProjectTypes.Console
            : flutter && root.String("publish_to") == "none" ? ProjectTypes.App
            : ProjectTypes.Library;
        return parsed;
    }

    /// <summary><c>melos.yaml</c>: the packages of a Melos monorepo (the root <c>pubspec.yaml</c> next to it is the workspace).</summary>
    public static ParsedManifest Melos(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var root = YamlLite.Parse(text, out var error);
        if (error is not null) parsed.Problems.Add("melos.yaml is malformed: " + error);
        var unit = Unit(parsed, Ecosystems.Dart, root.String("name") is { Length: > 0 } n ? n : FallbackName(parsed.Directory, sourceName), root["name"]?.Line ?? 1);
        unit.IsContainer = true;
        unit.ContainerOnly = true;
        unit.ProjectType = ProjectTypes.Workspace;
        unit.Properties["mergeIntoSibling"] = "pubspec.yaml";
        unit.Properties["tool"] = "melos";
        foreach (var (pattern, line) in root["packages"]?.Strings().Take(MaxItems) ?? []) AddMember(parsed, unit, pattern, line, Ecosystems.Dart);
        foreach (var (pattern, line) in root["ignore"]?.Strings().Take(MaxItems) ?? [])
            parsed.Members.Add(new ManifestMember(unit, pattern, line) { BaseDirectory = parsed.Directory, Exclude = true, Ecosystem = Ecosystems.Dart });
        return parsed;
    }

    // ───────────────────────── Go ─────────────────────────

    [GeneratedRegex(@"^\s*(?<directive>module|go|require|replace|use|toolchain|exclude|retract)\b\s*(?<rest>.*)$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GoDirective();

    public static ParsedManifest GoMod(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var work = ManifestPaths.FileName(path).Equals("go.work", StringComparison.OrdinalIgnoreCase);
        ManifestUnit? unit = null;
        if (work)
        {
            unit = Unit(parsed, Ecosystems.Go, FallbackName(parsed.Directory, sourceName), 1);
            unit.IsContainer = true;
            unit.ContainerOnly = true;
            unit.ProjectType = ProjectTypes.Workspace;
            unit.Properties["tool"] = "go.work";
        }
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        string? block = null;
        var requires = new List<(string Module, string? Version, int Line, bool Indirect)>();
        var replaces = new Dictionary<string, string>(StringComparer.Ordinal);
        string? goVersion = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var comment = raw.IndexOf("//", StringComparison.Ordinal);
            var indirect = comment >= 0 && raw[comment..].Contains("indirect", StringComparison.Ordinal);
            var line = (comment >= 0 ? raw[..comment] : raw).Trim();
            if (line.Length == 0) continue;
            string directive, rest;
            if (block is not null)
            {
                if (line == ")") { block = null; continue; }
                directive = block;
                rest = line;
            }
            else
            {
                var match = GoDirective().Match(line);
                if (!match.Success) continue;
                directive = match.Groups["directive"].Value;
                rest = match.Groups["rest"].Value.Trim();
                if (rest == "(") { block = directive; continue; }
            }
            var parts = rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            switch (directive)
            {
                case "module" when !work && parts.Length > 0:
                    var module = parts[0].Trim('"');
                    unit = Unit(parsed, Ecosystems.Go, module, i + 1);
                    unit.MatchName = module;
                    unit.QualifiedName = module;
                    unit.ProjectType = ProjectTypes.Library;
                    break;
                case "go" when parts.Length > 0:
                    goVersion = parts[0];
                    break;
                case "require" when parts.Length > 0 && requires.Count < MaxItems:
                    requires.Add((parts[0].Trim('"'), parts.Length > 1 ? parts[1] : null, i + 1, indirect));
                    break;
                case "replace":
                {
                    var arrow = Array.IndexOf(parts, "=>");
                    if (arrow > 0 && arrow + 1 < parts.Length && (parts[arrow + 1].StartsWith('.') || parts[arrow + 1].StartsWith('/')))
                        replaces[parts[0].Trim('"')] = parts[arrow + 1];
                    break;
                }
                case "use" when work && parts.Length > 0 && unit is not null:
                    parsed.Members.Add(new ManifestMember(unit, parts[0].Trim('"'), i + 1) { BaseDirectory = parsed.Directory, Ecosystem = Ecosystems.Go });
                    break;
            }
        }
        if (unit is null) return parsed;
        if (goVersion is not null) unit.Properties["frameworks"] = "go" + goVersion;
        if (!work)
            foreach (var (module, version, line, indirect) in requires)
                parsed.Dependencies.Add(new ManifestDependency(unit, module, line)
                {
                    Version = version, Scope = indirect ? "indirect" : null, LocalPath = replaces.GetValueOrDefault(module), Via = replaces.ContainsKey(module) ? "replace" : "name",
                });
        return parsed;
    }

    // ───────────────────────── Rust ─────────────────────────

    public static ParsedManifest Cargo(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var root = TomlLite.Parse(text, out var error);
        if (error is not null) parsed.Problems.Add("Cargo.toml is malformed: " + error);
        var package = root["package"];
        var workspace = root["workspace"];
        if (package is null && workspace is null) return parsed;
        var nameValue = package?["name"];
        var unit = Unit(parsed, Ecosystems.Rust, nameValue?.Text is { Length: > 0 } n ? n : FallbackName(parsed.Directory, sourceName), nameValue?.Line ?? workspace?.Line ?? 1);
        unit.MatchName = nameValue?.Text;
        unit.QualifiedName = nameValue?.Text ?? path;
        unit.Description = package?.String("description");
        if (package?.String("version") is { } version) unit.Properties["version"] = version;
        if (package?.String("edition") is { } edition) unit.Properties["frameworks"] = "rust" + edition;
        if (workspace is not null)
        {
            unit.IsContainer = true;
            unit.ContainerOnly = package is null;
            foreach (var (member, line) in workspace["members"]?.Strings().Take(MaxItems) ?? []) AddMember(parsed, unit, member, line, Ecosystems.Rust);
            foreach (var (member, line) in workspace["exclude"]?.Strings().Take(MaxItems) ?? [])
                parsed.Members.Add(new ManifestMember(unit, member, line) { BaseDirectory = parsed.Directory, Exclude = true, Ecosystem = Ecosystems.Rust });
        }
        var names = new List<string>();
        void Section(ManifestValue? table, string? scope)
        {
            foreach (var (alias, line, value) in table?.Entries ?? [])
            {
                if (parsed.Dependencies.Count >= MaxItems) return;
                var name = value.IsTable && value.String("package") is { Length: > 0 } real ? real : alias;
                names.Add(name);
                if (value.IsTable && value.String("path") is { } local)
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { LocalPath = local, Scope = scope, Via = "path" });
                else if (value.IsTable && value.String("workspace") == "true")
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Workspace = true, Scope = scope, Via = "workspace" });
                else
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line) { Version = value.IsTable ? value.String("version") ?? (value["git"] is not null ? "git" : null) : value.Text, Scope = scope });
            }
        }
        if (package is not null)
        {
            Section(root["dependencies"], null);
            Section(root["dev-dependencies"], "dev");
            Section(root["build-dependencies"], "build");
            foreach (var (_, _, target) in root["target"]?.Entries ?? [])
            {
                Section(target["dependencies"], null);
                Section(target["dev-dependencies"], "dev");
            }
        }
        unit.ProjectType = package is null ? ProjectTypes.Workspace
            : root["bin"] is not null ? ProjectTypes.Console
            : names.Any(d => d is "axum" or "actix-web" or "rocket" or "warp" or "poem" or "tide") ? ProjectTypes.Web
            : unit.IsContainer ? ProjectTypes.Workspace
            : ProjectTypes.Library;
        return parsed;
    }

    // ───────────────────────── Maven ─────────────────────────

    public static ParsedManifest Pom(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var document = DotNetManifests.LoadXml(text, parsed);
        if (document?.Root is not { } project) return parsed;
        XElement? Element(XElement parent, string name) => parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);
        string? Text(XElement parent, string name) => Element(parent, name)?.Value.Trim();
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Element(project, "properties") is { } props)
            foreach (var property in props.Elements()) properties[property.Name.LocalName] = property.Value.Trim();
        var parent = Element(project, "parent");
        var groupId = Text(project, "groupId") ?? (parent is null ? null : Text(parent, "groupId"));
        var artifactValue = Element(project, "artifactId");
        var artifactId = artifactValue?.Value.Trim();
        var version = Text(project, "version") ?? (parent is null ? null : Text(parent, "version"));
        if (groupId is not null) properties["project.groupId"] = groupId;
        if (version is not null) properties["project.version"] = version;
        string? Resolve(string? value) => value is null ? null : Regex.Replace(value, @"\$\{([^}]+)\}", m => properties.GetValueOrDefault(m.Groups[1].Value) ?? m.Value, RegexOptions.None, TimeSpan.FromSeconds(1));
        var unit = Unit(parsed, Ecosystems.Maven, artifactId is { Length: > 0 } ? artifactId : FallbackName(parsed.Directory, sourceName), artifactValue is null ? 1 : DotNetManifests.Line(artifactValue));
        unit.MatchName = artifactId;
        unit.QualifiedName = groupId is null ? artifactId ?? path : groupId + ":" + artifactId;
        unit.Description = Text(project, "description") ?? Text(project, "name");
        if (Resolve(version) is { } resolvedVersion) unit.Properties["version"] = resolvedVersion;
        if (groupId is not null) unit.Properties["groupId"] = groupId;
        var packaging = Text(project, "packaging") ?? "jar";
        unit.Properties["packaging"] = packaging;
        if ((properties.GetValueOrDefault("maven.compiler.release") ?? properties.GetValueOrDefault("java.version") ?? properties.GetValueOrDefault("maven.compiler.target")) is { } java)
            unit.Properties["frameworks"] = "java" + java;
        if (Element(project, "modules") is { } modules)
        {
            unit.IsContainer = true;
            foreach (var module in modules.Elements().Where(e => e.Name.LocalName == "module").Take(MaxItems))
                parsed.Members.Add(new ManifestMember(unit, module.Value.Trim(), DotNetManifests.Line(module)) { BaseDirectory = parsed.Directory, Ecosystem = Ecosystems.Maven });
        }
        var names = new List<string>();
        if (Element(project, "dependencies") is { } dependencies)
        {
            foreach (var dependency in dependencies.Elements().Where(e => e.Name.LocalName == "dependency").Take(MaxItems))
            {
                var artifact = Resolve(Text(dependency, "artifactId"));
                if (string.IsNullOrEmpty(artifact)) continue;
                var group = Resolve(Text(dependency, "groupId"));
                names.Add(artifact);
                parsed.Dependencies.Add(new ManifestDependency(unit, artifact, DotNetManifests.Line(dependency))
                {
                    Version = Resolve(Text(dependency, "version")), Scope = Text(dependency, "scope") is { } scope && scope != "compile" ? scope : null,
                    Via = group ?? "",
                });
            }
        }
        unit.ProjectType = unit.IsContainer && packaging == "pom" ? ProjectTypes.Workspace
            : packaging == "war" || names.Any(n => n is "spring-boot-starter-web" or "spring-boot-starter-webflux" or "quarkus-resteasy" or "quarkus-rest") ? ProjectTypes.Web
            : ProjectTypes.Library;
        return parsed;
    }

    /// <summary>Maven coordinates of a dependency (the <see cref="ManifestDependency.Via"/> of a Maven dependency holds its groupId).</summary>
    internal static string MavenCoordinates(ManifestDependency dependency) =>
        dependency.Via.Length > 0 ? dependency.Via + ":" + dependency.Name : dependency.Name;

    // ───────────────────────── Gradle ─────────────────────────

    public static bool IsGradleSettings(string path) => ManifestPaths.FileName(path) is "settings.gradle" or "settings.gradle.kts";

    public static bool IsGradleBuild(string path) => ManifestPaths.FileName(path) is "build.gradle" or "build.gradle.kts";

    [GeneratedRegex(@"rootProject\.name\s*=\s*['""](?<name>[^'""]+)['""]", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleRootName();

    [GeneratedRegex(@"^\s*include(?:Build)?\b\s*\(?(?<args>.*)$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleInclude();

    [GeneratedRegex(@"['""](?<value>[^'""]+)['""]", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"project\(\s*['""](?<path>:[^'""]+)['""]\s*\)\s*\.projectDir\s*=\s*(?:new\s+File\s*\(\s*(?:rootDir|settingsDir)\s*,\s*|file\s*\(\s*)['""](?<dir>[^'""]+)['""]", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleProjectDir();

    /// <summary>A settings file: the root project (the workspace) and one unit per included project, at the include line.</summary>
    public static ParsedManifest GradleSettings(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var code = StripComments(text);
        var lines = code.Split('\n');
        var rootName = GradleRootName().Match(code) is { Success: true } named ? named.Groups["name"].Value : FallbackName(parsed.Directory, sourceName);
        var root = Unit(parsed, Ecosystems.Gradle, rootName, 1);
        root.IsContainer = true;
        root.ProjectType = ProjectTypes.Workspace;
        root.MatchName = ":";
        root.QualifiedName = rootName;
        var directories = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in GradleProjectDir().Matches(code)) directories[match.Groups["path"].Value] = match.Groups["dir"].Value;
        for (var i = 0; i < lines.Length && parsed.Units.Count < MaxItems; i++)
        {
            var include = GradleInclude().Match(lines[i]);
            if (!include.Success || lines[i].TrimStart().StartsWith("includeBuild", StringComparison.Ordinal)) continue;
            foreach (Match value in Quoted().Matches(include.Groups["args"].Value))
            {
                var gradlePath = value.Groups["value"].Value.StartsWith(':') ? value.Groups["value"].Value : ":" + value.Groups["value"].Value;
                var relative = directories.TryGetValue(gradlePath, out var custom) ? custom : gradlePath.TrimStart(':').Replace(':', '/');
                var directory = ManifestPaths.Combine(parsed.Directory, relative) ?? relative;
                var unit = new ManifestUnit
                {
                    Ecosystem = Ecosystems.Gradle, Name = gradlePath[(gradlePath.LastIndexOf(':') + 1)..], ManifestPath = path, Directory = directory,
                    StartLine = i + 1, EndLine = i + 1, MatchName = gradlePath, QualifiedName = gradlePath,
                };
                parsed.Units.Add(unit);
                parsed.Members.Add(new ManifestMember(root, directory, i + 1) { Ecosystem = Ecosystems.Gradle });
            }
        }
        return parsed;
    }

    [GeneratedRegex(@"\b(?<conf>\w+)\s*\(?\s*(?:platform\s*\(\s*)?project\s*\(\s*(?:path\s*[:=]\s*)?['""](?<path>:[^'""]*)['""]", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleProjectDependency();

    [GeneratedRegex(@"\b(?<conf>\w+)\s*\(\s*projects\.(?<accessor>[\w.]+)\s*\)", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleTypeSafeDependency();

    [GeneratedRegex(@"\b(?<conf>implementation|api|compileOnly|runtimeOnly|testImplementation|testRuntimeOnly|testCompileOnly|androidTestImplementation|debugImplementation|releaseImplementation|kapt|ksp|annotationProcessor|compile|testCompile)\s*\(?\s*['""](?<group>[\w.\-]+):(?<artifact>[\w.\-]+)(?::(?<version>[^'""@:]+))?[^'""]*['""]", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex GradleExternalDependency();

    [GeneratedRegex(@"(?:\bid\s*\(?\s*['""](?<id>[\w.\-]+)['""]|\bapply\s+plugin\s*:\s*['""](?<id>[\w.\-]+)['""]|^\s*(?<id>application|java-library|`java-library`|java)\s*$|\bkotlin\s*\(\s*['""](?<kotlin>[\w.\-]+)['""])", RegexOptions.ExplicitCapture | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex GradlePlugin();

    /// <summary>What a build script declares (merged into the unit of its directory by the corpus analyzer).</summary>
    internal sealed record GradleBuild(string Path, List<string> Plugins, List<(string Configuration, string ProjectPath, int Line)> ProjectDependencies,
        List<(string Configuration, string Group, string Artifact, string? Version, int Line)> External, int LastLine);

    public static GradleBuild GradleBuildScript(string path, string text)
    {
        var code = StripComments(text);
        var index = new Core.Text.LineIndex(code);
        var plugins = GradlePlugin().Matches(code).Select(m => m.Groups["id"].Success ? m.Groups["id"].Value.Trim('`') : "kotlin-" + m.Groups["kotlin"].Value).Distinct(StringComparer.Ordinal).ToList();
        var projects = GradleProjectDependency().Matches(code).Take(MaxItems).Select(m => (m.Groups["conf"].Value, m.Groups["path"].Value, index.LineOf(m.Index))).ToList();
        projects.AddRange(GradleTypeSafeDependency().Matches(code).Take(MaxItems).Select(m => (m.Groups["conf"].Value, "projects." + m.Groups["accessor"].Value, index.LineOf(m.Index))));
        var external = GradleExternalDependency().Matches(code).Take(MaxItems)
            .Select(m => (m.Groups["conf"].Value, m.Groups["group"].Value, m.Groups["artifact"].Value, m.Groups["version"].Success ? m.Groups["version"].Value : null, index.LineOf(m.Index))).ToList();
        return new GradleBuild(path, plugins, projects, external, LastLine(text));
    }

    /// <summary>The project type a build script's plugins indicate.</summary>
    internal static string GradleType(IReadOnlyList<string> plugins, IEnumerable<string> artifacts)
    {
        if (plugins.Any(p => p is "com.android.application")) return ProjectTypes.App;
        if (artifacts.Any(a => a is "spring-boot-starter-web" or "spring-boot-starter-webflux" or "ktor-server-core" or "ktor-server-netty")) return ProjectTypes.Web;
        if (plugins.Any(p => p is "org.springframework.boot")) return ProjectTypes.App;
        if (plugins.Any(p => p is "application")) return ProjectTypes.Console;
        return ProjectTypes.Library;
    }

    /// <summary>Removes <c>//</c> and <c>/* */</c> comments outside string literals; line breaks are kept (line numbers stay valid).</summary>
    private static string StripComments(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        char? quote = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is not null)
            {
                result.Append(c);
                if (c == '\\' && i + 1 < text.Length) { result.Append(text[++i]); continue; }
                if (c == quote || c == '\n') quote = null;
                continue;
            }
            if (c is '"' or '\'') { quote = c; result.Append(c); continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                if (i < text.Length) result.Append('\n');
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i < text.Length && !(text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')) { if (text[i] == '\n') result.Append('\n'); i++; }
                i++;
                continue;
            }
            result.Append(c);
        }
        return result.ToString();
    }

    // ───────────────────────── Python ─────────────────────────

    [GeneratedRegex(@"^\s*(?<name>[A-Za-z0-9][A-Za-z0-9._\-]*)\s*(?:\[[^\]]*\])?\s*(?<spec>[^;]*)", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex Pep508();

    /// <summary>PEP 503 normalized name (<c>Shop_Core</c> → <c>shop-core</c>).</summary>
    internal static string PythonName(string name) => Regex.Replace(name.Trim().ToLowerInvariant(), @"[-_.]+", "-", RegexOptions.None, TimeSpan.FromSeconds(1));

    public static ParsedManifest PyProject(string path, string text, string sourceName)
    {
        var parsed = new ParsedManifest(path) { LastLine = LastLine(text) };
        var root = TomlLite.Parse(text, out var error);
        if (error is not null) parsed.Problems.Add("pyproject.toml is malformed: " + error);
        var project = root["project"];
        var poetry = root.Get("tool", "poetry");
        var workspace = root.Get("tool", "uv", "workspace");
        var nameValue = project?["name"] ?? poetry?["name"];
        if (nameValue is null && workspace is null) return parsed;
        var name = nameValue?.Text is { Length: > 0 } n ? n : FallbackName(parsed.Directory, sourceName);
        var unit = Unit(parsed, Ecosystems.Python, name, nameValue?.Line ?? workspace?.Line ?? 1);
        unit.MatchName = nameValue?.Text is { } declared ? PythonName(declared) : null;
        unit.QualifiedName = nameValue?.Text ?? path;
        unit.Description = project?.String("description") ?? poetry?.String("description");
        if ((project?.String("version") ?? poetry?.String("version")) is { } version) unit.Properties["version"] = version;
        if (project?.String("requires-python") is { } python) unit.Properties["frameworks"] = "python" + python;
        if (workspace is not null)
        {
            unit.IsContainer = true;
            unit.ContainerOnly = nameValue is null;
            foreach (var (member, line) in workspace["members"]?.Strings().Take(MaxItems) ?? []) AddMember(parsed, unit, member, line, Ecosystems.Python);
            foreach (var (member, line) in workspace["exclude"]?.Strings().Take(MaxItems) ?? [])
                parsed.Members.Add(new ManifestMember(unit, member, line) { BaseDirectory = parsed.Directory, Exclude = true, Ecosystem = Ecosystems.Python });
        }
        var sources = root.Get("tool", "uv", "sources");
        var names = new List<string>();
        void Requirement(string requirement, int line, string? scope)
        {
            if (parsed.Dependencies.Count >= MaxItems) return;
            var match = Pep508().Match(requirement);
            if (!match.Success) return;
            var dependency = match.Groups["name"].Value;
            names.Add(PythonName(dependency));
            var source = sources?[dependency] ?? sources?[PythonName(dependency)];
            var spec = match.Groups["spec"].Value.Trim();
            if (source?.String("path") is { } local)
                parsed.Dependencies.Add(new ManifestDependency(unit, PythonName(dependency), line) { LocalPath = local, Scope = scope, Via = "path" });
            else
                parsed.Dependencies.Add(new ManifestDependency(unit, PythonName(dependency), line)
                { Version = spec.Length == 0 ? null : spec, Scope = scope, Workspace = source?.String("workspace") == "true", Via = source?.String("workspace") == "true" ? "workspace" : "name" });
        }
        foreach (var (requirement, line) in project?["dependencies"]?.Strings() ?? []) Requirement(requirement, line, null);
        foreach (var (group, _, list) in project?["optional-dependencies"]?.Entries ?? [])
            foreach (var (requirement, line) in list.Strings()) Requirement(requirement, line, "optional:" + group);
        foreach (var (group, _, list) in root["dependency-groups"]?.Entries ?? [])
            foreach (var (requirement, line) in list.Strings()) Requirement(requirement, line, group);
        void PoetrySection(ManifestValue? table, string? scope)
        {
            foreach (var (dependency, line, value) in table?.Entries ?? [])
            {
                if (dependency.Equals("python", StringComparison.OrdinalIgnoreCase) || parsed.Dependencies.Count >= MaxItems) continue;
                names.Add(PythonName(dependency));
                if (value.IsTable && value.String("path") is { } local)
                    parsed.Dependencies.Add(new ManifestDependency(unit, PythonName(dependency), line) { LocalPath = local, Scope = scope, Via = "path" });
                else
                    parsed.Dependencies.Add(new ManifestDependency(unit, PythonName(dependency), line) { Version = value.IsTable ? value.String("version") : value.Text, Scope = scope });
            }
        }
        PoetrySection(poetry?["dependencies"], null);
        PoetrySection(poetry?["dev-dependencies"], "dev");
        foreach (var (group, _, table) in poetry?["group"]?.Entries ?? []) PoetrySection(table["dependencies"], group);
        unit.ProjectType = unit.ContainerOnly ? ProjectTypes.Workspace
            : names.Any(d => d is "fastapi" or "django" or "flask" or "starlette" or "aiohttp" or "sanic" or "litestar") ? ProjectTypes.Web
            : project?["scripts"] is not null || poetry?["scripts"] is not null ? ProjectTypes.Console
            : unit.IsContainer ? ProjectTypes.Workspace
            : ProjectTypes.Library;
        return parsed;
    }
}
