// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The chat's read_file disk fallback reads only what an index run of the folder would index: never secret-like files (cloud and cluster
/// credentials, Terraform state, Azure Functions settings), nothing the folder's exclusion patterns, the global exclusions or the file types
/// exclude, and nothing ignored by .gitignore when the folder respects it.
/// </summary>
public sealed class ChatDiskReadPolicyTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-disk-read-" + Guid.NewGuid().ToString("N"));
    private readonly ProjectKnowledgeTools tools = new(null!, null!, NullLogger<ProjectKnowledgeTools>.Instance, SourcePathPolicy.Unrestricted);

    public ChatDiskReadPolicyTests()
    {
        Write(".kube/config", "apiVersion: v1\nusers:\n- name: admin\n  user:\n    token: cluster-token\n");
        Write(".aws/notes.md", "# aws\n");
        Write("infra/terraform.tfstate", "{ \"secret\": \"state\" }\n");
        Write("functions/local.settings.json", "{ \"Values\": { \"AzureWebJobsStorage\": \"key\" } }\n");
        Write("generated/output.md", "# generated\n");
        Write("docs/private/plan.md", "# private plan\n");
        Write("docs/later.md", "# Not indexed yet\n");
        Write("docs/notes.unindexed", "not an indexed type\n");
        Write("logs/run.md", "# ignored by git\n");
        Write(".gitignore", "logs/\n");
        Write("docs/.gitignore", "private/\n");
    }

    private SourceFolder Folder(bool respectGitIgnore = true) => new()
    {
        Name = "src", Path = root, Kind = SourceKind.Mixed, GitMode = GitMode.None, RespectGitIgnore = respectGitIgnore, ExcludePatterns = ["generated/"],
    };

    private void Write(string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private string Refusal(string relative, SourceFolder? folder = null, SystemSettings? settings = null) =>
        Assert.Throws<ToolException>(() => tools.DiskFile(folder ?? Folder(), relative, settings ?? new SystemSettings())).Message;

    [Theory]
    [InlineData(".kube/config")]
    [InlineData(".aws/notes.md")]
    [InlineData("infra/terraform.tfstate")]
    [InlineData("functions/local.settings.json")]
    public void Secret_like_files_and_credential_folders_are_never_read(string relative) =>
        Assert.Contains("looks like a secret", Refusal(relative), StringComparison.Ordinal);

    [Fact]
    public void Files_excluded_by_the_folder_or_global_patterns_or_file_types_are_not_read()
    {
        Assert.Contains("excluded from indexing", Refusal("generated/output.md"), StringComparison.Ordinal);
        Assert.Contains("excluded from indexing", Refusal("docs/notes.unindexed"), StringComparison.Ordinal);
        var settings = new SystemSettings();
        settings.GlobalExcludePatterns.Add("docs/later.md");
        Assert.Contains("excluded from indexing", Refusal("docs/later.md", settings: settings), StringComparison.Ordinal);
        // A documentation folder does not index C# files, so they are not read from disk either.
        Write("src/Program.cs", "class Program { }\n");
        var documentation = Folder();
        documentation.Kind = SourceKind.Documentation;
        Assert.Contains("excluded from indexing", Refusal("src/Program.cs", documentation), StringComparison.Ordinal);
    }

    [Fact]
    public void Gitignored_files_are_not_read_when_the_folder_respects_gitignore()
    {
        Assert.Contains(".gitignore", Refusal("logs/run.md"), StringComparison.Ordinal);
        Assert.Contains(".gitignore", Refusal("docs/private/plan.md"), StringComparison.Ordinal);
        Assert.NotNull(tools.DiskFile(Folder(respectGitIgnore: false), "logs/run.md", new SystemSettings()));
    }

    [Fact]
    public void A_file_the_index_would_include_is_still_read_from_disk() =>
        Assert.Equal("later.md", tools.DiskFile(Folder(), "docs/later.md", new SystemSettings())?.Name);

    [Fact]
    public void Alternate_data_streams_are_refused() =>
        Assert.Contains("plain relative paths", Refusal("docs/later.md:hidden"), StringComparison.Ordinal);

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
