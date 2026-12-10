// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Projects;

/// <summary>A folder (or Git ref) that is indexed read-only.</summary>
public sealed class SourceFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProjectId { get; set; } = "";
    /// <summary>Short, unique (per project) slug used in document paths, e.g. "docs" or "backend".</summary>
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public SourceKind Kind { get; set; } = SourceKind.Documentation;
    public bool Enabled { get; set; } = true;
    /// <summary>File extensions (with leading dot) to include. Empty = defaults for <see cref="Kind"/>.</summary>
    public List<string> IncludeExtensions { get; set; } = [];
    /// <summary>Additional glob exclusion patterns (gitignore-style), relative to <see cref="Path"/>.</summary>
    public List<string> ExcludePatterns { get; set; } = [];
    public GitMode GitMode { get; set; } = GitMode.Auto;
    /// <summary>Branch, tag or commit to index in <see cref="GitMode.Ref"/> / <see cref="GitMode.RemoteMirror"/> modes.</summary>
    public string? GitRef { get; set; }
    /// <summary>Remote repository URL for <see cref="GitMode.RemoteMirror"/>.</summary>
    public string? RemoteUrl { get; set; }
    public KnowledgeScope Scope { get; set; } = KnowledgeScope.Local;
    public bool RespectGitIgnore { get; set; } = true;
    /// <summary>
    /// Maximum size of a file this folder indexes, in KB (1 KB to 4 GB); 0 (the default): the project's limit, else the server default.
    /// Larger files are skipped and reported (never silently); binary files are excluded by their content, not by their size.
    /// </summary>
    public int MaxFileSizeKb { get; set; }
    public DateTimeOffset? LastIndexedAt { get; set; }
    public string? LastIndexedCommit { get; set; }
    public string? LastIndexedBranch { get; set; }
}

public enum SourceKind { Documentation = 0, Code = 1, Mixed = 2 }

/// <summary>How a folder is read.</summary>
public enum GitMode
{
    /// <summary>Use the working tree through Git when the folder is a repository, the file system otherwise.</summary>
    Auto = 0,
    /// <summary>Read the working tree (includes uncommitted local changes, flagged as such).</summary>
    WorkingTree = 1,
    /// <summary>Read committed content of <see cref="SourceFolder.GitRef"/> through Git objects. Never touches the working tree.</summary>
    Ref = 2,
    /// <summary>Maintain a private bare mirror of <see cref="SourceFolder.RemoteUrl"/> inside the data directory and index a ref.</summary>
    RemoteMirror = 3,
    /// <summary>Plain file-system enumeration even inside a repository.</summary>
    None = 4,
    /// <summary>
    /// A folder on an employee's computer that the client agent uploads into a personal project (plugin API 1.9). <see cref="SourceFolder.Path"/>
    /// is empty: the files come from the server's content store, never from a server path.
    /// </summary>
    ClientSync = 5,
}

/// <summary>Distinguishes approved/central knowledge from local developer working copies.</summary>
public enum KnowledgeScope { Local = 0, Approved = 1 }
