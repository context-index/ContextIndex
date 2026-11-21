using ContextIndex.Core.Projects;

namespace ContextIndex.Core.Settings;

/// <summary>Administrator-editable runtime settings persisted in the database.</summary>
public sealed class SystemSettings
{
    public IndexingMode DefaultIndexingMode { get; set; } = IndexingMode.Interval;
    public int DefaultIntervalMinutes { get; set; } = 30;
    public bool IndexOnStartup { get; set; } = true;
    public int WatchDebounceSeconds { get; set; } = 5;
    public int MaxRetryAttempts { get; set; } = 3;
    /// <summary>
    /// After an embedding model has been downloaded, queue indexing runs for the projects whose embedding profile uses it and
    /// that still have chunks without vectors (projects in manual indexing mode excepted). Default: on.
    /// </summary>
    public bool AutoIndexAfterModelDownload { get; set; } = true;

    /// <summary>
    /// Share of the logical processors background indexing may use (10–100 %, default 50), shared by all indexing runs
    /// (embedding, code analysis, hashing). Search, chat and the UI are not limited.
    /// </summary>
    public int IndexingMaxCpuPercent { get; set; } = Indexing.IndexingCpuBudget.DefaultPercent;

    /// <summary>Indexed in documentation folders (plus <c>.sql</c>, treated as documented DDL).</summary>
    public List<string> DocumentationExtensions { get; set; } = [".md", ".markdown", ".txt", ".html", ".htm", ".mmd", ".mermaid", ".svg"];
    /// <summary>Indexed in code folders (plus Markdown/TXT read-me files).</summary>
    public List<string> CodeExtensions { get; set; } = [".cs", ".sql", ".dart"];
    public List<string> GlobalExcludePatterns { get; set; } =
    [
        ".git/", ".vs/", ".idea/", ".vscode/", "bin/", "obj/", "node_modules/", "packages/", ".dart_tool/", "build/",
        "dist/", "out/", "target/", "coverage/", "TestResults/", "*.min.js", "*.min.css", "*.g.cs", "*.g.i.cs",
        "*.designer.cs", "*.Designer.cs", "*.generated.cs", "*.g.dart", "*.freezed.dart", "*.mocks.dart", "*.lock",
        "package-lock.json", "pubspec.lock", "*.map",
    ];
    public int MaxFileSizeKb { get; set; } = 2048;
    public int ChunkTargetCharacters { get; set; } = 1200;
    public int ChunkMaxCharacters { get; set; } = 2400;

    public int SearchDefaultPageSize { get; set; } = 10;
    public int SearchMaxPageSize { get; set; } = 50;
    public string DefaultSearchMode { get; set; } = "hybrid";
    /// <summary>Store query text in usage metrics. Off by default for privacy; only counts and timings are kept.</summary>
    public bool RecordQueryText { get; set; }
    public int UsageRetentionDays { get; set; } = 90;
    public int AuditRetentionDays { get; set; } = 365;
    public int DiagnosticsRetentionDays { get; set; } = 30;

    public int GraphDefaultDepth { get; set; } = 3;
    public int GraphMaxDepth { get; set; } = 8;
    public int GraphDefaultNodeLimit { get; set; } = 100;
    public int GraphMaxNodeLimit { get; set; } = 1000;

    /// <summary>
    /// What happens when one project reads different worktrees or branches of the same Git repository: Automatic (default)
    /// warns in Local mode and blocks in Central mode; Warn always warns; Block rejects saving such a project and skips indexing it.
    /// </summary>
    public WorktreeMixingPolicy WorktreeMixing { get; set; } = WorktreeMixingPolicy.Automatic;

    public SystemSettings Clone()
    {
        var copy = (SystemSettings)MemberwiseClone();
        copy.DocumentationExtensions = [.. DocumentationExtensions];
        copy.CodeExtensions = [.. CodeExtensions];
        copy.GlobalExcludePatterns = [.. GlobalExcludePatterns];
        return copy;
    }
}

/// <summary>Key/value persisted settings row.</summary>
public sealed class SettingEntry
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? UpdatedBy { get; set; }
}

/// <summary>Handling of projects whose folders are different worktrees or branches of one Git repository.</summary>
public enum WorktreeMixingPolicy
{
    /// <summary>Warn in Local mode, block in Central mode.</summary>
    Automatic = 0,
    /// <summary>Allow and warn (diagnostic and project page alert).</summary>
    Warn = 1,
    /// <summary>Reject saving such a project configuration and skip indexing existing ones with an error diagnostic.</summary>
    Block = 2,
}

public enum DeploymentMode
{
    /// <summary>Single machine; binds to loopback only.</summary>
    Local = 0,
    /// <summary>Shared team server behind TLS; RBAC, OIDC and remote MCP enabled.</summary>
    Central = 1,
}
