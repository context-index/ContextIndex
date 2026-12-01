// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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

    // Per-project overrides of the indexing pipeline's parallelism (null: the global setting under Administration > Settings; 0: automatic).
    /// <summary>Parse workers of this project's runs (0-64; null: global).</summary>
    public int? IndexingParseWorkers { get; set; }
    /// <summary>Model sessions per device for this project's embedding (0-16; null: global).</summary>
    public int? EmbeddingSessionsPerDevice { get; set; }
    /// <summary>Texts per embedding batch (0-1024; null: global).</summary>
    public int? EmbeddingBatchSize { get; set; }
    /// <summary>Embedding batches prepared ahead (0-64; null: global).</summary>
    public int? EmbeddingQueueDepth { get; set; }
    /// <summary>
    /// GPU limit of this project's indexing runs (embedding passages; 10-100 %, 100 = no limit; null: the Embedding feature's or the system's
    /// limit). A per-device limit still caps it.
    /// </summary>
    public int? GpuLimitPercent { get; set; }
    /// <summary>
    /// CPU limit of this project's indexing runs (parse and embedding workers; 10-100 %; null: the feature limits). It lowers this project's
    /// share; the Indexing CPU limit shared by all runs still applies.
    /// </summary>
    public int? CpuLimitPercent { get; set; }
    /// <summary>
    /// Maximum size of a file this project indexes, in KB (1 KB to 4 GB; null: the server default). A source folder's own limit
    /// (<see cref="SourceFolder.MaxFileSizeKb"/>) wins (<see cref="Indexing.FileSizeLimits"/>).
    /// </summary>
    public int? MaxFileSizeKb { get; set; }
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
