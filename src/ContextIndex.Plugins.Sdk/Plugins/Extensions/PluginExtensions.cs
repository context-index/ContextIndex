// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// The additive revisions of plugin API 1 (<see cref="PluginSdk.ApiMinorVersion"/> is <see cref="Current"/>). One constant per revision so that
/// branches adding contracts agree on the numbers: a revision that is reserved here is not offered until its contracts are merged.
/// </summary>
public static class PluginApiRevisions
{
    /// <summary>1.0: analyzers, diagram parsers, fragment analyzers, source connectors, embedding providers, host services.</summary>
    public const int Initial = 0;

    /// <summary>1.1: the <c>model-placement</c> capability (where local chat models run).</summary>
    public const int ModelPlacement = 1;

    /// <summary>1.2: the <c>indexing-engine</c> and <c>embedding-placement</c> capabilities.</summary>
    public const int IndexingEngineAndEmbeddingPlacement = 2;

    /// <summary>
    /// 1.3: the generic extension points (<see cref="PluginExtensionPoints"/>, <see cref="IPluginRegistration.AddExtension"/>) and the licence
    /// format v2 of the host services. Both ship in the same revision.
    /// </summary>
    public const int ExtensionPoints = 3;

    /// <summary>1.4 (reserved, not offered yet): repository connectors. A 1.5 host accepts manifests that ask for 1.4; it has no capability of its own.</summary>
    public const int RepositoryConnectors = 4;

    /// <summary>
    /// 1.5: attachments. The <c>binary-analyzer</c> capability (<see cref="IBinaryContentAnalyzer"/>: PDF, Office files, images analyzed from
    /// their bytes) and the <c>attachment-text</c> capability (<see cref="IAttachmentTextContributor"/>: text recognition such as OCR added to
    /// attachments). Both are registered with <see cref="IPluginRegistration.AddContentAnalyzer"/>; a host older than 1.5 refuses such plugins.
    /// </summary>
    public const int Attachments = 5;

    /// <summary>
    /// 1.6: the <c>search-reranker</c> extension point (<see cref="ISearchReranker"/>: re-orders the leading search results after reciprocal-rank
    /// fusion). Revision 1.6 also carries the other extension points added with it; a host older than 1.6 refuses such plugins.
    /// </summary>
    public const int SearchReranker = 6;

    /// <summary>
    /// 1.6: the plugin data store of the host services (<see cref="IPluginHost.DataStore"/>, <see cref="IPluginDataStore"/>): versioned entries per
    /// plugin and per project with quota, retention, export and audit. It needs no capability; a plugin that uses it declares 1.6 (an older host
    /// throws <see cref="NotSupportedException"/>). Other 1.6 contracts ship in the same revision.
    /// </summary>
    public const int DataStore = 6;

    /// <summary>
    /// 1.6: declared permissions (<see cref="PluginManifest.Permissions"/>: network hosts, credentials, other sensitive capabilities) that an
    /// administrator approves, with the host services that apply them (<see cref="IPluginHost.CreateHttpClient"/>, <see cref="IPluginHost.Credentials"/>,
    /// <see cref="IPluginHost.Permissions"/>). Revision 1.6 is shared with the other contracts that ship in the same release.
    /// </summary>
    public const int Permissions = 6;

    /// <summary>
    /// 1.6: UI contribution points (the <c>ui-contributions</c> extension point, <see cref="IUiContributionProvider"/>: plugin pages, sections
    /// and cards at named slots, top-bar items, settings sections and themes). Other contracts of the same release share this revision.
    /// </summary>
    public const int UiContributions = 6;

    /// <summary>
    /// 1.6: the plugins' own notification types (the <c>notification-types</c> extension point, <see cref="INotificationTypeProvider"/>), raised
    /// through <see cref="IPluginNotifications"/> and delivered through the host's channels. Shares the revision with the other 1.6 contracts.
    /// </summary>
    public const int NotificationTypes = 6;

