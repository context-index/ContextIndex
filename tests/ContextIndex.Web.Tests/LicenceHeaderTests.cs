// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;

namespace ContextIndex.Web.Tests;

public sealed class LicenceHeaderTests
{
    [Fact]
    public async Task Source_headers_match_the_licence_and_git_history()
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            WorkingDirectory = TestHost.RepositoryRoot(),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "tools/release/licence_headers.py", "--check" },
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.True(process.ExitCode == 0, await output + await error);
    }

    [Fact]
    public async Task The_pre_commit_hook_adds_the_header_to_a_staged_file_and_the_commit_contains_it()
    {
        var root = TestHost.RepositoryRoot();
        var temp = Path.Combine(Path.GetTempPath(), "ci-header-hook-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(temp, "tools", "release"));
            Directory.CreateDirectory(Path.Combine(temp, "scripts", "git-hooks"));
            foreach (var file in new[] { "tools/release/licence_headers.py", "scripts/git-hooks/pre-commit", "REUSE.toml" })
            {
                File.Copy(Path.Combine(root, file), Path.Combine(temp, file));
            }

            await Git(temp, "init", "-q");
            await File.WriteAllTextAsync(Path.Combine(temp, "Sample.cs"), "namespace Sample;\n\npublic sealed class Sample;\n", Xunit.TestContext.Current.CancellationToken);
            await Git(temp, "add", "Sample.cs");
            await Git(temp, "-c", "core.hooksPath=scripts/git-hooks", "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-q", "-m", "sample");
            var committed = await Git(temp, "show", "HEAD:Sample.cs");
            Assert.StartsWith("// Copyright (c) ", committed);
            // REUSE-IgnoreStart
            Assert.Contains("// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.", committed);
            Assert.Contains("// SPDX-License-Identifier: LicenseRef-CISAL-1.1", committed);
            // REUSE-IgnoreEnd
            Assert.EndsWith("public sealed class Sample;\n", committed.Replace("\r\n", "\n"));
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(temp, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("1.0", "LicenseRef-ContextIndex-SAL-1.0")]
    [InlineData("1.1", "LicenseRef-ContextIndex-SAL-1.1")]
    public async Task Fix_replaces_an_earlier_ContextIndex_SAL_notice_with_the_current_one_and_keeps_the_rest_of_the_file(string version, string identifier)
    {
        var root = TestHost.RepositoryRoot();
        var temp = Path.Join(Path.GetTempPath(), "ci-header-fix-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Join(temp, "tools", "release"));
            foreach (var file in new[] { "tools/release/licence_headers.py", "REUSE.toml" })
            {
                File.Copy(Path.Join(root, file), Path.Join(temp, file));
            }

            await Git(temp, "init", "-q");
            // REUSE-IgnoreStart
            var earlier = "// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.\n"
                + $"// Licensed under the ContextIndex Source Available License (CISAL) {version}. See LICENSE.md.\n"
                + "// SPDX-FileCopyrightText: 2026 Husam Ebish\n"
                + $"// SPDX-License-Identifier: {identifier}\n";
            // REUSE-IgnoreEnd
            var sample = Path.Join(temp, "Sample.cs");
            await File.WriteAllTextAsync(sample, earlier + "namespace Sample;\n", Xunit.TestContext.Current.CancellationToken);
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
            {
                WorkingDirectory = temp,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "tools/release/licence_headers.py", "--fix", "Sample.cs" },
            };
            using (var process = Process.Start(start)!)
            {
                var output = process.StandardOutput.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
                var error = process.StandardError.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
                await process.WaitForExitAsync(Xunit.TestContext.Current.CancellationToken);
                Assert.True(process.ExitCode == 0, await output + await error);
            }

            var fixedText = (await File.ReadAllTextAsync(sample, Xunit.TestContext.Current.CancellationToken)).Replace("\r\n", "\n");
            var lines = fixedText.Split('\n');
            Assert.Equal("// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.", lines[1]);
            // REUSE-IgnoreStart
            Assert.Equal("// SPDX-License-Identifier: LicenseRef-CISAL-1.1", lines[3]);
            // REUSE-IgnoreEnd
            Assert.DoesNotContain("ContextIndex-SAL", fixedText, StringComparison.Ordinal);
            Assert.DoesNotContain("1.0", fixedText, StringComparison.Ordinal);
            Assert.EndsWith("\nnamespace Sample;\n", fixedText);
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(temp, recursive: true);
            }
        }
    }

    private static async Task<string> Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(Xunit.TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.True(process.ExitCode == 0, "git " + string.Join(' ', arguments) + ": " + await output + await error);
        return await output;
    }
}
