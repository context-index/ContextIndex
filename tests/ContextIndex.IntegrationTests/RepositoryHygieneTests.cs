// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The committed tree must never contain runtime data or key material (Data Protection key rings, databases, certificates,
/// models, local configuration). The same rules guard <c>scripts/package.ps1</c> and the CI workflow.
/// </summary>
public sealed class RepositoryHygieneTests
{
    private static readonly Regex Forbidden = new(
        @"(^|/)\.data/|(^|/)keys/key-[0-9a-f-]+\.xml$|\.(db|db-wal|db-shm|sqlite|onnx|pfx|p12|pem|key)$|(^|/)database\.json$|(^|/)\.env$|(^|/)appsettings\.[^/]*local[^/]*\.json$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// AI assistant status, hand-off, progress and memory files (and assistant configuration folders) are working notes,
    /// not project documentation, and must not be committed. Matched against the file name (or a folder segment),
    /// case-insensitively; README, CONTRIBUTING, LICENSE, THIRD-PARTY-NOTICES and docs/*.md never match.
    /// </summary>
    private static readonly Regex AiNotes = new(
        @"(^|/)(\.claude|\.cursor|\.windsurf|\.aider[^/]*|memory-bank|\.roo|\.codex)/" +
        @"|(^|/)(IMPLEMENTATION_STATUS|AGENT_PROGRESS|AGENTS?_STATUS|TASK_STATUS|TODO_AI|PROGRESS_NOTES|SESSION_NOTES|NEXT_STEPS|WORK_LOG)[^/]*\.(md|txt)$" +
        @"|(^|/)AI[_-][^/]*\.(md|txt)$" +
        @"|(^|/)[^/]*HANDOFF[^/]*\.(md|txt)$" +
        @"|(^|/)(CLAUDE|GEMINI)\.local\.md$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex KeyMaterial = new(@"<masterKey|-----BEGIN ([A-Z]+ )?PRIVATE KEY-----", RegexOptions.CultureInvariant);

    /// <summary>
    /// The only database allowed in the tree: the media catalog (UI features, screenshots, videos, tutorials; no user data, no
    /// secrets), committed on purpose as the query store next to its JSONL text and generated CATALOG.md (tools/media/README.md).
    /// Exact path only: any other database file still fails.
    /// </summary>
    private static readonly HashSet<string> AllowedDatabases = new(StringComparer.Ordinal) { "tools/media/catalog/media-catalog.sqlite" };

    /// <summary>Third-party images of the compose files are pinned to a reviewed release by digest (a moving tag could change under a deployment).</summary>
    [Fact]
    public void Third_party_compose_images_are_pinned_by_digest()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Not running from the repository.");
        var images = Directory.EnumerateFiles(root!, "compose*.yaml", SearchOption.TopDirectoryOnly)
            .SelectMany(file => File.ReadLines(file).Select(line => (File: Path.GetFileName(file), Line: line.Trim())))
            .Where(l => l.Line.StartsWith("image:", StringComparison.Ordinal))
            .Select(l => (l.File, Image: l.Line["image:".Length..].Trim()))
            // ContextIndex's own image is built from this repository or chosen by the release tag.
            .Where(i => !i.Image.Contains("contextindex", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.NotEmpty(images);
        Assert.All(images, i => Assert.Matches("@sha256:[0-9a-f]{64}$", i.Image));
    }

    [Fact]
    public void Tracked_files_contain_no_runtime_data_or_key_material()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        // ".git" is a folder in a clone and a file in a linked worktree.
        Assert.SkipWhen(root is null || !(Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git"))), "Not running from a Git working copy.");
        var files = Git(root!, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(files);

        var forbidden = files.Where(f => Forbidden.IsMatch(f) && !AllowedDatabases.Contains(f)).ToArray();
        Assert.True(forbidden.Length == 0, "Committed runtime data or keys: " + string.Join(", ", forbidden));
        var notes = files.Where(f => AiNotes.IsMatch(f)).ToArray();
        Assert.True(notes.Length == 0, "Committed AI status/hand-off/notes files: " + string.Join(", ", notes));
        var withKeys = files.Where(f => !f.StartsWith("tests/", StringComparison.Ordinal) && IsSmallText(Path.Combine(root!, f))
                                        && KeyMaterial.IsMatch(File.ReadAllText(Path.Combine(root!, f)))).ToArray();
        Assert.True(withKeys.Length == 0, "Committed key material: " + string.Join(", ", withKeys));
    }

    [Theory]
    [InlineData("src/ContextIndex.AppHost/.data/keys/key-4d77db25-6596-4dec-b13f-3f88ebffec94.xml")]
    [InlineData("data/keys/key-0a1b2c3d-0000-4000-8000-000000000000.xml")]
    [InlineData("contextindex.db")]
    [InlineData("src/ContextIndex.Web/appsettings.Development.local.json")]
    [InlineData("models/multilingual-e5-small/model.onnx")]
    [InlineData("certs/oauth-signing.pfx")]
    public void Rules_reject_known_sensitive_paths(string path) => Assert.Matches(Forbidden, path);

    [Theory]
    [InlineData("IMPLEMENTATION_STATUS.md")]
    [InlineData("docs/implementation_status.md")]
    [InlineData("AI_NOTES.md")]
    [InlineData("ai-summary.md")]
    [InlineData("src/AI_HANDOFF.md")]
    [InlineData("HANDOFF.md")]
    [InlineData("session-handoff-2026.md")]
    [InlineData("AGENT_PROGRESS.md")]
    [InlineData("Task_Status.md")]
    [InlineData("TODO_AI.md")]
    [InlineData("memory-bank/activeContext.md")]
    [InlineData("Memory-Bank/progress.md")]
    [InlineData(".claude/settings.local.json")]
    [InlineData("src/.claude/agents/reviewer.md")]
    [InlineData(".cursor/rules.md")]
    public void Rules_reject_ai_status_and_notes_files(string path) => Assert.Matches(AiNotes, path);

    [Theory]
    [InlineData("README.md")]
    [InlineData("CONTRIBUTING.md")]
    [InlineData("LICENSE.md")]
    [InlineData("CONTRIBUTOR_ASSIGNMENT.md")]
    [InlineData("THIRD-PARTY-NOTICES.md")]
    [InlineData("docs/ARCHITECTURE.md")]
    [InlineData("docs/MCP.md")]
    [InlineData("docs/PLUGINS.md")]
    [InlineData("examples/shop-system/docs/1.1 Order Management.md")]
    [InlineData("examples/legacy-docs/1.2.3 Orders.md")]
    [InlineData("src/ContextIndex.Modules.Knowledge/Graph/MermaidRenderer.cs")]
    [InlineData("tests/ContextIndex.UnitTests/Analyzers/Html/HtmlAnalyzerTests.cs")]
    public void Rules_keep_legitimate_documentation(string path)
    {
        Assert.DoesNotMatch(AiNotes, path);
        Assert.DoesNotMatch(Forbidden, path);
    }

    private static bool IsSmallText(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > 512 * 1024) return false;
        Span<byte> head = stackalloc byte[Math.Min(4096, (int)info.Length)];
        using var stream = info.OpenRead();
        var read = stream.Read(head);
        return !head[..read].Contains((byte)0);
    }

    private static string Git(string root, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("git could not be started.");
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, process.StandardError.ReadToEnd());
        return output;
    }

    /// <summary>
    /// The CCA workflow binds every acceptance to the exact agreement text: its acceptance sentence names the version and the
    /// SHA-256 of CONTRIBUTOR_ASSIGNMENT.md (LF line endings). Changing the agreement without a new version, hash and signatures
    /// folder fails here.
    /// </summary>
    [Fact]
    public void The_cca_workflow_names_the_version_and_hash_of_the_agreement()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var agreement = File.ReadAllText(Path.Combine(root, "CONTRIBUTOR_ASSIGNMENT.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(agreement)));
        var version = Regex.Match(agreement, @"\*\*Version:\*\* (\d+\.\d+)").Groups[1].Value;
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "cla.yml"));
        var sentence = $"I have read the ContextIndex Contributor Copyright Assignment Agreement {version} (SHA-256 {hash}) and I hereby accept it.";
        Assert.False(string.IsNullOrEmpty(version));
        Assert.Equal(2, CountOf(workflow, sentence));
        Assert.Contains($"path-to-signatures: signatures/cca-{version}/cla.json", workflow, StringComparison.Ordinal);
        // Third-party action pinned to a full commit hash.
        Assert.Matches(@"uses: contributor-assistant/github-action@[0-9a-f]{40} ", workflow);
    }

    /// <summary>
    /// Earlier versions of the agreement stay byte-identical under docs/legal/: their acceptance records (signatures/cca-&lt;version&gt;/)
    /// name the version and this SHA-256, so the archived text must keep hashing to it.
    /// </summary>
    [Theory]
    [InlineData("1.0", "af16f4ee490e2beface909527a0913c1c092bc917582bcd5b78d5cc7e3202f89")]
    public void Earlier_cca_versions_are_kept_with_the_hash_their_records_name(string version, string hash)
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var archived = File.ReadAllText(Path.Combine(root, "docs", "legal", $"CONTRIBUTOR_ASSIGNMENT-{version}.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(hash, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(archived))));
        Assert.Equal(version, Regex.Match(archived, @"\*\*Version:\*\* (\d+\.\d+)").Groups[1].Value);
        var current = File.ReadAllText(Path.Combine(root, "CONTRIBUTOR_ASSIGNMENT.md"));
        Assert.NotEqual(version, Regex.Match(current, @"\*\*Version:\*\* (\d+\.\d+)").Groups[1].Value);
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
