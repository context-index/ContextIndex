// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.IntegrationTests.Git;

/// <summary>
/// Temporary Git repositories built with the real <c>git</c> CLI: a main working tree on <c>main</c> with a
/// <c>.gitignore</c>, a branch <c>feature</c> checked out in a linked worktree, an uncommitted modification and an
/// untracked file in the main worktree, and a bare clone usable as a "remote".
/// </summary>
public sealed class GitFixture : IAsyncLifetime
{
    public string Root { get; } = TestPaths.NewTempDirectory("ci-git-");
    public string Main => Path.Combine(Root, "repo");
    public string Feature => Path.Combine(Root, "repo-feature");
    public string Bare => Path.Combine(Root, "remote.git");
    public string MainCommit { get; private set; } = "";
    public string FeatureCommit { get; private set; } = "";
    public static bool GitAvailable { get; } = Probe();

    public ValueTask InitializeAsync()
    {
        if (!GitAvailable) return ValueTask.CompletedTask;
        Directory.CreateDirectory(Main);
        Run(Main, "init", "-q", "-b", "main");
        Write(Main, ".gitignore", "ignored/\n*.tmp.md\n");
        Write(Main, "docs/alpha.md", "# Alpha\n\nThe approved alpha procedure covers invoicing.\n");
        Write(Main, "docs/beta.md", "# Beta\n\nBeta describes shipping labels.\n");
        Write(Main, "ignored/secret.md", "# Secret\n\nIgnored kumquat content.\n");
        Write(Main, "docs/scratch.tmp.md", "# Scratch\n\nIgnored kumquat scratch.\n");
        Run(Main, "add", "-A");
        Run(Main, "commit", "-q", "-m", "initial");
        MainCommit = Run(Main, "rev-parse", "HEAD").Trim();

        Run(Main, "branch", "feature");
        Run(Main, "worktree", "add", "-q", Feature, "feature");
        Write(Feature, "docs/gamma.md", "# Gamma\n\nThe feature branch adds a gamma refund workflow.\n");
        Run(Feature, "add", "-A");
        Run(Feature, "commit", "-q", "-m", "feature gamma");
        FeatureCommit = Run(Feature, "rev-parse", "HEAD").Trim();

        Run(Root, "clone", "-q", "--bare", Main, Bare);

        // Local, uncommitted state in the main worktree.
        Write(Main, "docs/alpha.md", "# Alpha\n\nThe approved alpha procedure covers invoicing.\n\nLocal draft: zebra pricing experiment.\n");
        Write(Main, "docs/draft.md", "# Draft\n\nUntracked draft about zebra discounts.\n");
        return ValueTask.CompletedTask;
    }

    public static string Run(string workingDirectory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var setting in new[] { "user.name=ContextIndex Tests", "user.email=tests@example.invalid", "commit.gpgsign=false", "core.autocrlf=false", "init.defaultBranch=main" })
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(setting);
        }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        // Read-only inspection by the tests must not refresh the index either.
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error}");
        return output.Result;
    }

    public static void Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    /// <summary>Hash, size and modification time of every file (including <c>.git</c> internals) plus <c>git status</c>.</summary>
    public static string Snapshot(string root)
    {
        var sb = new StringBuilder();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var info = new FileInfo(file);
            sb.Append(Path.GetRelativePath(root, file)).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('|')
              .AppendLine(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
        }
        if (Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git")))
            sb.AppendLine("status:").Append(Run(root, "status", "--porcelain=v1", "--untracked-files=all"));
        return sb.ToString();
    }

    public static bool IsInsideRepository(string folder)
    {
        try { Run(folder, "rev-parse", "--show-toplevel"); return true; }
        catch (InvalidOperationException) { return false; }
    }

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            process!.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    public ValueTask DisposeAsync()
    {
        TestPaths.TryDeleteDirectory(Root);
        return ValueTask.CompletedTask;
    }
}