    /// <summary>
    /// 1.6: the token analytics data of the <c>savings-report</c> extension point (<see cref="ITokenAnalyticsReader"/> through
    /// <see cref="ISavingsReportProvider.AttachTokenAnalytics"/>). Shares the revision with the other 1.6 contracts.
    /// </summary>
    public const int TokenAnalytics = 6;

    /// <summary>
    /// 1.6: the manifest member <c>hostVersion</c> (<see cref="PluginManifest.HostVersion"/>): the exact ContextIndex version a first-party package
    /// was built for (version lockstep). The other 1.6 contracts ship in the same revision.
    /// </summary>
    public const int HostVersionLockstep = 6;

    /// <summary>
    /// 1.6: the plugin usage channel (<see cref="IPluginHost.Usage"/>, <see cref="IPluginUsage"/>) and the manifest member <c>usageMeters</c>
    /// (<see cref="PluginManifest.UsageMeters"/>): a plugin's own meters for the anonymous usage statistics. The other 1.6 contracts ship in the
    /// same revision.
    /// </summary>
    public const int UsageMeters = 6;

    /// <summary>
    /// The newest revision this SDK offers, 1.10 (<see cref="ChatAttachments"/>; 1.9 added <see cref="ClientSyncGitMode"/>; 1.8 added
    /// <see cref="LinkedProjectKeyLookup"/> and <see cref="ProjectLinks"/>; 1.7 added <see cref="ExplicitRelationTargetProject"/>,
    /// <see cref="ConditionalDataDelete"/> and <see cref="UiLiveProjectState"/>).
    /// </summary>
    public const int Current = ChatAttachments;

    /// <summary>1.10: the <c>chat-attachments</c> extension point (<see cref="IChatAttachmentHandler"/>: images and files in the AI chat).</summary>
    public const int ChatAttachments = 10;

    /// <summary>
    /// 1.9: the Git mode <see cref="ContextIndex.Core.Projects.GitMode.ClientSync"/> (a folder of a personal project whose files a client agent
    /// uploads; the server never reads a path for it). Connectors and plugins that switch over <c>GitMode</c> treat an unknown value as "not
    /// mine": a plugin of an older revision keeps working and simply never handles such a folder.
    /// </summary>
    public const int ClientSyncGitMode = 9;

    /// <summary>
    /// 1.8: analyzers ask whether keys exist in a project linked from the analyzed project (<see cref="ILinkedProjects.LookupKeysAsync"/> on
    /// <see cref="AnalysisContext.LinkedProjects"/> and <see cref="CorpusContext.LinkedProjects"/>).
    /// </summary>
    public const int LinkedProjectKeyLookup = 8;

    /// <summary>
    /// 1.8: a plugin reads the links of the project it runs for (<see cref="ILinkedProjects.Links"/> and <see cref="UiRequest.GetProjectLinksAsync"/>):
    /// the other project, the link kind and the direction. Never the links of another project.
    /// </summary>
    public const int ProjectLinks = 8;

    /// <summary>1.7: analyzers can name a linked project as the target of an extracted relation.</summary>
    public const int ExplicitRelationTargetProject = 7;

    /// <summary>1.7 gives plugin UI callbacks read-only project state through <see cref="UiRequest.GetProjectsAsync"/>.</summary>
    public const int UiLiveProjectState = 7;

    /// <summary>1.7: <see cref="IPluginDataStore.DeleteAsync"/> atomically deletes the expected version and reports a missing entry separately.</summary>
    public const int ConditionalDataDelete = 7;
}

/// <summary>
/// A contribution to one of the generic extension points of plugin API 1.3 (<see cref="PluginExtensionPoints"/>). A plugin registers it with
/// <see cref="IPluginRegistration.AddExtension"/>; the host files it under every extension point whose contract it implements, and the
/// manifest must declare those extension points as capabilities. Nothing a plugin registers is used until an administrator selects it
/// (Administration → Plugins → Extension points): without a plugin, or without a selection, ContextIndex behaves exactly as before.
/// </summary>
public interface IPluginExtension
{
    /// <summary>Stable id within the plugin (lower-case letters and digits separated by '.', '-' or '/', at most 80 characters).</summary>
    string Id { get; }

