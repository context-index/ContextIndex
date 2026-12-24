// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Settings;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>Bound from the <c>ContextIndex</c> configuration section.</summary>
public sealed class ContextIndexOptions
{
    public const string SectionName = "ContextIndex";

    /// <summary>Application data directory. Default: per-OS application data folder.</summary>
    public string? DataDirectory { get; set; }
    public DeploymentMode DeploymentMode { get; set; } = DeploymentMode.Local;
    public DatabaseOptions Database { get; set; } = new();
    /// <summary>Per-project knowledge databases (layout for new projects, connection and resource limits).</summary>
    public ProjectStorageOptions Storage { get; set; } = new();
    public PluginOptions Plugins { get; set; } = new();
    /// <summary>GPU acceleration packs (<c>ContextIndex:Acceleration</c>, extension point <c>execution-providers</c>): configured provider libraries and vendor downloads.</summary>
    public AccelerationOptions Acceleration { get; set; } = new();
    public ModelOptions Models { get; set; } = new();
    public EmbeddingOptions Embeddings { get; set; } = new();
    /// <summary>Indexing runs (<c>ContextIndex:Indexing</c>). Schedules, workers and limits are settings in the UI.</summary>
    public IndexingRunOptions Indexing { get; set; } = new();
    /// <summary>Search behavior of the web host and the stdio MCP server (<c>ContextIndex:Search</c>): the startup warm-up.</summary>
    public SearchOptions Search { get; set; } = new();
    public RemoteMcpOptions RemoteMcp { get; set; } = new();
    /// <summary>The HTTP API (<c>ContextIndex:Api</c>): whether API keys may change database infrastructure.</summary>
    public ApiOptions Api { get; set; } = new();
    public ExternalOidcOptions Oidc { get; set; } = new();
    public OAuthServerOptions OAuth { get; set; } = new();
    /// <summary>Public base URL in central deployments (used for OAuth metadata), e.g. https://contextindex.example.org.</summary>
    public string? PublicBaseUrl { get; set; }
    /// <summary>Allow serving a central deployment over plain HTTP (only behind a TLS-terminating proxy).</summary>
    public bool AllowInsecureHttp { get; set; }
    /// <summary>
    /// Folders under which source folders may be registered. Empty: local mode accepts any local fixed path (except the
    /// data directory), central mode accepts none. UNC paths are only accepted under an explicit UNC root.
    /// </summary>
    public List<string> AllowedSourceRoots { get; set; } = [];
    /// <summary>
    /// Folders of the Docker host mounted read-only into the container (<c>ContextIndex:HostFolders</c>; written by the start file
    /// start-contextindex into compose.host-folders.yaml). The folder fields show and accept their host paths; they allow nothing that
    /// <see cref="AllowedSourceRoots"/> does not.
    /// </summary>
    public List<HostFolderOptions> HostFolders { get; set; } = [];
    public GitOptions Git { get; set; } = new();
    public DataProtectionOptions DataProtection { get; set; } = new();
    /// <summary>Resource monitor, request analytics, alerts and resource budgets (local only unless an OTLP exporter is configured).</summary>
    public ContextIndex.Modules.Monitoring.MonitoringOptions Monitoring { get; set; } = new();
    /// <summary>Optional update check against GitHub Releases (<c>ContextIndex:Updates</c>, docs/UPDATES.md).</summary>
    public Updates.UpdateOptions Updates { get; set; } = new();

