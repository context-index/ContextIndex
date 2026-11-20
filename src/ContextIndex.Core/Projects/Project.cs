namespace ContextIndex.Core.Projects;

// SourceFolder, SourceKind, GitMode and KnowledgeScope are part of the plugin contract (source connectors and analyzers
// receive them) and live in the ContextIndex.Plugins.Sdk assembly (same namespace; this assembly forwards them).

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

public sealed class ProjectLink
{
    public string ProjectId { get; set; } = "";
    public string LinkedProjectId { get; set; } = "";
    public ProjectLinkKind Kind { get; set; } = ProjectLinkKind.DependsOn;
}

public enum IndexingMode { Inherit = 0, Manual = 1, Interval = 2, Watch = 3 }

public enum ProjectLinkKind { DependsOn = 0, SharesDatabase = 1, Related = 2 }