    /// <summary>Name shown to administrators.</summary>
    string DisplayName { get; }

    /// <summary>
    /// The version of the extension point contract the extension implements (1 to the point's <see cref="PluginExtensionPoint.ContractVersion"/>).
    /// </summary>
    int ContractVersion => 1;
}

/// <summary>How many contributions of one extension point can be active at the same time.</summary>
public enum ExtensionCardinality
{
    /// <summary>At most one (a selected contribution replaces the built-in behaviour).</summary>
    Single,

    /// <summary>Any number (every enabled contribution is used; for example MCP tools or run observers).</summary>
    Multiple,
}

/// <summary>An extension point: the capability name in the manifest, the contract type and the rules of its selection.</summary>
/// <param name="Name">The capability name (manifest) and the id in the administration API.</param>
/// <param name="Contract">The interface an extension implements.</param>
/// <param name="ContractVersion">The newest contract version this host implements.</param>
/// <param name="Cardinality">One active contribution or several.</param>
/// <param name="ProjectScoped">The selection can differ per project (a project selection overrides the global one).</param>
/// <param name="LicenseFeature">
/// The feature name a licence lists for this extension point. A plugin that reports a licence status must report a usable one; when its
/// licence lists features, this one must be among them. Otherwise the host falls back to the built-in behaviour without an error.
/// </param>
/// <param name="Default">What the host does without a contribution (English, for the documentation and the administration page).</param>
public sealed record PluginExtensionPoint(string Name, Type Contract, int ContractVersion, ExtensionCardinality Cardinality, bool ProjectScoped,
    string LicenseFeature, string Default)
{
    /// <summary>
    /// Further licence features that allow the point (a point several plugins with their own licences contribute to, such as the acceleration packs
    /// of each vendor): a licence that lists features must list <see cref="LicenseFeature"/> or one of these.
    /// </summary>
    public IReadOnlyList<string> AlternativeLicenseFeatures { get; init; } = [];

    /// <summary>
    /// The plugin API revision that introduced the point (<see cref="PluginApiRevisions"/>; the points of plugin API 1.3 by default): a manifest
    /// that declares the point's capability must ask for this revision at least.
    /// </summary>
    public int Revision { get; init; } = PluginApiRevisions.ExtensionPoints;

    /// <summary>
    /// The point's contributions belong to many separate plugins (each with its own licence features): a usable licence is enough, and
    /// the host asks the contribution itself whether it is available (<see cref="IUiContributionProvider.GetAvailabilityAsync"/>).
    /// </summary>
    public bool AnyLicenseFeature { get; init; }

    /// <summary>Whether a licence's feature list allows this point.</summary>
    public bool AllowsFeature(IEnumerable<string> features) => AnyLicenseFeature ||
        features.Any(f => string.Equals(f, LicenseFeature, StringComparison.Ordinal) || AlternativeLicenseFeatures.Contains(f, StringComparer.Ordinal));
}

/// <summary>
/// The extension points of plugin API 1.3. Each is a manifest capability of revision <see cref="PluginApiRevisions.ExtensionPoints"/> and an
/// interface deriving from <see cref="IPluginExtension"/>.
/// </summary>
public static partial class PluginExtensionPoints
{
    /// <summary>MCP tools contributed by a plugin, including tools that change state (<see cref="IMcpToolProvider"/>).</summary>
    public const string McpTools = "mcp-tools";

    /// <summary>Builds a new vector space of a project in the background (<see cref="IVectorSpaceBuilder"/>).</summary>
    public const string VectorSpaceBuilder = "vector-space-builder";

    /// <summary>A content-addressed embedding cache consulted before embedding (<see cref="IEmbeddingCacheProvider"/>).</summary>
    public const string EmbeddingCache = "embedding-cache";

    /// <summary>An alternative vector search backend (<see cref="IVectorSearchBackend"/>).</summary>
    public const string VectorSearch = "vector-search";