    /// <summary>Support links (donations) and sponsors shown on the support page (<c>ContextIndex:Support</c>).</summary>
    public SupportOptions Support { get; set; } = new();
    /// <summary>The online documentation the Help icon of the top bar links to (<c>ContextIndex:Documentation</c>).</summary>
    public DocumentationOptions Documentation { get; set; } = new();
    /// <summary>AI chat and local models (<c>ContextIndex:Chat</c>, docs/CHAT.md). The chat itself is enabled by an administrator in the UI.</summary>
    public ContextIndex.Modules.Chat.Models.ChatOptions Chat { get; set; } = new();
    /// <summary>Notification delivery (<c>ContextIndex:Notifications</c>, docs/NOTIFICATIONS.md). Channels are configured by an administrator in the UI.</summary>
    public ContextIndex.Modules.Notifications.NotificationOptions Notifications { get; set; } = new();
    /// <summary>Anonymous usage statistics (<c>ContextIndex:UsageStatistics</c>): the receiver and retention. On or off is the administrator's setting.</summary>
    public UsageStatistics.UsageStatisticsOptions UsageStatistics { get; set; } = new();
    /// <summary>
    /// The release switch of everything commercial (<c>ContextIndex:Commerce</c>): the ContextIndex Cloud connection, the cloud store,
    /// trials, free Personal licences and the automatic licence install and renewal. Off by default.
    /// </summary>
    public Cloud.CommerceOptions Commerce { get; set; } = new();
    /// <summary>First-run setup (<c>ContextIndex:Setup</c>, docs/SECURITY.md#first-run-setup).</summary>
    public SetupOptions Setup { get; set; } = new();
    /// <summary>Passkeys behind a reverse proxy (<c>ContextIndex:Passkeys</c>, docs/CONFIGURATION.md): relying party id and allowed origins.</summary>
    public PasskeyOptions Passkeys { get; set; } = new();
    /// <summary>
    /// The content store of the client agent (<c>ContextIndex:ClientAgents</c>): where uploaded files are kept and the server's protection
    /// (free space, concurrent uploads). Quotas and limits per user are the client agent policy in the dashboard.
    /// </summary>
    public ContextIndex.Modules.ClientSync.ClientSyncStoreOptions ClientAgents { get; set; } = new();
}

/// <summary>A folder of the Docker host mounted into the container (<c>ContextIndex:HostFolders:n</c>).</summary>
public sealed class HostFolderOptions
{
    /// <summary>The folder on the host, as the user knows it (for example <c>C:\Users\me\source</c>).</summary>
    public string HostPath { get; set; } = "";
    /// <summary>Where it is mounted in the container (for example <c>/sources/source</c>).</summary>
    public string ContainerPath { get; set; } = "";
    /// <summary>
    /// The mount does not deliver file change notifications reliably (Docker Desktop on Windows): projects in watch mode check its files every
    /// minute instead.
    /// </summary>
    public bool PollForChanges { get; set; }
}

public sealed class PasskeyOptions
{
    /// <summary>
    /// The relying party id of passkeys: the host name passkeys are bound to (e.g. <c>contextindex.example.com</c>, or a parent domain such as
    /// <c>example.com</c>). Default: the host of <c>ContextIndex:PublicBaseUrl</c>, else the host of each request. Changing it later makes the
    /// registered passkeys unusable.
    /// </summary>
    public string? ServerDomain { get; set; }
    /// <summary>Origins a passkey response may come from (e.g. <c>https://contextindex.example.com</c>). Default: the public address, else the request's origin.</summary>
    public List<string> Origins { get; set; } = [];
}

public sealed class SetupOptions
{
    /// <summary>How long a first-run setup token is valid (default 30 minutes; 1 minute to 24 hours).</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan EffectiveTokenLifetime => TokenLifetime < TimeSpan.FromMinutes(1) || TokenLifetime > TimeSpan.FromHours(24)
        ? TimeSpan.FromMinutes(30) : TokenLifetime;
}

public sealed class GitOptions
{
    /// <summary>Host names remote mirrors may be cloned from. Empty = any host (administrators only).</summary>
    public List<string> AllowedRemoteHosts { get; set; } = [];
    /// <summary>
    /// SSH command for remote mirrors (GIT_SSH_COMMAND). Default: <c>ssh -o BatchMode=yes -o IdentityAgent=none</c>, i.e. no
    /// SSH agent forwarding of the service account; configure e.g. <c>ssh -i /keys/deploy_key -o IdentitiesOnly=yes</c>.
    /// </summary>
    public string? SshCommand { get; set; }
}

public sealed class DataProtectionOptions
{
    /// <summary>PFX certificate used to encrypt the key ring at rest (recommended on Linux/macOS). Windows uses DPAPI by default.</summary>
    public string? CertificatePath { get; set; }
    public string? CertificatePassword { get; set; }
}

public enum DatabaseProvider { Sqlite = 0, PostgreSql = 1 }

public sealed class DatabaseOptions
{
    public DatabaseProvider Provider { get; set; } = DatabaseProvider.Sqlite;
    /// <summary>PostgreSQL connection string, or an explicit SQLite connection string. Prefer environment variables/secret stores.</summary>
    public string? ConnectionString { get; set; }
    /// <summary>Schema migration policy (<c>ContextIndex:Database:Migrations</c>, docs/UPGRADING.md).</summary>
    public MigrationOptions Migrations { get; set; } = new();
}

