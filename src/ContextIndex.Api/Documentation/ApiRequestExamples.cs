// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.Api.Documentation;

/// <summary>
/// Realistic, named example bodies of every JSON request body of the HTTP API, built from the request types themselves (so
/// they stay valid when a type changes). The OpenAPI document lists them per media type; the API reference (Scalar) offers
/// them in its example selector and fills the request body with the selected one. Settings types are shown with their
/// defaults ("Defaults" example), which is a valid body that resets the settings.
/// </summary>
public static class ApiRequestExamples
{
    private static readonly DateTimeOffset Created = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<Type, IReadOnlyList<ApiExample>> Examples = Build();

    /// <summary>Examples of a request body type (empty when none are registered).</summary>
    public static IReadOnlyList<ApiExample> For(Type type) => Examples.TryGetValue(type, out var examples) ? examples : [];

    /// <summary>Registers examples of a body type defined outside this assembly (for example the OAuth client administration of the web host).</summary>
    public static void Register(Type type, IReadOnlyList<ApiExample> examples)
    {
        lock (Examples) Examples[type] = examples;
    }

    /// <summary>The registered body types (tests check that every example deserializes into its type).</summary>
    public static IReadOnlyCollection<Type> Types
    {
        get
        {
            lock (Examples) return Examples.Keys.ToList();
        }
    }