    /// <summary>
    /// ONNX Runtime execution providers for embeddings and a native backend choice for chat models (<see cref="IExecutionProviderPack"/>).
    /// Several packs can be active together (one per vendor); the provider is chosen per GPU.
    /// </summary>
    public const string ExecutionProviders = "execution-providers";

    /// <summary>
    /// NPU execution providers for local embedding models (<see cref="INpuAccelerationPack"/>): finds, installs and configures the execution
    /// providers of NPUs (AMD VitisAI, Intel OpenVINO, Qualcomm QNN, Apple's Neural Engine). A point of its own next to
    /// <see cref="ExecutionProviders"/>, so that a GPU pack and the NPU pack can be used together.
    /// </summary>
    public const string NpuAcceleration = "npu-acceleration";

    /// <summary>Product name, logo, colours, e-mail and sign-in page branding (<see cref="IBrandingProvider"/>).</summary>
    public const string Branding = "branding";

    /// <summary>When queued indexing runs start and with which CPU budget (<see cref="IIndexingSchedulePolicy"/>).</summary>
    public const string IndexingSchedule = "indexing-schedule";

    /// <summary>Observers of finished indexing runs and their metrics (<see cref="IIndexRunObserver"/>).</summary>
    public const string IndexingAnalytics = "indexing-analytics";

    /// <summary>Proposes the partitions of a project composition (<see cref="IProjectPartitioner"/>).</summary>
    public const string ProjectPartitioning = "project-partitioning";

    /// <summary>A project's feature map and feature search (<see cref="IFeatureMapProvider"/>).</summary>
    public const string FeatureMap = "feature-map";

    /// <summary>Receives the measured savings facts (<see cref="ISavingsReportProvider"/>).</summary>
    public const string SavingsReport = "savings-report";

