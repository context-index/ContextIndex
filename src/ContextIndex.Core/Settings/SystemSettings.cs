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
    public const int CurrentDefaultsRevision = 5;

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
    public int MaxFileSizeKb { get; set; } = 2048;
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
    /// <summary>Store query text in usage metrics. Off by default for privacy; only counts and timings are kept.</summary>
    public bool RecordQueryText { get; set; }
    public int UsageRetentionDays { get; set; } = 90;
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