    private static Dictionary<Type, IReadOnlyList<ApiExample>> Build() => new()
    {
        [typeof(CreateUserRequest)] = [new("reader", "A reader", new CreateUserRequest("alice", "Alice Example", "alice@example.org", "Choose-A-Long-Password-1", "Reader"))],
        [typeof(UpdateUserRequest)] =
        [
            new("role", "Make the user a maintainer", new UpdateUserRequest(null, null, null, "Maintainer")),
            new("disable", "Disable the account", new UpdateUserRequest(null, null, false, null)),
        ],
        [typeof(CreateEnrollmentCodeRequest)] =
        [
            new("interactive", "A code to type or paste on your computer (valid for minutes)", new CreateEnrollmentCodeRequest()),
            new("installer", "A code for an installer (valid for days)", new CreateEnrollmentCodeRequest("installer")),
        ],
        [typeof(RenameAgentDeviceRequest)] = [new("rename", "A new device name", new RenameAgentDeviceRequest("Office laptop"))],
        [typeof(SetAreaQuotaRequest)] =
        [
            new("own", "An own quota of 20 GB", new SetAreaQuotaRequest(20L * 1024 * 1024 * 1024)),
            new("policy", "The policy's quota again", new SetAreaQuotaRequest(null)),
        ],
        [typeof(Modules.ClientSync.ClientAgentPolicy)] =
        [
            new("on", "On for the members of one group", new Modules.ClientSync.ClientAgentPolicy { Enabled = true, AllowedGroups = ["engineering"] }),
            new("defaults", "Defaults (off)", new Modules.ClientSync.ClientAgentPolicy()),
        ],
        [typeof(ResetUserPasswordRequest)] = [new("password", "A new password", new ResetUserPasswordRequest("Choose-A-Long-Password-2"))],
        [typeof(GrantPermissionRequest)] =
        [
            new("user", "A user manages a project", new GrantPermissionRequest("shop-docs", "User", "alice", "Manage")),
            new("role", "Every reader reads every project", new GrantPermissionRequest("*", "Role", "Reader", "Read")),
        ],
        [typeof(ContextIndex.Modules.Identity.SignIn.SignInPolicy)] = [new("defaults", "Defaults", new ContextIndex.Modules.Identity.SignIn.SignInPolicy())],
        [typeof(SignInSecretRequest)] = [new("token", "A Twilio auth token", new SignInSecretRequest("0123456789abcdef0123456789abcdef"))],
        [typeof(SmsTestRequest)] = [new("number", "A phone number (E.164)", new SmsTestRequest("+41791234567"))],
        [typeof(SetLanguageRequest)] = [new("german", "German", new SetLanguageRequest("de"))],
        [typeof(Project)] =
        [
            new("documentation", "Documentation folder, indexed every hour", new Project
            {
                Id = "shop-docs", Name = "Shop documentation", Description = "Architecture and operations handbook of the shop.", IndexingMode = IndexingMode.Interval,
                IntervalMinutes = 60, CreatedAt = Created, UpdatedAt = Created,
                Folders = [new SourceFolder { Id = Guid.Parse("3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90"), ProjectId = "shop-docs", Name = "docs", Path = "/srv/repos/shop/docs", Kind = SourceKind.Documentation }],
            }),
            new("code", "Code repository on the main branch, linked to the documentation", new Project
            {
                Id = "shop-backend", Name = "Shop backend", Description = "Order, payment and catalog services.", IndexingMode = IndexingMode.Watch, CreatedAt = Created, UpdatedAt = Created,
                Folders =
                [
                    new SourceFolder
                    {
                        Id = Guid.Parse("b2e4d6f8-1a3c-4e5f-8a9b-0c1d2e3f4a5b"), ProjectId = "shop-backend", Name = "backend", Path = "/srv/repos/shop-backend", Kind = SourceKind.Code,
                        GitMode = GitMode.Ref, GitRef = "main", Scope = KnowledgeScope.Approved, IncludeExtensions = [".cs", ".sql", ".md"], ExcludePatterns = ["**/bin/**", "**/obj/**"],
                    },
                ],
                Links = [new ProjectLink { ProjectId = "shop-backend", LinkedProjectId = "shop-docs", Kind = ProjectLinkKind.Related }],
            }),
        ],
        [typeof(IndexRequest)] =
        [
            new("changes", "Index changed files only", new IndexRequest()),
            new("rebuild", "Rebuild the whole index", new IndexRequest(FullRebuild: true)),
        ],
        [typeof(FileSizeLimitUpdate)] =
        [
            new("folder", "Raise the limit of the docs folder to 512 MB", new FileSizeLimitUpdate(null, "docs", 512 * 1024)),
            new("project", "Set the project's limit to 1 GB", new FileSizeLimitUpdate(null, null, 1024 * 1024)),
            new("inherit", "The docs folder uses the project's limit again", new FileSizeLimitUpdate(null, "docs", null)),
        ],
        [typeof(CreateApiKeyRequest)] =
        [
            new("ci", "Key for a CI pipeline, one project, 90 days", new CreateApiKeyRequest("CI pipeline", ["shop-backend"], 90)),
            new("assistant", "Key for an AI assistant, all your projects, no expiry", new CreateApiKeyRequest("Coding assistant", null, null)),
        ],
        [typeof(SystemSettings)] = [new("defaults", "Defaults", new SystemSettings())],
        [typeof(EmbeddingProfile)] =
        [
            new("onnx", "Built-in ONNX model", new EmbeddingProfile
            {
                Id = "bge-m3-1024", DisplayName = "BGE-M3 (1024)", Provider = "onnx", Model = "bge-m3", Dimensions = 1024, MaxInputTokens = 8192, BatchSize = 8, CreatedAt = Created,
            }),
            new("ollama", "Local Ollama server", new EmbeddingProfile
            {
                Id = "ollama-nomic", DisplayName = "nomic-embed-text (Ollama)", Provider = "ollama", Model = "nomic-embed-text", Dimensions = 768, Endpoint = "http://127.0.0.1:11434",
                QueryPrefix = "search_query: ", PassagePrefix = "search_document: ", CreatedAt = Created,
            }),
        ],
        [typeof(ProjectEmbeddingChangeRequest)] =
        [
            new("projects", "Two projects to a catalog model", new ProjectEmbeddingChangeRequest { EmbeddingModel = "bge-m3", ProjectIds = ["shop-backend", "shop-docs"] }),
            new("all", "Every project to the default", new ProjectEmbeddingChangeRequest { UseDefault = true, AllProjects = true, Confirmation = "CHANGE ALL" }),
        ],
        [typeof(ApprovePluginRequest)] =
        [
            new("approve", "Approve an installed plugin", new ApprovePluginRequest("acme.search-boost/Acme.SearchBoost.dll",
                "9f2c4e6a8b0d1f3e5a7c9e1b3d5f7a9c1e3b5d7f9a1c3e5b7d9f1a3c5e7b9d1f", "1e3b5d7f9a1c3e5b7d9f1a3c5e7b9d1f9f2c4e6a8b0d1f3e5a7c9e1b3d5f7a9c", "acme.search-boost",
                "Reviewed by the platform team")),
        ],
        [typeof(PluginReindexRequest)] = [new("changes", "Index changed files", new PluginReindexRequest()), new("rebuild", "Rebuild", new PluginReindexRequest(FullRebuild: true))],
        [typeof(SeatClaimRequest)] = [new("seat", "Activate reserved seat 2 here", new SeatClaimRequest(2))],
        [typeof(SeatActivationBody)] =
        [
            new("request", "A seat for a colleague", new SeatActivationBody("dev@example.com")),
            new("seat", "A specific seat", new SeatActivationBody("dev@example.com", 2)),
        ],
        [typeof(SeatDeactivationBody)] =
        [
            new("release", "Release the seat of this server", new SeatDeactivationBody(null, "Moving to a new server")),
            new("online", "Release and report it to the license service", new SeatDeactivationBody(null, "Replaced laptop", true)),
        ],
        [typeof(PluginLicenseOptions)] =
        [
            new("defaults", "Defaults", new PluginLicenseOptions()),
            new("user", "Warn 60 days ahead; the license e-mail must be the chosen account's", new PluginLicenseOptions(60, LicenseEmailRules.SpecificUser,
                "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab")),
        ],
        [typeof(DecidePluginPermissionsRequest)] =
        [
            new("grant", "Grant a network host and a network endpoint at its address", new DecidePluginPermissionsRequest(
            [
                new PluginPermissionDecision("network:api.github.com", true),
                new PluginPermissionDecision("network:@qdrant", true, "http://qdrant.internal:6333"),
            ])),
            new("deny", "Deny starting processes", new DecidePluginPermissionsRequest([new PluginPermissionDecision("capability:process.start", false)])),
        ],
        [typeof(SetPluginCredentialRequest)] = [new("token", "Store an API token", new SetPluginCredentialRequest("ghp_0123456789abcdefghijklmnopqrstuvwxyz"))],
        [typeof(ContextIndex.Infrastructure.Plugins.Data.PluginDataQuotaRequest)] =
        [
            new("limit", "At most 512 MB and one million entries", new ContextIndex.Infrastructure.Plugins.Data.PluginDataQuotaRequest(512, 1_000_000)),
            new("defaults", "Back to the defaults", new ContextIndex.Infrastructure.Plugins.Data.PluginDataQuotaRequest(null, null)),
        ],
        [typeof(DatabaseConnectorRequest)] =
        [
            new("tls", "PostgreSQL with TLS and a separate runtime role", new DatabaseConnectorRequest
            {
                Name = "PostgreSQL", Host = "db.example.internal", Port = 5432, Username = "contextindex_admin", Password = "change-me", RuntimeUsername = "contextindex_app",
                RuntimePassword = "change-me-too", SslMode = ConnectorSslModes.Require, CertificateValidation = ConnectorCertificateValidation.Full, MaintenanceDatabase = "postgres",
            }),
            new("local", "Local PostgreSQL without TLS", new DatabaseConnectorRequest
            {
                Name = "PostgreSQL", Host = "127.0.0.1", Port = 5432, Username = "postgres", Password = "postgres", SslMode = ConnectorSslModes.Disable,
                CertificateValidation = ConnectorCertificateValidation.None, MaintenanceDatabase = "postgres",
            }),
        ],
        [typeof(UsageStatisticsEnabledRequest)] = [new("on", "Enabled", new UsageStatisticsEnabledRequest(true)), new("off", "Disabled", new UsageStatisticsEnabledRequest(false))],
        [typeof(UsageStatisticsFeatureUsageRequest)] = [new("on", "Include feature usage", new UsageStatisticsFeatureUsageRequest(true)),
            new("off", "Basic statistics only", new UsageStatisticsFeatureUsageRequest(false))],
        [typeof(SetPluginUsageSharingRequest)] = [new("on", "Enabled", new SetPluginUsageSharingRequest(true)), new("off", "Disabled", new SetPluginUsageSharingRequest(false))],
        [typeof(DatabaseConnectorTestRequest)] =
        [
            new("saved", "Test the saved profile (read-only checks)", new DatabaseConnectorTestRequest()),
            new("probe", "Also create and drop a temporary database", new DatabaseConnectorTestRequest { AllowProvisioningProbe = true }),
        ],
        [typeof(Infrastructure.Persistence.ManagementDatabaseRequest)] =
        [
            new("saved", "PostgreSQL through the saved connection", new Infrastructure.Persistence.ManagementDatabaseRequest
            {
                Provider = "postgresql", UseSavedConnection = true, DatabaseName = "contextindex",
            }),
            new("manual", "PostgreSQL with a connection string", new Infrastructure.Persistence.ManagementDatabaseRequest
            {
                Provider = "postgresql", ConnectionString = "Host=db.example.internal;Database=contextindex;Username=ci_owner;Password=change-me",
            }),
            new("sqlite", "The SQLite file in the data directory", new Infrastructure.Persistence.ManagementDatabaseRequest { Provider = "sqlite" }),
        ],
        [typeof(ProjectStorageDefaults)] =
        [
            new("sqlite", "New projects use SQLite", new ProjectStorageDefaults { DefaultProvider = ProjectStorageProviders.Sqlite }),
            new("postgresql", "New projects use PostgreSQL", new ProjectStorageDefaults { DefaultProvider = ProjectStorageProviders.PostgreSql }),
        ],
        [typeof(StorageCleanupRequest)] =
        [
            new("selected", "Remove two listed leftovers", new StorageCleanupRequest(["row:3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90", "sqlite:shop-backend-3f2a9c1b.db"], false,
                ProjectStorageCleanupService.Confirmation)),
            new("all", "Remove every listed leftover", new StorageCleanupRequest(null, true, ProjectStorageCleanupService.Confirmation)),
        ],
        [typeof(StoragePlanRequest)] =
        [
            new("copy", "Copy to PostgreSQL", new StoragePlanRequest(ProjectStorageProviders.PostgreSql, "copy")),
            new("reindex", "Rebuild in SQLite from the sources", new StoragePlanRequest(ProjectStorageProviders.Sqlite, "reindex")),
        ],
        [typeof(StorageChangeRequest)] =
        [
            new("copy", "Copy the data to PostgreSQL", new StorageChangeRequest { TargetProvider = ProjectStorageProviders.PostgreSql, Method = "copy", Confirmed = true, ConfirmProjectName = "Shop backend" }),
        ],
        [typeof(StorageRevertRequest)] = [new("revert", "Back to a retired database", new StorageRevertRequest(Guid.Parse("3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90"), "Shop backend"))],
        [typeof(StorageConfirmationRequest)] = [new("confirm", "Confirm with the project name", new StorageConfirmationRequest("Shop backend"))],
        [typeof(UpdateSettings)] = [new("defaults", "Defaults", new UpdateSettings())],
        [typeof(UpdateDownloadRequest)] = [new("version", "Download a release", new UpdateDownloadRequest("0.9.0"))],
        [typeof(UpdateInstallRequest)] =
        [
            new("sqlite", "Install a release", new UpdateInstallRequest("0.9.0")),
            new("postgresql", "Install with confirmed PostgreSQL backups", new UpdateInstallRequest("0.9.0", ConfirmBackup: true)),
        ],
        [typeof(MonitoringSettings)] = [new("defaults", "Defaults", new MonitoringSettings())],
        [typeof(ReferenceQueryRequest)] =
        [
            new("query", "Expect a document for a question", new ReferenceQueryRequest("how are orders cancelled", "docs/architecture/orders.md", "shop-docs", "hybrid")),
        ],
        [typeof(CreateConversationRequest)] =
        [
            new("all", "Every readable project", new CreateConversationRequest { Title = "Order cancellation", ScopeMode = "all" }),
            new("projects", "Two projects, lower temperature", new CreateConversationRequest
            {
                Title = "Payment errors", ScopeMode = "projects", ProjectIds = ["shop-backend", "shop-docs"], Options = new ChatGenerationOptions { Temperature = 0.2, MaxOutputTokens = 1024 },
            }),
        ],
        [typeof(UpdateConversationRequest)] =
        [
            new("rename", "Rename", new UpdateConversationRequest { Title = "Order cancellation (refunds)" }),
            new("web", "Allow web search", new UpdateConversationRequest { WebSearch = true }),
            new("documentation", "Answer from the documentation only", new UpdateConversationRequest { DocumentationOnly = true }),
        ],
        [typeof(AskRequest)] =
        [
            new("question", "Ask a question", new AskRequest { Question = "Which tables does the order cancellation write to?", UiLanguage = "en" }),
            new("regenerate", "Replace the last answer", new AskRequest { Question = "Which tables does the order cancellation write to?", Regenerate = true }),
        ],
        [typeof(UpdateMemoryRequest)] =
        [
            new("replace", "Replace the memory", new UpdateMemoryRequest { Enabled = true, Memory = "- Our main database is PostgreSQL 16.\n- Answer in short bullet points." }),
            new("off", "Switch the memory off", new UpdateMemoryRequest { Enabled = false }),
        ],
        [typeof(ChatConsentRequest)] =
        [
            new("allow", "Allow searching two projects", new ChatConsentRequest { Allow = true, ProjectIds = ["shop-backend", "shop-docs"] }),
            new("allow-once", "Allow once (this answer only)", new ChatConsentRequest { Allow = true, Once = true }),
            new("decline", "Decline", new ChatConsentRequest { Allow = false }),
        ],
        [typeof(ChatFeedbackRequest)] =
        [
            new("up", "Helpful", new ChatFeedbackRequest { Feedback = "up" }),
            new("down", "Not helpful", new ChatFeedbackRequest { Feedback = "down" }),
            new("clear", "Remove the rating", new ChatFeedbackRequest { Feedback = "" }),
        ],
        [typeof(SaveChatSettingsRequest)] = [new("defaults", "Defaults", new SaveChatSettingsRequest { Settings = new ChatSettings() })],
        [typeof(ChatModelDownloadRequest)] =
        [
            new("catalog", "A model of the built-in catalog", new ChatModelDownloadRequest { CatalogId = "qwen2.5-7b-instruct-q4_k_m", LicenseAccepted = true }),
            new("huggingface", "A GGUF file from Hugging Face", new ChatModelDownloadRequest
            {
                Repository = "Qwen/Qwen2.5-7B-Instruct-GGUF", FileName = "qwen2.5-7b-instruct-q4_k_m.gguf", Revision = "main", LicenseAccepted = true,
            }),
        ],
        [typeof(ContextIndex.Infrastructure.Embeddings.HfEmbeddingDownloadRequest)] =
        [
            new("int8", "The int8 export of multilingual-e5-small (MIT, no acceptance needed)", new ContextIndex.Infrastructure.Embeddings.HfEmbeddingDownloadRequest
            {
                Repository = "Xenova/multilingual-e5-small", File = "onnx/model_quantized.onnx", Revision = "main",
            }),
            new("license", "A model whose license must be accepted", new ContextIndex.Infrastructure.Embeddings.HfEmbeddingDownloadRequest
            {
                Repository = "onnx-community/embeddinggemma-300m-ONNX", File = "onnx/model_q4.onnx", LicenseAccepted = true,
            }),
        ],
        [typeof(SetModelDeviceRequest)] =
        [
            new("automatic", "Automatic (default GPU)", new SetModelDeviceRequest(null)),
            new("cpu", "CPU only", new SetModelDeviceRequest("cpu")),
        ],
        [typeof(SetEmbeddingDeviceRequest)] =
        [
            new("automatic", "Automatic", new SetEmbeddingDeviceRequest("auto")),
            new("cpu", "CPU only", new SetEmbeddingDeviceRequest("cpu")),
        ],
        [typeof(SetEmbeddingIdleUnloadRequest)] =
        [
            new("minutes", "Unload after 30 minutes without use", new SetEmbeddingIdleUnloadRequest(30)),
            new("never", "Never unload automatically", new SetEmbeddingIdleUnloadRequest(0)),
            new("default", "Use the configured default", new SetEmbeddingIdleUnloadRequest(null)),
        ],
        [typeof(SetEmbeddingConsistencyRequest)] =
        [
            new("pause", "Pause and notify (the default)", new SetEmbeddingConsistencyRequest("pause", null)),
            new("switch", "Switch the vector space, stricter threshold", new SetEmbeddingConsistencyRequest("switch-space", 0.9999)),
        ],
        [typeof(SetEmbeddingVectorChecksRequest)] =
        [
            new("defaults", "Weekly spot checks, a decision after 7 days", new SetEmbeddingVectorChecksRequest(null, null)),
            new("daily", "Daily spot checks, a decision after 3 days", new SetEmbeddingVectorChecksRequest(24, 3)),
        ],
        [typeof(DecideEmbeddingVectorSpaceRequest)] =
        [
            new("here", "Re-embed on this machine's device", new DecideEmbeddingVectorSpaceRequest("re-embed-here")),
            new("wait", "Keep waiting for the device", new DecideEmbeddingVectorSpaceRequest("keep-waiting")),
        ],
        [typeof(SetEmbeddingDevicePoolRequest)] =
        [
            new("all", "All suitable devices", new SetEmbeddingDevicePoolRequest(null)),
            new("chosen", "Two GPUs and the NPU", new SetEmbeddingDevicePoolRequest(["gpu:pci:10de-2c59-1", "gpu:pci:1002-150e-1", "gpu:npu:1022-17f0"])),
        ],
        [typeof(SetEmbeddingSessionsRequest)] =
        [
            new("automatic", "Automatic", new SetEmbeddingSessionsRequest(null)),
            new("four", "Four sessions per GPU", new SetEmbeddingSessionsRequest(4)),
        ],
        [typeof(SetEmbeddingPlacementRequest)] =
        [
            new("builtin", "The built-in placement", new SetEmbeddingPlacementRequest(null, null)),
            new("plugin", "A plugin's strategy with its settings",
                new SetEmbeddingPlacementRequest("acme.gpu/embedding-replicas", new Dictionary<string, string> { ["gpus"] = "uuid:4f0c2a1e9b7d4c3a8e6f5d2b1a0c9e8d" })),
        ],
        [typeof(SwitchEmbeddingVectorSpaceRequest)] =
        [
            new("cpu", "Re-embed on the CPU", new SwitchEmbeddingVectorSpaceRequest("cpu")),
            new("gpu", "Re-embed on a GPU", new SwitchEmbeddingVectorSpaceRequest("gpu:uuid:4f0c2a1e9b7d4c3a8e6f5d2b1a0c9e8d")),
        ],
        [typeof(InstallDirectMlRequest)] =
        [
            new("accept", "Accept the license shown by the download", new InstallDirectMlRequest(true, "4e1f8a7b2c9d0e3f5a6b7c8d9e0f1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f")),
        ],
        [typeof(ContextIndex.Infrastructure.Npu.InstallNpuProviderRequest)] =
        [
            new("amd", "NPU support for AMD Ryzen AI (VitisAI)", new ContextIndex.Infrastructure.Npu.InstallNpuProviderRequest("VitisAIExecutionProvider")),
            new("intel", "NPU support for Intel Core Ultra (OpenVINO)", new ContextIndex.Infrastructure.Npu.InstallNpuProviderRequest("OpenVINOExecutionProvider")),
        ],
        [typeof(LoadModelRequest)] = [new("model", "Load a model", new LoadModelRequest("qwen2.5-7b-instruct-q4_k_m"))],
        [typeof(EjectModelRequest)] =
        [
            new("eject", "Unload when idle", new EjectModelRequest("qwen2.5-7b-instruct-q4_k_m")),
            new("force", "Unload now, stopping a running answer", new EjectModelRequest("qwen2.5-7b-instruct-q4_k_m", Force: true)),
        ],
        [typeof(WebSearchSettings)] = [new("defaults", "Defaults", new WebSearchSettings())],
        [typeof(SecretRequest)] =
        [
            new("store", "Store a token", new SecretRequest("hf_xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")),
            new("remove", "Remove (null)", new SecretRequest(null)),
        ],
        [typeof(NotificationSettingsUpdate)] = [new("defaults", "Defaults (stored secrets are kept)", new NotificationSettingsUpdate { Settings = new NotificationSettings() })],
        [typeof(TestRequest)] =
        [
            new("email", "Test e-mail to an address", new TestRequest("email", "ops@example.com")),
            new("default", "Test to your own address", new TestRequest()),
        ],
        [typeof(WebhookRequest)] =
        [
            new("teams", "Microsoft Teams channel, warnings and errors", new WebhookRequest
            {
                Name = "Ops channel", Url = "https://example.webhook.office.com/webhookb2/abc", Format = WebhookFormats.Teams, MinSeverity = "warning", EventTypes = ["indexing.failed"],
            }),
            new("signed", "Generic JSON with an HMAC signature", new WebhookRequest
            {
                Name = "Incident bot", Url = "https://hooks.example.com/contextindex", Format = WebhookFormats.Generic, SigningKey = "a-long-random-signing-key", MinSeverity = "error",
            }),
        ],
        [typeof(AdminTelegramRequest)] =
        [
            new("set", "Set the chat id", new AdminTelegramRequest("123456789")),
            new("remove", "Remove (null)", new AdminTelegramRequest(null)),
        ],
        [typeof(PreferenceChange[])] =
        [
            new("email", "Failed indexing runs by e-mail", new[] { new PreferenceChange("indexing.failed", NotificationChannels.Email, true) }),
        ],
        [typeof(IReadOnlyList<PreferenceChange>)] =
        [
            new("email", "Failed indexing runs by e-mail", new[] { new PreferenceChange("indexing.failed", NotificationChannels.Email, true) }),
        ],
        [typeof(List<PreferenceChange>)] =
        [
            new("email", "Failed indexing runs by e-mail", new[] { new PreferenceChange("indexing.failed", NotificationChannels.Email, true) }),
        ],
        [typeof(MySettingsUpdate)] =
        [
            new("quiet", "Quiet hours 22:00-07:00 in Berlin", new MySettingsUpdate { QuietHoursStart = 22, QuietHoursEnd = 7, TimeZoneId = "Europe/Berlin", Language = "de" }),
        ],
    };
}
