// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ContextIndex.Analyzers.Manifests;

/// <summary>
/// .NET build manifests: solutions (<c>.sln</c> text format, <c>.slnx</c> XML) with their solution folders, MSBuild projects
/// (<c>.csproj</c>, <c>.fsproj</c>, <c>.vbproj</c>) with SDK, properties, <c>ProjectReference</c> and <c>PackageReference</c> items,
/// and the inherited <c>Directory.Build.props</c> (properties, package references) and <c>Directory.Packages.props</c> (central
/// package versions). Nothing is built or evaluated: conditions are ignored (an unconditional value wins) and only simple
/// <c>$(Property)</c> references are substituted.
/// </summary>
internal static partial class DotNetManifests
{
    private const string SolutionFolderType = "2150E333-8FDC-42A3-9474-1A3956D46DE8";
    private const int MaxItems = 2000;

    public static bool IsSolution(string path) =>
        path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase);

    public static bool IsProject(string path) =>
        path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase);

    public static bool IsDirectoryProps(string path) =>
        ManifestPaths.FileName(path) is var name && (name.Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase)
                                                    || name.Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase));

    // ───────────────────────── solutions ─────────────────────────

    [GeneratedRegex(@"^\s*Project\(""\{(?<type>[^}]+)\}""\)\s*=\s*""(?<name>[^""]*)""\s*,\s*""(?<path>[^""]*)""\s*,\s*""\{(?<id>[^}]+)\}""", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex SlnProject();

    [GeneratedRegex(@"^\s*\{(?<child>[^}]+)\}\s*=\s*\{(?<parent>[^}]+)\}", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex SlnNesting();

    public static ParsedManifest ParseSolution(string path, string text)
    {
        var parsed = new ParsedManifest(path);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        parsed.LastLine = Math.Max(1, lines.Length);
        var stem = Stem(path);
        var solution = new ManifestUnit
        {
            Ecosystem = Ecosystems.DotNet, Name = stem, ManifestPath = path, Directory = parsed.Directory, ProjectType = ProjectTypes.Solution,
            IsContainer = true, ContainerOnly = true, QualifiedName = path, EndLine = parsed.LastLine,
        };
        solution.Properties["format"] = path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ? "slnx" : "sln";
        parsed.Units.Add(solution);
        if (path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)) ParseSlnx(parsed, solution, text);
        else ParseSln(parsed, solution, lines);
        return parsed;
    }

    private static void ParseSln(ParsedManifest parsed, ManifestUnit solution, string[] lines)
    {
        var entries = new List<(string Id, string Name, string Path, bool Folder, int Line)>();
        var parents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var inNesting = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (SlnProject().Match(line) is { Success: true } project)
            {
                if (entries.Count >= MaxItems) continue;
                var folder = string.Equals(project.Groups["type"].Value, SolutionFolderType, StringComparison.OrdinalIgnoreCase);
                entries.Add((project.Groups["id"].Value, project.Groups["name"].Value, project.Groups["path"].Value, folder, i + 1));
                continue;
            }
            var trimmed = line.Trim();
            if (trimmed.StartsWith("GlobalSection(NestedProjects)", StringComparison.OrdinalIgnoreCase)) { inNesting = true; continue; }
            if (inNesting && trimmed.StartsWith("EndGlobalSection", StringComparison.OrdinalIgnoreCase)) { inNesting = false; continue; }
            if (inNesting && SlnNesting().Match(line) is { Success: true } nesting) parents[nesting.Groups["child"].Value] = nesting.Groups["parent"].Value;
        }
        var folders = entries.Where(e => e.Folder).ToDictionary(e => e.Id, e => e.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries.Where(e => !e.Folder && IsProject(e.Path)))
        {
            parsed.Members.Add(new ManifestMember(solution, entry.Path.Replace('\\', '/'), entry.Line)
            {
                BaseDirectory = parsed.Directory, IsFile = true, Folder = FolderPath(entry.Id), Ecosystem = Ecosystems.DotNet,
            });
        }
        solution.Properties["solutionFolders"] = folders.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string? FolderPath(string id)
        {
            var path = new List<string>();
            var current = id;
            for (var depth = 0; depth < 32 && parents.TryGetValue(current, out var parent); depth++)
            {
                if (!folders.TryGetValue(parent, out var name)) break;
                path.Insert(0, name);
                current = parent;
            }
            return path.Count == 0 ? null : string.Join('/', path);
        }
    }

    private static void ParseSlnx(ParsedManifest parsed, ManifestUnit solution, string text)
    {
        var document = LoadXml(text, parsed);
        if (document?.Root is null)
        {
            // Tolerant: project paths of a malformed file.
            foreach (Match match in Regex.Matches(text, @"<Project\s+[^>]*Path\s*=\s*""(?<path>[^""]+)""", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)))
                parsed.Members.Add(new ManifestMember(solution, match.Groups["path"].Value.Replace('\\', '/'), LineOf(text, match.Index))
                { BaseDirectory = parsed.Directory, IsFile = true, Ecosystem = Ecosystems.DotNet });
            return;
        }
        var folders = 0;
        foreach (var element in document.Root.Descendants())
        {
            if (element.Name.LocalName == "Folder") { folders++; continue; }
            if (element.Name.LocalName != "Project" || Attribute(element, "Path") is not { Length: > 0 } projectPath || !IsProject(projectPath)) continue;
            if (parsed.Members.Count >= MaxItems) break;
            var folder = element.Parent?.Name.LocalName == "Folder" ? Attribute(element.Parent, "Name")?.Trim('/') : null;
            parsed.Members.Add(new ManifestMember(solution, projectPath.Replace('\\', '/'), Line(element))
            {
                BaseDirectory = parsed.Directory, IsFile = true, Folder = string.IsNullOrEmpty(folder) ? null : folder, Ecosystem = Ecosystems.DotNet,
            });
        }
        solution.Properties["solutionFolders"] = folders.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // ───────────────────────── MSBuild files ─────────────────────────

    /// <summary>The raw content of an MSBuild file (project or Directory.*.props).</summary>
    internal sealed class MsBuildFile(string path)
    {
        public string Path { get; } = path;
        public string Directory { get; } = ManifestPaths.DirectoryOf(path);
        public string? Sdk { get; set; }
        /// <summary>Unconditional properties (last one wins) and, separately, conditional ones as fallbacks.</summary>
        public Dictionary<string, (string Value, int Line)> Properties { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, (string Value, int Line)> ConditionalProperties { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Name, string? Version, string? VersionOverride, int Line, bool Conditional)> PackageReferences { get; } = [];
        public List<(string Include, int Line)> ProjectReferences { get; } = [];
        /// <summary>Central package versions (<c>PackageVersion</c> items of Directory.Packages.props).</summary>
        public Dictionary<string, (string Version, int Line)> PackageVersions { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int LastLine { get; set; } = 1;
        public int NameLine { get; set; } = 1;
        public List<string> Problems { get; } = [];
    }

    public static MsBuildFile ReadMsBuild(string path, string text)
    {
        var file = new MsBuildFile(path) { LastLine = Math.Max(1, text.Count(c => c == '\n') + 1) };
        var document = LoadXml(text, null, file.Problems);
        if (document?.Root is null)
        {
            ReadTolerant(file, text);
            return file;
        }
        var root = document.Root;
        file.NameLine = Line(root);
        file.Sdk = Attribute(root, "Sdk");
        foreach (var element in root.Descendants())
        {
            switch (element.Name.LocalName)
            {
                case "Sdk" when Attribute(element, "Name") is { Length: > 0 } sdk:
                    file.Sdk = file.Sdk is null ? sdk : file.Sdk + ";" + sdk;
                    break;
                case "Import" when Attribute(element, "Sdk") is { Length: > 0 } importedSdk && file.Sdk is null:
                    file.Sdk = importedSdk;
                    break;
                case "PackageReference" when file.PackageReferences.Count < MaxItems && Attribute(element, "Include") is { Length: > 0 } name:
                    file.PackageReferences.Add((name.Trim(), Attribute(element, "Version") ?? Child(element, "Version"),
                        Attribute(element, "VersionOverride") ?? Child(element, "VersionOverride"), Line(element),
                        Attribute(element, "Condition") is not null || (element.Parent is { } group && Attribute(group, "Condition") is not null)));
                    break;
                case "ProjectReference" when file.ProjectReferences.Count < MaxItems && Attribute(element, "Include") is { Length: > 0 } include:
                    foreach (var part in include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        file.ProjectReferences.Add((part, Line(element)));
                    break;
                case "PackageVersion" when Attribute(element, "Include") is { Length: > 0 } central && Attribute(element, "Version") is { } version:
                    file.PackageVersions[central.Trim()] = (version.Trim(), Line(element));
                    break;
                default:
                    if (element.Parent?.Name.LocalName == "PropertyGroup" && !element.HasElements)
                    {
                        var conditional = Attribute(element, "Condition") is not null || Attribute(element.Parent, "Condition") is not null;
                        (conditional ? file.ConditionalProperties : file.Properties)[element.Name.LocalName] = (element.Value.Trim(), Line(element));
                    }
                    break;
            }
        }
        return file;
    }

    [GeneratedRegex(@"<(?<kind>ProjectReference|PackageReference|PackageVersion)\s+[^>]*?Include\s*=\s*""(?<include>[^""]+)""(?:[^>]*?Version\s*=\s*""(?<version>[^""]+)"")?", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex TolerantItem();

    [GeneratedRegex(@"<(?<name>TargetFrameworks?|OutputType|AssemblyName|RootNamespace|IsTestProject|IsPackable)>(?<value>[^<]*)</", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex TolerantProperty();

    [GeneratedRegex(@"<Project\s+[^>]*Sdk\s*=\s*""(?<sdk>[^""]+)""", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex TolerantSdk();

    /// <summary>A malformed file: the items and well-known properties that can still be recognized.</summary>
    private static void ReadTolerant(MsBuildFile file, string text)
    {
        if (TolerantSdk().Match(text) is { Success: true } sdk) file.Sdk = sdk.Groups["sdk"].Value;
        foreach (Match match in TolerantItem().Matches(text))
        {
            var line = LineOf(text, match.Index);
            var include = match.Groups["include"].Value;
            var version = match.Groups["version"].Success ? match.Groups["version"].Value : null;
            switch (match.Groups["kind"].Value)
            {
                case "ProjectReference": file.ProjectReferences.Add((include, line)); break;
                case "PackageReference": file.PackageReferences.Add((include, version, null, line, false)); break;
                default: if (version is not null) file.PackageVersions[include] = (version, line); break;
            }
        }
        foreach (Match match in TolerantProperty().Matches(text))
            file.Properties[match.Groups["name"].Value] = (match.Groups["value"].Value.Trim(), LineOf(text, match.Index));
    }

    /// <summary>
    /// Builds the units and dependencies of the corpus' MSBuild projects. Every project inherits the properties and package
    /// references of the <c>Directory.Build.props</c> files above it (nearest wins) and the central versions of the nearest
    /// <c>Directory.Packages.props</c>.
    /// </summary>
    public static List<ParsedManifest> BuildProjects(IReadOnlyList<MsBuildFile> files)
    {
        var buildProps = files.Where(f => ManifestPaths.FileName(f.Path).Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase)).ToList();
        var packageProps = files.Where(f => ManifestPaths.FileName(f.Path).Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase)).ToList();
        var result = new List<ParsedManifest>();
        foreach (var file in files.Where(f => IsProject(f.Path)))
        {
            var parsed = new ParsedManifest(file.Path) { LastLine = file.LastLine };
            parsed.Problems.AddRange(file.Problems);
            var ancestors = buildProps.Where(p => ManifestPaths.IsUnder(file.Directory, p.Directory)).OrderBy(p => p.Directory.Length).ToList();
            var central = packageProps.Where(p => ManifestPaths.IsUnder(file.Directory, p.Directory)).OrderByDescending(p => p.Directory.Length).FirstOrDefault();

            // Properties: Directory.Build.props from the root down, then the project; unconditional values win over conditional ones.
            var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in ancestors.Append(file))
            {
                foreach (var (name, value) in source.ConditionalProperties) properties.TryAdd(name, value.Value);
                foreach (var (name, value) in source.Properties) properties[name] = value.Value;
            }
            string? Property(string name) => properties.TryGetValue(name, out var value) && value.Length > 0 ? Substitute(value, properties) : null;

            var stem = Stem(file.Path);
            var language = file.Path.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) ? "fsharp"
                : file.Path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) ? "vb" : "csharp";
            var unit = new ManifestUnit
            {
                Ecosystem = Ecosystems.DotNet, Name = stem, ManifestPath = file.Path, Directory = file.Directory, QualifiedName = file.Path,
                StartLine = file.NameLine, EndLine = file.LastLine, MatchName = stem, Description = Property("Description"),
            };
            unit.Properties["language"] = language;
            if (file.Sdk is { } sdk) unit.Properties["sdk"] = sdk;
            var frameworks = Property("TargetFrameworks") ?? Property("TargetFramework");
            if (frameworks is not null) unit.Properties["frameworks"] = string.Join(';', frameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            foreach (var name in new[] { "OutputType", "AssemblyName", "RootNamespace", "IsPackable", "IsTestProject", "PackageId", "Version" })
                if (Property(name) is { } value && !value.Contains("$(", StringComparison.Ordinal)) unit.Properties[char.ToLowerInvariant(name[0]) + name[1..]] = value;

            // Package references of the project and the Directory.Build.props above it; versions from the item or the central file.
            var centrallyManaged = string.Equals(Property("ManagePackageVersionsCentrally"), "true", StringComparison.OrdinalIgnoreCase) || central is not null;
            var centralProperties = new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase);
            if (central is not null)
                foreach (var (name, value) in central.Properties) centralProperties[name] = value.Value;
            var packages = new List<string>();
            foreach (var source in ancestors.Append(file))
            {
                foreach (var (name, version, versionOverride, line, conditional) in source.PackageReferences)
                {
                    // A conditional reference of a Directory.Build.props applies only to some projects (unknown without evaluation).
                    if (conditional && !ReferenceEquals(source, file)) continue;
                    string? resolved = versionOverride ?? version;
                    string? origin = resolved is null ? null : "project";
                    if (resolved is null && centrallyManaged && central is not null && central.PackageVersions.TryGetValue(name, out var centralVersion))
                    {
                        resolved = centralVersion.Version;
                        origin = "central";
                    }
                    if (resolved is not null) resolved = Substitute(resolved, centralProperties);
                    packages.Add(name);
                    parsed.Dependencies.Add(new ManifestDependency(unit, name, line)
                    {
                        Version = resolved, Via = "PackageReference", VersionSource = origin,
                        DeclaredIn = ReferenceEquals(source, file) ? null : source.Path,
                    });
                }
            }
            foreach (var (include, line) in file.ProjectReferences)
                parsed.Dependencies.Add(new ManifestDependency(unit, Stem(include), line) { LocalPath = include.Replace('\\', '/'), Via = "ProjectReference" });

            var isTest = string.Equals(Property("IsTestProject"), "true", StringComparison.OrdinalIgnoreCase)
                         || packages.Any(p => TestPackages.Contains(p))
                         || (file.Sdk?.Contains("MSTest.Sdk", StringComparison.OrdinalIgnoreCase) ?? false)
                         || TestName().IsMatch(stem);
            unit.Properties["isTest"] = isTest ? "true" : "false";
            unit.ProjectType = ProjectType(file.Sdk, Property("OutputType"), Property("IsAspireHost"), Property("UseWPF"), Property("UseWindowsForms"), Property("UseMaui"), isTest);
            parsed.Units.Add(unit);
            result.Add(parsed);
        }
        return result;
    }

    /// <summary>Packages that make a project a test project (test SDK and frameworks).</summary>
    private static readonly HashSet<string> TestPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.NET.Test.Sdk", "xunit", "xunit.v3", "xunit.core", "NUnit", "MSTest.TestFramework", "MSTest", "TUnit", "Microsoft.Testing.Platform",
    };

    [GeneratedRegex(@"[.\-_](?:Tests?|UnitTests?|IntegrationTests?|E2ETests?|FunctionalTests?|Specs?|Benchmarks?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TestName();

    private static string ProjectType(string? sdk, string? outputType, string? aspireHost, string? wpf, string? winForms, string? maui, bool isTest)
    {
        if (isTest) return ProjectTypes.Test;
        var sdks = sdk ?? "";
        if (string.Equals(aspireHost, "true", StringComparison.OrdinalIgnoreCase) || sdks.Contains("Aspire.AppHost", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.AppHost;
        if (sdks.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase) || sdks.Contains("BlazorWebAssembly", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.Web;
        if (sdks.Contains("Microsoft.NET.Sdk.Worker", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.Worker;
        if (string.Equals(maui, "true", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.App;
        if (string.Equals(wpf, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(winForms, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(outputType, "WinExe", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.Desktop;
        if (string.Equals(outputType, "Exe", StringComparison.OrdinalIgnoreCase)) return ProjectTypes.Console;
        return ProjectTypes.Library;
    }

    [GeneratedRegex(@"\$\((?<name>[A-Za-z_][\w.]*)\)", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant)]
    private static partial Regex PropertyReference();

    /// <summary>Substitutes simple <c>$(Name)</c> references (a few levels deep); unknown references stay as written.</summary>
    internal static string Substitute(string value, IReadOnlyDictionary<string, string> properties)
    {
        var current = value;
        for (var i = 0; i < 4 && current.Contains("$(", StringComparison.Ordinal); i++)
        {
            var next = PropertyReference().Replace(current, m => properties.TryGetValue(m.Groups["name"].Value, out var v) && !v.Contains("$(" + m.Groups["name"].Value + ")", StringComparison.Ordinal) ? v : m.Value);
            if (next == current) break;
            current = next;
        }
        return current.Trim();
    }

    // ───────────────────────── helpers ─────────────────────────

    internal static string Stem(string path)
    {
        var name = ManifestPaths.FileName(path);
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    internal static XDocument? LoadXml(string text, ParsedManifest? parsed, List<string>? problems = null)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true, MaxCharactersFromEntities = 1024 };
            using var reader = XmlReader.Create(new StringReader(text.TrimStart('﻿')), settings);
            return XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            var message = "XML is malformed (" + ex.Message + "); only recognizable items were read.";
            parsed?.Problems.Add(message);
            problems?.Add(message);
            return null;
        }
    }

    internal static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value;

    internal static string? Child(XElement element, string name) =>
        element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value.Trim();

    internal static int Line(XElement element) => element is IXmlLineInfo info && info.HasLineInfo() ? info.LineNumber : 1;

    internal static int LineOf(string text, int index)
    {
        var line = 1;
        for (var i = 0; i < index && i < text.Length; i++) if (text[i] == '\n') line++;
        return line;
    }
}