/// <summary>What the web host may do when it finds an existing database with an older schema.</summary>
public enum AutomaticUpgradeMode
{
    /// <summary>
    /// Default. New (empty) databases are created. Existing SQLite databases are upgraded after a verified backup. Existing
    /// PostgreSQL databases are NOT upgraded: back them up and run <c>contextindex migrate --confirm-backup</c>.
    /// </summary>
    Safe = 0,
    /// <summary>As <see cref="Safe"/>, and PostgreSQL databases are upgraded too - the operator guarantees backups (e.g. managed point-in-time recovery).</summary>
    Always = 1,
    /// <summary>The web host never changes the schema, not even of a new database; only <c>contextindex migrate</c> does.</summary>
    Never = 2,
}

/// <summary>Bound from <c>ContextIndex:Database:Migrations</c>.</summary>
public sealed class MigrationOptions
{
    public AutomaticUpgradeMode AutomaticUpgrade { get; set; } = AutomaticUpgradeMode.Safe;
    /// <summary>Directory of pre-upgrade and manual backups; default <c>&lt;data&gt;/backups</c>.</summary>
    public string? BackupDirectory { get; set; }
    /// <summary>How long a process waits for another one that is upgrading the schema.</summary>
    public int LockTimeoutSeconds { get; set; } = 120;
}

/// <summary>Bound from <c>ContextIndex:Storage</c>.</summary>
public sealed class ProjectStorageOptions
{
    /// <summary>
    /// Allows new projects in the shared knowledge tables of the management database (compatibility mode for deployments
    /// that cannot create additional databases). Existing shared projects keep working regardless of this switch.
    /// </summary>
    public bool AllowSharedStorage { get; set; }
    /// <summary>Directory of the managed SQLite project databases. Default: <c>&lt;data&gt;/projects</c>.</summary>
    public string? SqliteDirectory { get; set; }
    /// <summary>Project databases kept open at the same time (least recently used ones are closed first).</summary>
    public int MaxOpenDatabases { get; set; } = 64;
    /// <summary>Project databases unused for this long are closed (connections, caches and vector snapshots are released).</summary>
    public int IdleCloseMinutes { get; set; } = 10;
    /// <summary>
    /// How often the web host checks the saved PostgreSQL connection (connectivity, authentication, CREATEDB, pgvector, runtime
    /// role) and notifies administrators when it can no longer provision project databases. Default 60 minutes, at least 5;
    /// 0 turns the recurring check off (manual tests stay available).
    /// </summary>
    public int ConnectorCheckIntervalMinutes { get; set; } = 60;
    /// <summary>
    /// Allows the search index of ContextIndex Engine for project databases (off by default, in testing): an administrator builds it beside the
    /// project's own tables, confirms it and can go back at any time. Off: every search uses the project's own tables.
    /// </summary>
    public bool EngineIndex { get; set; }
    /// <summary>
    /// In-memory vectors of a SQLite project (loaded on its first semantic search) are dropped after this many minutes without
    /// a semantic search, and after one minute under memory pressure. 0: kept while the database is open.
    /// </summary>
    public int VectorCacheIdleMinutes { get; set; } = 15;
    /// <summary>A SQLite project with at least this many chunks is "large": PostgreSQL + pgvector is recommended (0: off).</summary>
    public int LargeSqliteProjectChunks { get; set; } = 50_000;
    /// <summary>A SQLite project database of at least this size (MB) is "large" (0: off).</summary>
    public int LargeSqliteProjectSizeMb { get; set; } = 1024;
    /// <summary>
    /// Maximum pooled PostgreSQL connections per project database (default 5: a hybrid search uses three connections, so one search
    /// runs without waiting and a second one overlaps; idle connections close after 15 seconds).
    /// </summary>
    public int PostgresMaxPoolSizePerDatabase { get; set; } = 5;
    /// <summary>
    /// PostgreSQL project databases connected (in use, or with idle pooled connections) at the same time; the idle connections of
    /// further databases are closed. Together with the pool size this bounds the server connections ContextIndex uses: at most
    /// this × (pool size + 1) per process (14 × 6 = 84 with the defaults, below PostgreSQL's default max_connections of 100 together
    /// with the management database). Keep the sum of all processes below the server's max_connections.
    /// </summary>
    public int PostgresMaxOpenDatabases { get; set; } = 14;
    /// <summary>Project databases queried in parallel by one federated (cross-project) read.</summary>
    public int FederatedQueryConcurrency { get; set; } = 32;
    /// <summary>Time limit for one project database within a federated search; slower projects are reported as partial failures.</summary>
    public int ProjectQueryTimeoutSeconds { get; set; } = 30;
    /// <summary>How long assignments are cached before they are re-read (changes made by this process apply immediately).</summary>
    public int CatalogRefreshSeconds { get; set; } = 15;
    /// <summary>The PostgreSQL server that comes with the installation; the Docker start files switch it on for a new installation.</summary>
    public BundledPostgresOptions BundledPostgres { get; set; } = new();
}

