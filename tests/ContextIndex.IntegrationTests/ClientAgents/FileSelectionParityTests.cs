// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.FileSelection;

namespace ContextIndex.IntegrationTests.ClientAgents;

/// <summary>
/// Parity of the file selection: the indexing's <see cref="FileFilter"/>, the shared <see cref="FileSelectionRules"/> as the client agent
/// builds them (from the server's <see cref="FileSelectionSettings"/> sent as JSON) and a frozen copy of the selection as it was before the
/// extraction decide the same for every path of a corpus, under several server settings and folder configurations.
/// </summary>
public sealed class FileSelectionParityTests
{
    public static TheoryData<string> Configurations() => [.. ConfigurationNames];

    private static readonly string[] ConfigurationNames =
    [
        "default", "attachments-in-code", "attachments-off", "custom-extensions", "folder-patterns", "invalid-patterns", "server-patterns",
    ];

    private static (SystemSettings Settings, Action<SourceFolder> Folder) Configuration(string name)
    {
        var settings = new SystemSettings();
        Action<SourceFolder> folder = _ => { };
        switch (name)
        {
            case "attachments-in-code": settings.AttachmentsInCodeFolders = true; break;
            case "attachments-off": settings.AttachmentsEnabled = false; break;
            case "custom-extensions": folder = f => f.IncludeExtensions = ["MD", ".Cs", "sql", " .yaml "]; break;
            case "folder-patterns": folder = f => f.ExcludePatterns = ["docs/", "!docs/keep.md", "*.min.js", "/root-only.md", "**/tmp/**"]; break;
            case "invalid-patterns": folder = f => f.ExcludePatterns = ["[z-a]", "src/[z-a]/", "ok/"]; break;
            case "server-patterns":
                settings.GlobalExcludePatterns = ["*.md", "!README.md", "build/", "Secret*"];
                settings.DocumentationExtensions = ["md", ".RST"];
                settings.CodeExtensions = [".cs", "py"];
                break;
        }
        return (settings, folder);
    }

    private static IEnumerable<string> Corpus(SystemSettings settings)
    {
        string[] directories = ["", "src/", "docs/", "docs/keep/", "node_modules/pkg/", "bin/Debug/", "obj/", ".git/", "scripts/", "build/", "tmp/", "a/tmp/b/", "vendor/", "ok/", "src/q/"];
        var extensions = settings.DocumentationExtensions.Concat(settings.CodeExtensions).Concat(AttachmentFormats.Extensions)
            .Concat([".exe", ".bak", ".MD", ".Cs", ".rst", ".min.js", ".yaml", ".lock", ".env", ""]).Distinct(StringComparer.Ordinal);
        string[] names = ["file", "README", "Secret", "root-only", "keep"];
        foreach (var directory in directories)
        {
            foreach (var extension in extensions)
                foreach (var name in names)
                    yield return directory + name + (extension.Length == 0 || extension.StartsWith('.') ? extension : "." + extension);
            foreach (var special in new[] { "Dockerfile", "Makefile", "CMakeLists.txt", "deploy", "run", ".env", ".env.local", "id_rsa", "id_rsa.pub", "secrets.json", ".npmrc", "appsettings.json", "keep.md", "root-only.md" })
                yield return directory + special;
        }
    }

