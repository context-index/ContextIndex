// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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

    // ------------------------------------------------------------------ resource limits (Resources.ResourceLimits; docs: "Resource limits")
    // General hardware settings (a limit per device: the CPU, each GPU and NPU; default 80 %) → feature → model (ModelResourceLimits) → project
    // (Project.GpuLimitPercent / CpuLimitPercent): the most specific wins. 10-100 %; 100 % = no limit; above 80 % is allowed and warned about.

    /// <summary>
    /// GPU limit of every feature (system default, 10-100 %, default 80): the share of time ContextIndex's own work may keep a GPU or NPU busy.
    /// ContextIndex pauses between embedding batches and chat tokens to stay below it; other applications' GPU use is not limited.
    /// </summary>
    public int GpuLimitPercent { get; set; } = Resources.ResourceLimits.DefaultGpuPercent;

    /// <summary>
    /// The CPU's general limit (10-100 %, default 80), for every feature and model without its own value: the share of the logical processors their
    /// worker threads may keep busy; below 100 % one processor always stays free. Indexing has its own value (<see cref="IndexingMaxCpuPercent"/>).
    /// </summary>
    public int CpuLimitPercent { get; set; } = Resources.ResourceLimits.DefaultCpuPercent;

    /// <summary>
    /// Background work (indexing, embedding of passages) runs at below-normal CPU priority, and on Windows ContextIndex's GPU work is scheduled
    /// below normal, so the desktop and other applications go first. Default on.
    /// </summary>
    public bool BackgroundPriority { get; set; } = true;

    /// <summary>GPU limit of embedding passages (indexing runs, vector-space builds); null: the system default.</summary>
    public int? EmbeddingGpuLimitPercent { get; set; }

    /// <summary>CPU limit of embedding passages on the CPU (embedding workers; the indexing CPU budget applies on top); null: the system default.</summary>
    public int? EmbeddingCpuLimitPercent { get; set; }

    /// <summary>GPU limit of chat answers of the local chat models; null: the system default.</summary>
    public int? ChatGpuLimitPercent { get; set; }

    /// <summary>CPU limit of chat answers (generation threads of the local chat models); null: the system default.</summary>
    public int? ChatCpuLimitPercent { get; set; }

    /// <summary>
    /// The general limit of individual GPUs and NPUs (at most 32; a device without one has <see cref="GpuLimitPercent"/>). A feature's, a model's
    /// or a project's limit takes precedence.
    /// </summary>
    public List<Resources.GpuDeviceLimit> GpuDeviceLimits { get; set; } = [];

    /// <summary>
    /// Models compatible with the NPU use it by default (default off). Only effective on a computer with an NPU and for models whose runtime can
    /// run on it; a model's custom settings can switch it off (or on) for that model.
    /// </summary>
    public bool UseNpu { get; set; }

    /// <summary>The custom hardware settings of individual chat and embedding models (at most 200): limits per device and NPU use.</summary>
    public List<Resources.ModelResourceLimit> ModelResourceLimits { get; set; } = [];

    // ------------------------------------------------------------------ indexing pipeline (docs/EMBEDDINGS.md, "Indexing pipeline")
    // 0 means "automatic" for every count below: the defaults adapt to the machine (cores, CPU budget, memory) and stay within
    // IndexingMaxCpuPercent. Every change is audited (settings.updated) like the other settings.

    /// <summary>
    /// Parse workers of the file stage: changed files are read, analyzed and chunked in parallel, and one writer per project database stores
    /// them in order (the result is identical to a sequential run). 0 (default) = automatic: the indexing CPU budget's threads, at most 8.
    /// Range 0-64; the CPU budget always applies on top.
    /// </summary>
    public int IndexingParseWorkers { get; set; }

    /// <summary>Documents per write transaction of the project's writer. 0 (default) = automatic (64). Range 0-1000.</summary>
    public int IndexingWriteBatchSize { get; set; }

    /// <summary>Seconds between the progress updates a running run writes to its row (pages, API and CLI read them). Range 2-300, default 10.</summary>
    public int IndexingProgressPersistSeconds { get; set; } = 10;

    /// <summary>When embedding starts within a run (<see cref="EmbeddingOverlapMode"/>). Default: automatic.</summary>
    public EmbeddingOverlapMode EmbeddingOverlap { get; set; } = EmbeddingOverlapMode.Automatic;

    /// <summary>Texts per embedding call. 0 (default) = automatic: the model's preferred batch size. Range 0-1024.</summary>
    public int EmbeddingBatchSize { get; set; }

    /// <summary>Batches fetched and prepared ahead of the model, so it never waits for the database. 0 (default) = automatic (4). Range 0-64.</summary>
    public int EmbeddingQueueDepth { get; set; }

    /// <summary>
    /// Model sessions per device (batches computed at the same time on one GPU, or in flight for the CPU and servers). 0 (default) = automatic:
    /// chosen from the free memory between <see cref="EmbeddingSessionsMin"/> and <see cref="EmbeddingSessionsMax"/>. Range 0-16.
    /// </summary>
    public int EmbeddingSessionsPerDevice { get; set; }

    /// <summary>Lower bound of the automatic session count (1-16, default 1).</summary>
    public int EmbeddingSessionsMin { get; set; } = 1;

    /// <summary>Upper bound of the automatic session count (1-16, default 4).</summary>
    public int EmbeddingSessionsMax { get; set; } = 4;

    /// <summary>
    /// How embedding batches are distributed over the model's sessions and devices: <see cref="DefaultEmbeddingScheduler"/> (the built-in
    /// queue) or the id of a scheduler contributed by a licensed plugin (capability <c>indexing-engine</c>). An unknown, inactive or unlicensed
    /// scheduler falls back to the built-in one (audited).
    /// </summary>
    public string EmbeddingScheduler { get; set; } = DefaultEmbeddingScheduler;

    /// <summary>The built-in embedding scheduler.</summary>
    public const string DefaultEmbeddingScheduler = "core.default";

    /// <summary>
    /// Opt-in, off by default: in huge projects (at least <see cref="EmbeddingSkipMinChunks"/> chunks) chunks of test and generated folders
    /// (<see cref="EmbeddingSkipFolders"/>) get no vectors. Nothing is dropped: the files stay indexed, keyword-searchable and in the knowledge
    /// graph; only semantic (vector) search does not find them. Turning it off embeds them in the next run.
    /// </summary>
    public bool EmbeddingSkipTestAndGeneratedFolders { get; set; }

    /// <summary>Projects with fewer chunks are always embedded completely (default 100,000; range 0-100,000,000).</summary>
    public int EmbeddingSkipMinChunks { get; set; } = 100_000;

    /// <summary>
    /// Embedding cost control for very large files: chunks of one file beyond this many get no vector (they stay in the keyword index, so
    /// hybrid and keyword search still find text anywhere in the file; only semantic search covers the first part). Default 20,000 chunks
    /// (about 24 MB of prose; on a CPU some minutes of embedding, on a GPU well under a minute); 0 = no limit; range 0-10,000,000. Every
    /// file it applies to is reported as a diagnostic of its run.
    /// </summary>
    public int EmbeddingMaxChunksPerFile { get; set; } = DefaultEmbeddingMaxChunksPerFile;

    public const int DefaultEmbeddingMaxChunksPerFile = 20_000;

    /// <summary>Folder names (any depth, exact name) whose chunks the opt-in above leaves without vectors.</summary>
    public List<string> EmbeddingSkipFolders { get; set; } = [.. DefaultEmbeddingSkipFolders];

    /// <summary>Default of <see cref="EmbeddingSkipFolders"/>.</summary>
    public static readonly IReadOnlyList<string> DefaultEmbeddingSkipFolders =
        ["test", "tests", "testing", "__tests__", "spec", "specs", "testdata", "TestData", "generated", "Generated"];

    /// <summary>
    /// PostgreSQL: the approximate (HNSW) vector index of a model is built after the first bulk load of vectors instead of being updated with
    /// every insert; until it exists searches are exact (correct, slower on large projects) and the run shows "Building vector index".
    /// Later (incremental) inserts update the index. Default on.
    /// </summary>
    public bool VectorIndexDeferredBuild { get; set; } = true;

    /// <summary>A load of at least this many new vectors defers the index build (smaller loads create it at once). Range 0-10,000,000, default 20,000.</summary>
    public int VectorIndexDeferMinVectors { get; set; } = 20_000;

    /// <summary>PostgreSQL <c>maintenance_work_mem</c> for building a vector index, in MB (64-65,536, default 512).</summary>
    public int VectorIndexBuildMemoryMb { get; set; } = 512;

    // ------------------------------------------------------------------ attachments (docs: "Attachments", Indexing.AttachmentFormats)
    // PDF, Word, PowerPoint, Excel and image files in documentation and mixed folders are indexed as attachments: their text with page, slide or
    // sheet anchors, images with their metadata (no text recognition yet). Every change is audited (settings.updated) like the other settings.

    /// <summary>Index attachments at all (default on). Off: no attachment is indexed; indexed ones are removed by the next run.</summary>
    public bool AttachmentsEnabled { get; set; } = true;
    /// <summary>PDF files: the text of every page (default on).</summary>
    public bool AttachmentPdfEnabled { get; set; } = true;
    /// <summary>Largest PDF file indexed, in MB (1-4096, default 100).</summary>
    public int AttachmentPdfMaxMb { get; set; } = 100;
    /// <summary>
    /// PDF files are read by the PDF reader of ContextIndex Engine, in helper processes with limits for memory, time, pages and text (one helper
    /// reads up to 100 indexed files; a chat upload gets a helper of its own), so a hostile file cannot end the server (default on; settings stored
    /// without the value get it too). Off: the previous in-process reader, kept for one release (without that isolation; docs: "Attachments").
    /// Chat uploads always use the engine's reader. A change reads every indexed PDF file again once.
    /// </summary>
    public bool AttachmentPdfEngineReader { get; set; } = true;
    /// <summary>Word files (.docx): paragraphs, headings and tables (default on).</summary>
    public bool AttachmentWordEnabled { get; set; } = true;
    /// <summary>Largest Word file indexed, in MB (1-4096, default 50).</summary>
    public int AttachmentWordMaxMb { get; set; } = 50;
    /// <summary>PowerPoint files (.pptx): the text and notes of every slide (default on).</summary>
    public bool AttachmentPowerPointEnabled { get; set; } = true;
    /// <summary>Largest PowerPoint file indexed, in MB (1-4096, default 200: presentations carry pictures).</summary>
    public int AttachmentPowerPointMaxMb { get; set; } = 200;
    /// <summary>Excel files (.xlsx): the cells of every sheet as rows (default on).</summary>
    public bool AttachmentExcelEnabled { get; set; } = true;
    /// <summary>Largest Excel file indexed, in MB (1-4096, default 50).</summary>
    public int AttachmentExcelMaxMb { get; set; } = 50;
    /// <summary>
    /// Word, PowerPoint and Excel files are read by the readers of ContextIndex Engine, which stream them with limits for nesting, text and unpacked
    /// size (default on; settings stored without the value get it too). Off: the previous reader (Open XML SDK), kept for one release (docs:
    /// "Attachments"). Chat uploads always use the engine's reader. A change reads every indexed Word, PowerPoint and Excel file again once.
    /// </summary>
    public bool AttachmentOfficeEngineReader { get; set; } = true;
    /// <summary>Images (.png, .jpg, .jpeg, .gif, .webp, .bmp): file name, size, dimensions and the alt texts of the documents that show them (default on).</summary>
    public bool AttachmentImagesEnabled { get; set; } = true;
    /// <summary>Largest image indexed, in MB (1-4096, default 25).</summary>
    public int AttachmentImageMaxMb { get; set; } = 25;
    /// <summary>Also index attachments in code folders without their own extension list (default off: icons and assets of applications).</summary>
    public bool AttachmentsInCodeFolders { get; set; }
    /// <summary>Seconds the text extraction of one attachment may take (10-1800, default 120); a slower file is skipped as unreadable.</summary>
    public int AttachmentTimeoutSeconds { get; set; } = 120;
    /// <summary>Minutes a download link of an attachment stays valid (1-60, default 10). Every link issued is audited.</summary>
    public int AttachmentLinkMinutes { get; set; } = 10;

    /// <summary>Indexed in documentation folders (plus <c>.sql</c>, treated as documented DDL).</summary>
    public List<string> DocumentationExtensions { get; set; } = [".md", ".markdown", ".txt", ".html", ".htm", ".mmd", ".mermaid", ".svg"];
    /// <summary>
    /// Indexed in code folders (plus Markdown/TXT read-me files). Besides these extensions, code and mixed folders without
    /// their own extension list index well-known build files (<c>Dockerfile</c>, <c>Makefile</c>, ...) and extensionless
    /// scripts in <c>scripts/</c> directories (see <see cref="Text.SourceLanguages"/>).
    /// </summary>
    public List<string> CodeExtensions { get; set; } = [.. LegacyCodeExtensions, .. Text.SourceLanguages.GenericCodeExtensions];
    public List<string> GlobalExcludePatterns { get; set; } = [.. LegacyExcludePatterns, .. LanguageSupportExcludePatterns];

    /// <summary>
    /// Revision of the built-in defaults the stored settings were last upgraded to (<see cref="UpgradeDefaults"/>); 0 for
    /// settings saved by versions before the language support.
    /// </summary>
    public int DefaultsRevision { get; set; }

    /// <summary>Current revision of the built-in defaults.</summary>
    public const int CurrentDefaultsRevision = 6;

    /// <summary>Extensions of the languages added in defaults revision 5 (Haskell and Julia, analyzed with Tree-sitter).</summary>
    public static readonly IReadOnlyList<string> RevisionFiveCodeExtensions = [".hs", ".jl"];

    /// <summary>The exclusion of every <c>packages/</c> folder in the defaults up to revision 2 (replaced in revision 3).</summary>
    public const string LegacyPackagesPattern = "packages/";

    /// <summary>
    /// The package folders of the legacy NuGet <c>packages/</c> folder (packages.config restore), at any depth. NuGet names each
    /// one <c>&lt;Id&gt;.&lt;Version&gt;</c> with a version of at least two numeric parts (<c>Newtonsoft.Json.13.0.1</c>,
    /// <c>jQuery.3.7.1</c>, <c>Foo.1.0.0-beta1</c>), so a child of <c>packages/</c> whose name has two dot-digit groups is one.
    /// Monorepo workspace members in <c>packages/*</c> (npm, pnpm, Yarn, Lerna, Turborepo, Melos: <c>packages/ui</c>,
    /// <c>packages/core</c>) are indexed. A path pattern rather than a look at the folder contents, so the file system, Git working
    /// tree and Git ref connectors and the file watcher (which only see paths) all decide alike.
    /// </summary>
    public const string NuGetPackageFoldersPattern = "**/packages/*.[0-9]*.[0-9]*/";

    private static readonly string[] LegacyCodeExtensions = [".cs", ".sql", ".dart"];

    private static readonly string[] LegacyExcludePatterns =
    [
        ".git/", ".vs/", ".idea/", ".vscode/", "bin/", "obj/", "node_modules/", NuGetPackageFoldersPattern, ".dart_tool/", "build/",
        "dist/", "out/", "target/", "coverage/", "TestResults/", "*.min.js", "*.min.css", "*.g.cs", "*.g.i.cs",
        "*.designer.cs", "*.Designer.cs", "*.generated.cs", "*.g.dart", "*.freezed.dart", "*.mocks.dart", "*.lock",
        "package-lock.json", "pubspec.lock", "*.map",
    ];

    /// <summary>Dependency, cache and generated files of the languages added in defaults revision 1.</summary>
    private static readonly string[] LanguageSupportExcludePatterns =
    [
        "__pycache__/", ".venv/", "venv/", ".tox/", ".mypy_cache/", ".pytest_cache/", "*.egg-info/", ".next/", ".nuxt/",
        ".svelte-kit/", ".turbo/", ".parcel-cache/", ".gradle/", ".terraform/", "vendor/", "Pods/", "*.bundle.js",
        "*.chunk.js", "*.pb.go", "*_pb2.py", "*_pb2_grpc.py", "pnpm-lock.yaml", "go.sum",
    ];

    /// <summary>The default exclusion list of revisions 1 and 2 (with <see cref="LegacyPackagesPattern"/>).</summary>
    private static readonly IReadOnlySet<string> RevisionTwoExcludePatterns = new HashSet<string>(
        LegacyExcludePatterns.Select(p => p == NuGetPackageFoldersPattern ? LegacyPackagesPattern : p).Concat(LanguageSupportExcludePatterns),
        StringComparer.Ordinal);

    /// <summary>
    /// Brings settings stored by an earlier version up to the current built-in defaults. Revision 1 (language support) adds
    /// the new code extensions and exclusion patterns to the stored lists, revision 2 (project structure) the build manifests,
    /// revision 3 narrows <see cref="LegacyPackagesPattern"/> to <see cref="NuGetPackageFoldersPattern"/> in an exclusion list that is
    /// still exactly the previous default (a list an administrator changed in any way is kept as it is), revision 4 adds the Haskell
    /// and Julia extensions. Values an administrator chose are kept and nothing they added is removed; idempotent.
    /// </summary>
    public SystemSettings UpgradeDefaults()
    {
        if (DefaultsRevision < 1)
        {
            AddMissing(CodeExtensions, Text.SourceLanguages.GenericCodeExtensions);
            AddMissing(GlobalExcludePatterns, LanguageSupportExcludePatterns);
        }
        // Revision 2 (project structure): build manifests (.csproj, .sln, .slnx, .props, ...) are indexed in code folders.
        if (DefaultsRevision < 2) AddMissing(CodeExtensions, Text.SourceLanguages.BuildManifestExtensions);
        // Revision 3: "packages/" also hid monorepo workspaces (packages/*); only the legacy NuGet package folders stay excluded.
        if (DefaultsRevision < 3 && RevisionTwoExcludePatterns.SetEquals(GlobalExcludePatterns))
        {
            var index = GlobalExcludePatterns.IndexOf(LegacyPackagesPattern);
            GlobalExcludePatterns.RemoveAll(p => p == LegacyPackagesPattern);
            GlobalExcludePatterns.Insert(Math.Min(index, GlobalExcludePatterns.Count), NuGetPackageFoldersPattern);
        }
        // Revision 4: audit entries are never deleted automatically unless an administrator turns the cleanup on (with a second
        // confirmation); the earlier default of 365 days was not such a choice.
        if (DefaultsRevision < 4) AuditRetentionDays = 0;
        // Revision 5: Haskell (.hs) and Julia (.jl) source files.
        if (DefaultsRevision < 5) AddMissing(CodeExtensions, RevisionFiveCodeExtensions);
        // Revision 6 (large files): the maximum file size of 2 MB skipped large handbooks, evidence and data files; the new default is 256 MB
        // (files above 16 MB are streamed). A value an administrator chose is kept.
        if (DefaultsRevision < 6 && MaxFileSizeKb == Indexing.FileSizeLimits.LegacyDefaultKb) MaxFileSizeKb = Indexing.FileSizeLimits.DefaultKb;
        DefaultsRevision = Math.Max(DefaultsRevision, CurrentDefaultsRevision);
        return this;

        static void AddMissing(List<string> target, IEnumerable<string> values)
        {
            var present = new HashSet<string>(target, StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                if (present.Add(value)) target.Add(value);
            }
        }
    }
    /// <summary>
    /// Server default of the maximum size of an indexed file, in KB (1 KB to 4 GB, default 256 MB); projects and source folders may set their
    /// own (<see cref="Indexing.FileSizeLimits"/>). Larger files are skipped and reported in the run's diagnostics.
    /// </summary>
    public int MaxFileSizeKb { get; set; } = Indexing.FileSizeLimits.DefaultKb;
    public int ChunkTargetCharacters { get; set; } = 1200;
    public int ChunkMaxCharacters { get; set; } = 2400;

    public int SearchDefaultPageSize { get; set; } = 10;
    public int SearchMaxPageSize { get; set; } = 50;
    public string DefaultSearchMode { get; set; } = "hybrid";
    /// <summary>
    /// Mild ranking prior against test files: when a search names a symbol that a source file among the results defines, results in test
    /// files (tests/, *Tests.cs, *_test.go, test_*.py, *.spec.ts, ...) score this many percent lower, so the definition ranks above the
    /// tests that use it. Queries about tests are not affected; 0 turns it off. Range 0-50, default 10.
    /// </summary>
    public int SearchTestFilePenaltyPercent { get; set; } = 10;
    /// <summary>
    /// The leading results a search reranker (extension point <c>search-reranker</c>) re-orders after reciprocal-rank fusion; the results
    /// after them keep the fused order. Range 2-200, default 50. Used only while a reranker is selected.
    /// </summary>
    public int SearchRerankTopK { get; set; } = Plugins.SearchRerankLimits.DefaultTopK;
    /// <summary>
    /// The time limit of a search reranker's answer in milliseconds; when it is over, the search answers in the fused order (a fallback).
    /// Range 50-30000, default 1500.
    /// </summary>
    public int SearchRerankTimeoutMs { get; set; } = Plugins.SearchRerankLimits.DefaultTimeoutMs;
    /// <summary>Store query text in usage metrics. Off by default for privacy; only counts and timings are kept.</summary>
    public bool RecordQueryText { get; set; }
    public int UsageRetentionDays { get; set; } = 90;
    /// <summary>
    /// Collect the token analytics: per search, MCP tool call, chat answer and context-returning API call the counts only (tokens returned, the
    /// estimated tokens without the index, results, duration, project, user and client), never a query, a passage or a file name. On by
    /// default; turning it off stops new records at once (the kept data stay until deleted). Changes are audited (settings.updated).
    /// </summary>
    public bool TokenAnalyticsEnabled { get; set; } = true;
    /// <summary>Days the raw token analytics records are kept (7-3650, default 90); their daily rollups stay until an administrator deletes them.</summary>
    public int TokenAnalyticsRawRetentionDays { get; set; } = 90;
    /// <summary>
    /// Days after which audit entries are deleted by the daily maintenance; 0 (the default) keeps them forever. Turning the cleanup on
    /// or shortening it needs a second confirmation and is audited (settings.updated), every cleanup as well (audit.purged).
    /// </summary>
    public int AuditRetentionDays { get; set; }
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
        copy.EmbeddingSkipFolders = [.. EmbeddingSkipFolders];
        copy.GpuDeviceLimits = GpuDeviceLimits.Select(d => d with { }).ToList();
        copy.ModelResourceLimits = ModelResourceLimits.Select(m => m.Copy()).ToList();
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

/// <summary>When the embedding stage of a run starts.</summary>
public enum EmbeddingOverlapMode
{
    /// <summary>
    /// Overlaps corpus analysis and linking always; overlaps the file stage too when the model runs on a GPU or a server (on the CPU the
    /// file stage finishes first, so keyword search and the graph are ready early, and embedding then gets the whole CPU budget).
    /// </summary>
    Automatic = 0,
    /// <summary>Starts as soon as the first chunks are stored.</summary>
    Overlap = 1,
    /// <summary>Starts after the file stage (still overlapping corpus analysis and linking).</summary>
    AfterFiles = 2,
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