/// <summary>
/// <c>ContextIndex:Storage:BundledPostgres</c>: with <see cref="Enabled"/> and a PostgreSQL management database, the first start of
/// the web host saves this server under Administration → Database connections and makes it the default for new projects. Once the
/// default was saved (by that start or by an administrator), nothing here is read again.
/// </summary>
public sealed class BundledPostgresOptions
{
    public bool Enabled { get; set; }
    /// <summary>Server name inside the Compose network.</summary>
    public string Host { get; set; } = "postgres";
    public int Port { get; set; } = 5432;
    /// <summary>The role that creates project databases (CREATEDB).</summary>
    public string Username { get; set; } = "contextindex";
    public string? Password { get; set; }
    /// <summary>The role with data access only; used when <see cref="RuntimePassword"/> is set.</summary>
    public string RuntimeUsername { get; set; } = "contextindex_runtime";
    public string? RuntimePassword { get; set; }
}

/// <summary>
/// The GPU acceleration packs (<c>ContextIndex:Acceleration</c>; plugins of the extension point <c>execution-providers</c>: NVIDIA, AMD, Intel).
/// </summary>
public sealed class AccelerationOptions
{
    /// <summary>
    /// ONNX Runtime execution-provider libraries the packs use instead of installing their own, by provider name, e.g.
    /// <c>"MIGraphXExecutionProvider": "/opt/rocm/lib/libonnxruntime_providers_migraphx.so"</c> (it must be built for this ContextIndex's ONNX Runtime).
    /// </summary>
    public Dictionary<string, string> ProviderLibraries { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Packs may download vendor runtimes (CUDA, cuDNN, OpenVINO) on an administrator's request. Default true; false: offline installations,
    /// the packs then use configured libraries and Windows ML providers that are installed already.
    /// </summary>
    public bool AllowDownloads { get; set; } = true;
}

public sealed class PluginOptions
{
    /// <summary>
    /// Load external plugin assemblies from the plugins directory. On by default: a plugin still runs only after an administrator approved it
    /// (Administration → Plugins, or its hash in <see cref="ApprovedSha256"/>). Administrators turn it off to load no plugins at all; the
    /// change takes effect after a restart.
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Directory plugins are discovered in. Default: <c>&lt;data&gt;/plugins</c>; a relative path is resolved against the data
    /// directory. Only files inside this directory are considered (symbolic links and junctions are not followed).
    /// </summary>
    public string? Directory { get; set; }
    /// <summary>
    /// SHA-256 hashes (hex) of plugin assemblies and dependencies approved by configuration (read-only in the UI). Administrators
    /// can additionally approve plugins under Administration → Plugins; those approvals are stored in the database.
    /// Assemblies with other hashes are never loaded.
    /// </summary>
    public List<string> ApprovedSha256 { get; set; } = [];
    /// <summary>Seconds a plugin's constructor and Register may take before its activation is abandoned (the code is not aborted).</summary>
    public int RegistrationTimeoutSeconds { get; set; } = 30;
    /// <summary>
    /// Installing and updating plugin packages through Administration → Plugins, the plugin store and
    /// <c>POST /api/v1/admin/plugins/packages</c>. On by default. Administrators turn it off to block package uploads: the page then
    /// says that installing plugins is turned off, and the endpoint answers <c>409</c> with the problem code
    /// <c>plugin-install-unavailable</c>. Plugins that are already installed are not affected: they are listed, approved, revoked and
    /// removed as usual.
    /// </summary>
    public bool PackageInstallAvailable { get; set; } = true;
    /// <summary>Largest plugin package (.cipkg) accepted for upload, in megabytes (1-512).</summary>
    public int MaxPackageSizeMegabytes { get; set; } = 64;
    /// <summary>Development-only public keys for verifying published builds.</summary>
    public BuildAttestationOptions BuildAttestation { get; set; } = new();
    /// <summary>Publisher signatures of plugin packages (docs/PLUGINS.md, "Signed packages").</summary>
    public PluginSigningOptions Signing { get; set; } = new();
    /// <summary>Activation of paid plugins' licenses (seats) against the publishers' license services.</summary>
    public PluginLicensingOptions Licensing { get; set; } = new();
    /// <summary>The plugin data store (plugin API 1.6): the default quota per plugin, the largest value and the retention cleanup.</summary>
    public PluginDataStoreOptions DataStore { get; set; } = new();
    /// <summary>The signed plugin catalog by configuration (read-only in the UI when set) and its development address rules.</summary>
    public PluginCatalogOptions Catalog { get; set; } = new();

