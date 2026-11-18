namespace ContextIndex.Core.Projects;

/// <summary>A logical application or knowledge area. Owns any number of read-only source folders.</summary>
public sealed class Project
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>Scheduling for this project; <see cref="IndexingMode.Inherit"/> uses the system default.</summary>
    public IndexingMode IndexingMode { get; set; } = IndexingMode.Inherit;
    public int? IntervalMinutes { get; set; }
    /// <summary>Per-project embedding profile override; null uses the global default profile.</summary>
    public string? EmbeddingProfileId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<SourceFolder> Folders { get; set; } = [];
    public List<ProjectLink> Links { get; set; } = [];
}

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
    public int MaxFileSizeKb { get; set; } = 2048;
    public DateTimeOffset? LastIndexedAt { get; set; }
    public string? LastIndexedCommit { get; set; }
    public string? LastIndexedBranch { get; set; }
}

public sealed class ProjectLink
{
    public string ProjectId { get; set; } = "";
    public string LinkedProjectId { get; set; } = "";
    public ProjectLinkKind Kind { get; set; } = ProjectLinkKind.DependsOn;
}

public enum SourceKind { Documentation = 0, Code = 1, Mixed = 2 }

public enum IndexingMode { Inherit = 0, Manual = 1, Interval = 2, Watch = 3 }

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
}

/// <summary>Distinguishes approved/central knowledge from local developer working copies.</summary>
public enum KnowledgeScope { Local = 0, Approved = 1 }

public enum ProjectLinkKind { DependsOn = 0, SharesDatabase = 1, Related = 2 }