    private static IEnumerable<string> Directories(IEnumerable<string> paths) =>
        paths.SelectMany(p =>
        {
            var parts = p.Split('/');
            return Enumerable.Range(1, parts.Length - 1).Select(n => string.Join('/', parts.Take(n)));
        }).Distinct(StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(Configurations))]
    public void FileFilter_agent_rules_and_the_frozen_selection_agree(string configuration)
    {
        foreach (var kind in Enum.GetValues<SourceKind>())
        {
            var (settings, configure) = Configuration(configuration);
            var folder = new SourceFolder { Name = "f", Path = "/unused", Kind = kind };
            configure(folder);

            var filter = FileFilter.Create(folder, settings);
            var server = FileSelectionRules.Create(folder, settings);
            var json = JsonSerializer.Serialize(FileSelectionSettings.From(settings), ClientAgentJsonContext.Default.FileSelectionSettings);
            var agentSettings = JsonSerializer.Deserialize(json, ClientAgentJsonContext.Default.FileSelectionSettings)!;
            var agent = FileSelectionRules.Create(agentSettings, kind, folder.IncludeExtensions, folder.ExcludePatterns);
            var frozen = FrozenFileFilter.Create(folder, settings);

            Assert.Equal(frozen.Extensions.Order(StringComparer.Ordinal), filter.Extensions.Order(StringComparer.Ordinal));
            Assert.Equal(frozen.Extensions.Order(StringComparer.Ordinal), agent.Extensions.Order(StringComparer.Ordinal));
            Assert.Equal(frozen.PatternErrors, filter.PatternErrors);
            Assert.Equal(frozen.PatternErrors, agent.PatternErrors);

            var paths = Corpus(settings).ToList();
            var included = 0;
            foreach (var path in paths)
            {
                var expected = frozen.IsIncluded(path);
                if (expected) included++;
                Assert.True(expected == filter.IsIncluded(path), $"{configuration}/{kind}: FileFilter differs for '{path}'");
                Assert.True(expected == server.IsIncluded(path), $"{configuration}/{kind}: server rules differ for '{path}'");
                Assert.True(expected == agent.IsIncluded(path), $"{configuration}/{kind}: agent rules differ for '{path}'");
                Assert.Equal(frozen.FactCertaintyFor(path), filter.FactCertaintyFor(path));
                Assert.Equal(frozen.FactCertaintyFor(path), agent.FactCertaintyFor(path));
            }
            Assert.True(included > 0 && included < paths.Count, $"{configuration}/{kind}: the corpus must contain included and excluded paths ({included} of {paths.Count})");
            foreach (var directory in Directories(paths))
            {
                var expected = frozen.IsDirectoryExcluded(directory);
                Assert.True(expected == filter.IsDirectoryExcluded(directory), $"{configuration}/{kind}: FileFilter differs for directory '{directory}'");
                Assert.True(expected == agent.IsDirectoryExcluded(directory), $"{configuration}/{kind}: agent rules differ for directory '{directory}'");
            }
        }
    }

    /// <summary>
    /// The selection of <c>FileFilter</c> as it was before it moved to <see cref="FileSelectionRules"/> (commit 6f2b70e2), kept verbatim
    /// as the reference of the parity test. Do not change it to follow later changes of the selection.
    /// </summary>
    private sealed class FrozenFileFilter
    {
        private static readonly string[] ReadMeExtensions = [".md", ".markdown", ".txt"];
        private readonly HashSet<string> extensions;
        private readonly HashSet<string> documentationExtensions;
        private readonly IgnoreMatcher excludes;
        private readonly SourceKind kind;
        private readonly bool wellKnownFiles;

        private FrozenFileFilter(HashSet<string> extensions, HashSet<string> documentationExtensions, IgnoreMatcher excludes, SourceKind kind, bool wellKnownFiles)
        {
            this.extensions = extensions;
            this.documentationExtensions = documentationExtensions;
            this.excludes = excludes;
            this.kind = kind;
            this.wellKnownFiles = wellKnownFiles;
        }

        public IReadOnlyCollection<string> Extensions => extensions;

        public IReadOnlyList<string> PatternErrors => excludes.Errors;

        public static FrozenFileFilter Create(SourceFolder folder, SystemSettings settings)
        {
            var docs = new HashSet<string>(settings.DocumentationExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
            var code = new HashSet<string>(settings.CodeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
            HashSet<string> selected;
            if (folder.IncludeExtensions.Count > 0)
            {
                selected = new HashSet<string>(folder.IncludeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                selected = folder.Kind switch
                {
                    SourceKind.Documentation => [.. docs, ".sql"],
                    SourceKind.Code => [.. code, .. ReadMeExtensions],
                    _ => [.. docs, .. code],
                };
                selected = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
                if (folder.Kind != SourceKind.Code || settings.AttachmentsInCodeFolders)
                    selected.UnionWith(AttachmentFormats.EnabledExtensions(settings));
            }
            var matcher = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
            matcher.Add(settings.GlobalExcludePatterns);
            matcher.Add(folder.ExcludePatterns);
            var wellKnown = folder.IncludeExtensions.Count == 0 && folder.Kind is SourceKind.Code or SourceKind.Mixed;
            return new FrozenFileFilter(selected, docs, matcher, folder.Kind, wellKnown);
        }

        public bool IsIncluded(string relativePath)
        {
            if (SensitiveFiles.IsSensitive(relativePath)) return false;
            var ext = Path.GetExtension(relativePath);
            var selected = !string.IsNullOrEmpty(ext) && extensions.Contains(ext);
            if (!selected && wellKnownFiles)
                selected = SourceLanguages.IsWellKnownFileName(relativePath) || SourceLanguages.IsExtensionlessScript(relativePath);
            if (!selected) return false;
            return !excludes.IsIgnored(relativePath);
        }

        public bool IsDirectoryExcluded(string relativeDirectory) => excludes.IsIgnored(relativeDirectory, isDirectory: true);

        public Certainty FactCertaintyFor(string relativePath)
        {
            if (kind == SourceKind.Documentation) return Certainty.Documented;
            var ext = Path.GetExtension(relativePath);
            return documentationExtensions.Contains(ext) ? Certainty.Documented : Certainty.Verified;
        }

        private static string Normalize(string ext)
        {
            var e = ext.Trim().ToLowerInvariant();
            return e.StartsWith('.') ? e : "." + e;
        }
    }
}