    /// <summary>The effective plugins directory (absolute).</summary>
    public string ResolveDirectory(DataPaths paths)
    {
        if (string.IsNullOrWhiteSpace(Directory)) return paths.PluginsDirectory;
        var configured = Environment.ExpandEnvironmentVariables(Directory);
        return Path.GetFullPath(Path.IsPathRooted(configured) ? configured : Path.Combine(paths.DataDirectory, configured));
    }
}

/// <summary>
/// The signed plugin catalog by configuration (<c>ContextIndex:Plugins:Catalog</c>). A value that is set takes precedence over the
/// administrators' setting in the database (Administration → Plugins, <c>PUT /api/v1/admin/plugins/catalog</c>): it is written into the
/// database when it differs (audited as <c>plugin.catalog.settings-configured</c>), shown as set by configuration and cannot be changed there.
/// Not set: the administrators decide, as before.
/// </summary>
public sealed class PluginCatalogOptions
{
    /// <summary>Switches the catalog on (<c>true</c>) or off (<c>false</c>); not set: the administrators' setting.</summary>
    public bool? Enabled { get; set; }
    /// <summary>The catalog address (<c>https</c>; <c>index.json</c>, its signature is <c>index.json.sig</c> next to it); not set: the administrators' setting.</summary>
    public string? Url { get; set; }
    /// <summary>
    /// Development only: accepts <c>http://127.0.0.1</c>, <c>http://localhost</c> and <c>http://[::1]</c> catalog and download addresses (a
    /// local catalog without a certificate). Always allowed in the <c>Development</c> environment; default <c>false</c>: production accepts
    /// https only. Redirects to http are refused either way.
    /// </summary>
    public bool AllowLoopbackHttp { get; set; }
}

/// <summary>
/// Seat activation of paid plugins. Activation needs an internet connection: the installation asks the publisher's license service (the
/// <c>serviceUrl</c> of the license) for a seat certificate bound to this machine's hardware; afterwards the plugin works offline until the
/// license term plus its grace period ends.
/// </summary>
public sealed class PluginLicensingOptions
{
    /// <summary>
    /// Allows the offline path: activation request and seat certificate files exchanged by hand, and local activation of reserved seats.
    /// Off by default. Only by arrangement with the publisher, for installations without internet access: the license must allow it too
    /// (<c>offlineActivation</c>, set by the publisher).
    /// </summary>
    public bool AllowOfflineActivation { get; set; }
    /// <summary>Time limit of one request to a license service, in seconds (5-120).</summary>
    public int ServiceTimeoutSeconds { get; set; } = 15;
    /// <summary>Attempts per activation or release when the service cannot be reached or answers 408/429/5xx (1-5).</summary>
    public int ServiceAttempts { get; set; } = 3;
    /// <summary>The first pause between attempts in milliseconds (doubled each time, with jitter; a Retry-After of the service up to 30 s wins).</summary>
    public int ServiceRetryDelayMilliseconds { get; set; } = 1000;
}

public sealed class PluginSigningOptions
{
    /// <summary>
    /// Public key material for first-party fingerprints. Other configured keys are ignored.
    /// </summary>
    public List<TrustedPublisherKeyOptions> TrustedPublisherKeys { get; set; } = [];
    /// <summary>
    /// Also require a ContextIndex signature in Development.
    /// </summary>
    public bool RequireTrustedSignature { get; set; }
    /// <summary>
    /// Fingerprints (SHA-256 of the key, 64 hexadecimal characters; spaces and colons are ignored) of publisher keys whose packages are
    /// first-party plugins, in addition to the official key built into an official release. First-party plugins are released with every
    /// ContextIndex version under that same version: a package signed with one of these keys installs only when its manifest's
    /// <c>hostVersion</c> is exactly this ContextIndex version. Empty by default (source builds and private publishers).
    /// </summary>
    public List<string> FirstPartyKeyFingerprints { get; set; } = [];
}

public sealed class TrustedPublisherKeyOptions
{
    public string Name { get; set; } = "";
    public string PublicKey { get; set; } = "";
}

public sealed class ModelOptions
{
    /// <summary>
    /// Base URL of a Hugging Face compatible mirror for catalog model downloads (same path layout:
    /// <c>{base}/{organization}/{repository}/resolve/{revision}/{file}</c>), e.g. an internal artifact proxy for offline or
    /// corporate networks. Default: the upstream repository. Downloaded files are verified by SHA-256 either way.
    /// </summary>
    public string? DownloadBaseUrl { get; set; }
    /// <summary>
    /// Catalog models are installed by the installer of ContextIndex Engine (interrupted downloads continue). <c>false</c> brings back the
    /// previous installer; it is kept for one release and then removed together with this setting.
    /// </summary>
    public bool EngineInstaller { get; set; } = true;
    /// <summary>HTTPS contact page, GitHub new-issue URL or mailto address for embedding model format requests.</summary>
    public string? ModelSupportUrl { get; set; }
}

/// <summary>Hardware used by the built-in local ONNX embedding provider.</summary>
public enum EmbeddingAcceleration
{
    /// <summary>
    /// GPU (DirectML) for models that profit from it (the fp16 catalog model) when this build includes DirectML and a GPU is
    /// usable; CPU otherwise. The int8 default model always runs on the CPU (fastest there).
    /// </summary>
    Auto = 0,
    /// <summary>Always the CPU.</summary>
    Cpu = 1,
    /// <summary>
    /// The GPU for any model (DirectML on Windows; CoreML on macOS with Apple Silicon); falls back to the CPU when no GPU can be used.
    /// </summary>
    DirectML = 2,
}

public sealed class EmbeddingOptions
{
    /// <summary>NPU support of local embedding models (<c>ContextIndex:Embeddings:Npu</c>).</summary>
    public NpuOptions Npu { get; set; } = new();
    /// <summary>Execution hardware of the local ONNX provider. Default: <see cref="EmbeddingAcceleration.Auto"/>.</summary>
    public EmbeddingAcceleration Acceleration { get; set; } = EmbeddingAcceleration.Auto;
    /// <summary>
    /// DirectML adapter index (DXGI enumeration order, 0 = the adapter of the main display) the automatic choice uses; empty (default): the
    /// most capable GPU (a discrete GPU first, then the most video memory). Administrators choose a GPU per model under Administration ›
    /// Embedding models › Hardware.
    /// </summary>
    public int? DeviceId { get; set; }
    /// <summary>
    /// NuGet v3 feed (service index) the DirectML redistributable is downloaded from where Windows' own DirectML is too old (Windows 10):
    /// empty (default) nuget.org, another URL an internal mirror, "off" offers no download.
    /// </summary>
    public string? DirectMlFeed { get; set; }
    /// <summary>
    /// A loaded local (ONNX) embedding model is unloaded after this many minutes without an embedding call and loaded again at its next
    /// use (calls that run finish first). Default 15; 0: never; at most 10080 (a week). Administrators can set another value under
    /// Administration › Embedding models › Hardware; this is the default when none is set there.
    /// </summary>
    public int IdleUnloadMinutes { get; set; } = EmbeddingIdlePolicy.DefaultMinutes;
    /// <summary>
    /// Local embedding models share a GPU with the chat models (default true): an idle embedding model on a GPU is unloaded when a chat model
    /// needs that GPU's memory, and an embedding model loads on the CPU instead of a GPU whose memory the loaded chat models need. false: the
    /// two never take each other into account.
    /// </summary>
    public bool ShareGpuWithChat { get; set; } = true;
    /// <summary>
    /// Local models are tokenized, and computed on the CPU, by ContextIndex Engine (the same vectors as before). <c>false</c> brings back the
    /// previous code; it is kept for one release and then removed together with this setting.
    /// </summary>
    public bool EngineInference { get; set; } = true;
    /// <summary>
    /// Local models are computed on DirectML GPUs by ContextIndex Engine (the same vectors as before). <c>false</c> brings back the previous
    /// code; it is kept for one release and then removed together with this setting. Acceleration packs, WebGPU, CoreML and NPUs are not affected.
    /// </summary>
    public bool EngineGpuInference { get; set; } = true;
    /// <summary>
    /// ContextIndex Engine measures whether a local model is faster on the CPU or on the GPU when the device is chosen automatically (the same
    /// rules as before; stored measurements stay valid). <c>false</c> brings back the previous measurement; it is kept for one release and then
    /// removed together with this setting.
    /// </summary>
    public bool EngineCalibration { get; set; } = true;
    /// <summary>
    /// ContextIndex Engine embeds the probe texts of the device check, on the CPU and on DirectML GPUs (the same probes as before; stored ones stay
    /// valid, and thresholds and policies do not change). <c>false</c> brings back the previous measurement; it is kept for one release and then
    /// removed together with this setting. It has no effect on a device whose engine sessions are turned off.
    /// </summary>
    public bool EngineDeviceCheck { get; set; } = true;
    /// <summary>
    /// The dispatcher of ContextIndex Engine gives the batches of an indexing run to the devices, also to those of a device pool (the same vectors,
    /// schedulers and settings as before). <c>false</c> brings back the previous dispatcher; it is kept for one release and then removed together
    /// with this setting.
    /// </summary>
    public bool EngineDispatcher { get; set; } = true;
}

/// <summary>Indexing runs (<c>ContextIndex:Indexing</c>).</summary>
public sealed class IndexingRunOptions
{
    /// <summary>
    /// ContextIndex Engine runs the work of an indexing run: it decides whether the run completed, failed or was cancelled, and measures the time of
    /// reading, analysis and storing. What is indexed does not change. <c>false</c> brings back the previous code; it is kept for one release and
    /// then removed together with this setting.
    /// </summary>
    public bool EnginePipeline { get; set; } = true;
}

/// <summary>The limits of the idle unload of local embedding models (<see cref="EmbeddingOptions.IdleUnloadMinutes"/>).</summary>
public static class EmbeddingIdlePolicy
{
    public const int DefaultMinutes = 15;
    /// <summary>One week.</summary>
    public const int MaxMinutes = 10080;