    /// <summary>Every extension point, in the order of the documentation.</summary>
    public static IReadOnlyList<PluginExtensionPoint> All { get; } =
    [
        new(McpTools, typeof(IMcpToolProvider), 1, ExtensionCardinality.Multiple, false, "mcp-write-tools",
            "MCP offers the built-in read-only tools only."),
        new(VectorSpaceBuilder, typeof(IVectorSpaceBuilder), 1, ExtensionCardinality.Single, false, "vector-space-versions",
            "Changing a project's embedding model re-embeds in place; search uses the new model as soon as it is selected."),
        new(EmbeddingCache, typeof(IEmbeddingCacheProvider), 1, ExtensionCardinality.Single, false, "embedding-cache",
            "Vectors are reused within each database by model and text hash (local, per installation)."),
        // Several backends from separate plugins: a licence lists its own backend's feature.
        new(VectorSearch, typeof(IVectorSearchBackend), 1, ExtensionCardinality.Single, true, "gpu-vector-search",
            "Exact search in SQLite, pgvector (HNSW or exact) in PostgreSQL.")
        {
            AlternativeLicenseFeatures = ["qdrant-vector-search"],
        },
        // Several packs together (NVIDIA, AMD, Intel); the provider is chosen per GPU (ExecutionProviderHost). Each pack may be sold on its
        // own: a licence lists its vendor's feature. The free packs have no licence check (usable like any approved plugin).
        new(ExecutionProviders, typeof(IExecutionProviderPack), 2, ExtensionCardinality.Multiple, false, "nvidia-acceleration",
            "Embeddings on DirectML (Windows), CoreML (macOS) or the CPU; chat models on Vulkan or the CPU.")
        {
            AlternativeLicenseFeatures = ["amd-acceleration", "intel-acceleration", "gpu-acceleration"],
        },
        new(NpuAcceleration, typeof(INpuAccelerationPack), 1, ExtensionCardinality.Single, false, "npu-acceleration",
            "Embedding models run on the CPU and GPUs; the NPU option is offered where the NPU could run a model, with the plugin that provides it."),
        new(Branding, typeof(IBrandingProvider), 1, ExtensionCardinality.Single, false, "branding",
            "The ContextIndex name, logo, colours, e-mails and sign-in page."),
        new(IndexingSchedule, typeof(IIndexingSchedulePolicy), 1, ExtensionCardinality.Single, false, "indexing-scheduling",
            "Queued runs start in order as workers become free, under the global indexing CPU budget."),
        new(IndexingAnalytics, typeof(IIndexRunObserver), 1, ExtensionCardinality.Multiple, false, "indexing-analytics",
            "Run metrics are stored with every run and readable through the API; nothing else receives them."),
        new(ProjectPartitioning, typeof(IProjectPartitioner), 1, ExtensionCardinality.Single, false, "monorepo-partitioning",
            "Every project is searched on its own or together with the projects a search names."),
        new(FeatureMap, typeof(IFeatureMapProvider), 1, ExtensionCardinality.Single, false, "feature-map",
            "No feature map: the knowledge explorer and the graph show entities, files and relationships."),
        new(SavingsReport, typeof(ISavingsReportProvider), 1, ExtensionCardinality.Multiple, false, "savings-report",
            "The savings facts are measured and stored locally; only the API shows them."),
        new(TopBarIndicators, typeof(ITopBarIndicatorProvider), 1, ExtensionCardinality.Multiple, false, "top-bar-indicators",
            "The top bar shows the resource indicator only (CPU, RAM, the busiest GPU, the NPU while NPU acceleration is active)."),
        new(SearchReranker, typeof(ISearchReranker), SearchRerankLimits.ContractVersion, ExtensionCardinality.Single, true, "search-reranking",
            "Search results keep the order of reciprocal-rank fusion (with the definition and test-file priors).")
        {
            Revision = PluginApiRevisions.SearchReranker,
        },
        new(UiContributions, typeof(IUiContributionProvider), 1, ExtensionCardinality.Multiple, false, "ui-contributions",
            "No plugin pages, sections, cards, top-bar items, settings sections or themes: the built-in pages and the light and dark themes only.")
        {
            Revision = PluginApiRevisions.UiContributions,
            AnyLicenseFeature = true,
        },
        new(NotificationTypes, typeof(INotificationTypeProvider), 1, ExtensionCardinality.Multiple, false, "notification-types",
            "Only the built-in notification types are listed and delivered.")
        {
            Revision = PluginApiRevisions.NotificationTypes,
            AnyLicenseFeature = true,
        },
        // One plugin with both features, or one plugin each: the host also asks each handler for the licence feature of its kind.
        new(ChatAttachments, typeof(IChatAttachmentHandler), 1, ExtensionCardinality.Multiple, false, ChatImagesFeature,
            "The chat takes text only: the composer's Add image and Add file buttons name the plugin that is needed.")
        {
            Revision = PluginApiRevisions.ChatAttachments,
            AlternativeLicenseFeatures = [ChatFilesFeature],
        },
    ];

    /// <summary>The extension point of a capability name, or null.</summary>
    public static PluginExtensionPoint? Find(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));

    /// <summary>The extension points whose contract <paramref name="extension"/> implements.</summary>
    public static IReadOnlyList<PluginExtensionPoint> Of(IPluginExtension extension) =>
        All.Where(p => p.Contract.IsInstanceOfType(extension)).ToList();

    /// <summary>A valid extension id: 1-80 lower-case letters and digits separated by '.', '-' or '/'.</summary>
    public static bool IsValidExtensionId(string? id) => id is { Length: >= 1 and <= 80 } && IdPattern().IsMatch(id);

    /// <summary>The key of a contribution in selections: <c>&lt;plugin id&gt;/&lt;extension id&gt;</c>.</summary>
    public static string ContributionKey(string pluginId, string extensionId) => pluginId + "/" + extensionId;

    [GeneratedRegex("^[a-z0-9]+([./-][a-z0-9]+)*$")]
    private static partial Regex IdPattern();
}

/// <summary>A change a plugin made, for the audit entry the host writes (old → new; never content or secrets).</summary>
/// <param name="Field">What changed ("project.name", "settings.defaultIntervalMinutes").</param>
public sealed record ExtensionAuditChange(string Field, string? Before, string? After);