    /// <summary>A value in range: 0 (never) to <see cref="MaxMinutes"/>.</summary>
    public static bool IsValid(int minutes) => minutes is >= 0 and <= MaxMinutes;

    /// <summary>The configured value clamped into range (a negative value means never).</summary>
    public static int Clamp(int minutes) => Math.Clamp(minutes, 0, MaxMinutes);
}

/// <summary>What the web host and the stdio MCP server prepare in the background after they started, so that the first search is not slow (<c>ContextIndex:Search:WarmUp</c>).</summary>
public enum SearchWarmUpMode
{
    /// <summary>
    /// Default. The keyword part of a search (project databases, full-text indexes, database queries, compiled code), and the local ONNX
    /// embedding models the enabled projects use with their vectors, but only on machines with enough free memory for them
    /// (<see cref="Search.SearchWarmupService"/>); never models of embedding servers (Ollama, OpenAI-compatible).
    /// </summary>
    Auto = 0,
    /// <summary>Only the keyword part: no embedding model or vectors are loaded before the first semantic search (machines with little memory).</summary>
    Keyword = 1,
    /// <summary>Nothing is prepared; the first search loads everything it needs.</summary>
    Off = 2,
}

/// <summary>Bound from <c>ContextIndex:Search</c>.</summary>
public sealed class SearchOptions
{
    /// <summary>Background preparation of the first search after startup (default <see cref="SearchWarmUpMode.Auto"/>).</summary>
    public SearchWarmUpMode WarmUp { get; set; } = SearchWarmUpMode.Auto;
}

public sealed class RemoteMcpOptions
{
    /// <summary>Expose the Streamable HTTP MCP endpoint at /mcp (authenticated). Default: true.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Allow anonymous RFC 7591 dynamic client registration of public MCP OAuth clients at <c>/connect/register</c>
    /// (loopback or HTTPS redirect URIs only). Off by default: administrators register clients explicitly.
    /// </summary>
    public bool AllowDynamicClientRegistration { get; set; }
    public int RequestsPerMinute { get; set; } = 240;
}

/// <summary>Embedded OAuth 2.1 authorization server for remote MCP clients (delegated access: read-only, plus plugin MCP tools that change data with the mcp:write scope).</summary>
public sealed class OAuthServerOptions
{
    /// <summary>Enable the authorization server (<c>/connect/*</c>) and OAuth bearer tokens on <c>/mcp</c> and the read API. Default: true.</summary>
    public bool Enabled { get; set; } = true;
    public int AccessTokenLifetimeMinutes { get; set; } = 60;
    public int RefreshTokenLifetimeDays { get; set; } = 14;
    /// <summary>
    /// Optional PKCS#12 signing certificate. When not set, an RSA key is generated once and stored in the data directory
    /// (<c>keys/oauth-*.key</c>), encrypted with ASP.NET Core Data Protection.
    /// </summary>
    public string? SigningCertificatePath { get; set; }
    public string? SigningCertificatePassword { get; set; }
    /// <summary>Optional PKCS#12 certificate used to encrypt access tokens (same fallback as the signing key).</summary>
    public string? EncryptionCertificatePath { get; set; }
    public string? EncryptionCertificatePassword { get; set; }
}

public sealed class ExternalOidcOptions
{
    public bool Enabled { get; set; }
    public string DisplayName { get; set; } = "Company sign-in";
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public List<string> Scopes { get; set; } = ["openid", "profile", "email"];
    public string GroupsClaim { get; set; } = "groups";
    /// <summary>External groups whose members become administrators.</summary>
    public List<string> AdministratorGroups { get; set; } = [];
    /// <summary>External groups whose members become maintainers.</summary>
    public List<string> MaintainerGroups { get; set; } = [];
    /// <summary>Create local user records on first external sign-in (as Reader unless a group maps to another role).</summary>
    public bool AutoProvisionUsers { get; set; } = true;
    /// <summary>
    /// Absolute lifetime of a session that started with an external sign-in (default 24 hours). After it the user signs in at the identity
    /// provider again, so removed group memberships and disabled provider accounts take effect even for sessions kept alive by activity.
    /// Values of zero or less use the default.
    /// </summary>
    public TimeSpan MaxSessionLifetime { get; set; } = DefaultMaxSessionLifetime;

    public static readonly TimeSpan DefaultMaxSessionLifetime = TimeSpan.FromHours(24);

    public TimeSpan EffectiveMaxSessionLifetime => MaxSessionLifetime > TimeSpan.Zero ? MaxSessionLifetime : DefaultMaxSessionLifetime;
}

/// <summary>
/// The built-in NPU support of local embedding models (<c>ContextIndex:Embeddings:Npu</c>, docs/EMBEDDINGS.md "NPU"). Whether a model uses the
/// NPU is the administrators' choice (Administration › Settings › Resource limits, "Use the NPU", and per model); this section only decides
/// what is available.
/// </summary>
public sealed class NpuOptions
{
    /// <summary>
    /// The built-in NPU execution providers (Windows ML catalog on Windows 11 24H2+, CoreML's Neural Engine on Apple Silicon, the libraries
    /// below). Default true; false offers no NPU (an execution-provider pack may still bring its own).
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// ONNX Runtime plugin execution-provider libraries to register, by provider name, e.g.
    /// <c>"OpenVINOExecutionProvider": "/opt/openvino-ep/libonnxruntime_providers_openvino_plugin.so"</c> for Intel NPUs on Linux. Their NPU
    /// devices are used like those of the Windows ML catalog.
    /// </summary>
    public Dictionary<string, string> ProviderLibraries { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Minutes a model's preparation for the NPU (compiling every input shape, checking the vectors) may take. Default 60.</summary>
    public int PrepareTimeoutMinutes { get; set; } = 60;
}

/// <summary>
/// The plugin data store (<c>ContextIndex:Plugins:DataStore</c>, plugin API 1.6). The defaults apply to every plugin without its own quota
/// (Administration → Plugins → Plugin data).
/// </summary>
public sealed class PluginDataStoreOptions
{
    /// <summary>Default quota of a plugin in megabytes (1-1048576).</summary>
    public int DefaultQuotaMegabytes { get; set; } = 256;
    /// <summary>Default largest number of entries of a plugin (1-100000000).</summary>
    public int DefaultMaxEntries { get; set; } = 100_000;
    /// <summary>Largest value of one entry in kilobytes (1-16384); a quota cannot raise it.</summary>
    public int MaxValueKilobytes { get; set; } = 4096;
    /// <summary>Minutes between two runs of the retention cleanup that removes expired entries (1-1440).</summary>
    public int CleanupIntervalMinutes { get; set; } = 60;

    public long DefaultQuotaBytes => Math.Clamp(DefaultQuotaMegabytes, 1, 1_048_576) * 1024L * 1024;
    public long DefaultEntries => Math.Clamp(DefaultMaxEntries, 1, 100_000_000);
    public long MaxValueBytes => Math.Clamp(MaxValueKilobytes, 1, 16_384) * 1024L;
    public TimeSpan CleanupInterval => TimeSpan.FromMinutes(Math.Clamp(CleanupIntervalMinutes, 1, 1440));
}
