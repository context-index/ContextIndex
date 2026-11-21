using System.Globalization;
using System.Reflection;

namespace ContextIndex.Core.Text;

/// <summary>
/// User-facing validation and domain messages of the services, as English composite format strings. The field name is
/// the message code: the web UI translates a message by matching it against these templates and looking up the resource
/// <c>Svc_&lt;Code&gt;</c> (with the same placeholders) in the UI culture. The HTTP API and MCP return the English text.
/// Services must format these templates with <see cref="Format"/> instead of writing literal messages.
/// </summary>
public static class ServiceMessages
{
    // ------------------------------------------------------------------ projects
    public const string ProjectIdInvalid = "Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).";
    public const string ProjectNameRequired = "A name of 1-120 characters is required.";
    public const string ProjectDescriptionTooLong = "The description is limited to 2000 characters.";
    public const string ProjectIntervalRange = "The interval must be between 1 and 10080 minutes.";
    public const string ProjectTooManyFolders = "A project can have at most 64 source folders.";
    public const string FolderNameDuplicate = "Folder name '{0}' is used twice.";
    public const string FolderConfiguredTwice = "The folder '{0}' is configured more than once with the same mode.";
    public const string LinkInvalidProjectId = "Invalid linked project id '{0}'.";
    public const string LinkToItself = "A project cannot link to itself.";
    public const string FolderNameInvalid = "Use 1-63 lowercase letters, digits, '-' or '_'.";
    public const string RemoteRefRequired = "A branch, tag or commit is required for remote mirrors.";
    public const string FolderPathRequired = "An absolute folder path is required.";
    public const string FolderPathNotAbsolute = "The path must be absolute (as seen by the server).";
    public const string FolderPathMissing = "The folder does not exist or is not accessible to the server.";
    public const string GitRefRequired = "A branch, tag or commit is required when indexing a Git ref.";
    public const string GitRefInvalid = "The Git ref contains unsupported characters.";
    public const string FolderMaxFileSizeRange = "The maximum file size must be between 1 KB and 100 MB.";
    public const string FolderExtensionInvalid = "'{0}' is not a valid file extension (e.g. .md).";
    public const string FolderExcludesTooMany = "Too many or too long exclusion patterns.";
    public const string ProjectIdExists = "A project with id '{0}' already exists.";
    public const string ProjectCreateAdminOnly = "Only administrators can create projects.";
    public const string ProjectDeleteAdminOnly = "Only administrators can delete projects.";
    public const string ProjectCannotManage = "You cannot manage project '{0}'.";
    public const string ProjectNotFound = "Project '{0}' was not found.";
    public const string ProjectLocationAdminOnly = "Only administrators can add folders or change folder paths, Git modes, remote URLs or file extensions.";
    public const string ProjectLinkRejected = "Unknown project or no permission to link it: {0}";
    public const string WorktreeMixingBlocked =
        "Folders {0} are different worktrees or branches ({1}) of the same Git repository, and this server blocks mixing them in one project " +
        "(setting 'Worktree mixing'). Put each worktree/branch into its own project, index the other branch as a committed snapshot " +
        "(Git mode 'Ref' with the branch name), or disable one of the folders.";

    // ------------------------------------------------------------------ users, permissions, API keys
    public const string RoleUnknown = "Unknown role.";
    public const string UserNotFound = "User not found.";
    public const string UserCannotDemoteSelf = "You cannot disable or demote your own account.";
    public const string UserLastEnabledAdministrator = "At least one enabled administrator is required.";
    public const string UserCannotDeleteSelf = "You cannot delete your own account.";
    public const string UserLastAdministrator = "At least one administrator is required.";
    public const string PasswordChangeSignIn = "Sign in to change your password.";
    public const string PermissionUseRevoke = "Use revoke to remove access.";
    public const string PermissionPrincipalRequired = "A principal is required.";
    public const string PermissionUnknownUser = "Unknown user.";
    public const string PermissionNotFound = "Permission not found.";
    public const string AdministratorRequired = "Administrator permission is required.";
    public const string ApiKeySignInRequired = "API keys can only be created by signed-in users.";
    public const string ApiKeyOtherUsersAdminOnly = "Only administrators can create keys for other users.";
    public const string ApiKeyNameRequired = "A name of 1-100 characters is required.";
    public const string ApiKeyExpiryRange = "Expiry must be between 1 and 3650 days.";
    public const string ApiKeyUnknownProjects = "Unknown project(s): {0}";
    public const string ApiKeyProjectsNotReadable = "You can only scope keys to projects you can read.";
    public const string ApiKeyManageSignIn = "Sign in to manage API keys.";
    public const string ApiKeyNotFound = "API key not found.";
    public const string ApiKeyCannotRevoke = "You cannot revoke this key.";

    // ------------------------------------------------------------------ settings and embedding profiles
    public const string SettingsIntervalRange = "The default interval must be between 1 and 10080 minutes.";
    public const string SettingsDebounceRange = "The watch debounce must be between 1 and 600 seconds.";
    public const string SettingsRetryRange = "Retry attempts must be between 1 and 10.";
    public const string SettingsChunkTargetRange = "The chunk target must be between 200 and 8000 characters.";
    public const string SettingsChunkMaxRange = "The chunk maximum must be at least the target and at most 16000.";
    public const string SettingsPageSizeRange = "Search page sizes must be between 1 and 50 (default ≤ maximum).";
    public const string SettingsSearchModeInvalid = "The default search mode must be hybrid, keyword or semantic.";
    public const string SettingsGraphDepthInvalid = "Graph depth limits are invalid.";
    public const string SettingsGraphNodesInvalid = "Graph node limits are invalid.";
    public const string SettingsRetentionRange = "Retention periods are out of range.";
    public const string SettingsExtensionInvalid = "'{0}' is not a valid extension.";
    public const string SettingsTooManyExcludes = "Too many exclusion patterns.";
    public const string ProfileIdRequired = "A profile id of 1-64 characters is required.";
    public const string ProfileProviderModelRequired = "Provider and model are required.";
    public const string ProfileBatchSizeRange = "The batch size must be between 1 and 256.";
    public const string ProfileMaxTokensRange = "The maximum input tokens must be between 16 and 8192.";
    public const string ProfileInUse = "The profile is used by at least one project.";
    public const string ProjectEmbeddingProfileUnknown = "The embedding profile '{0}' does not exist.";
    public const string EmbeddingTargetAmbiguous = "Choose exactly one target: an embedding profile, a catalog model or the default profile.";
    public const string EmbeddingModelUnknown = "Unknown embedding model '{0}'.";
    public const string EmbeddingModelNotInstalled = "The embedding model '{0}' is not installed. Download it first (Administration > Embedding models).";
    public const string EmbeddingModelAdminOnly = "Only administrators can add a catalog model as an embedding profile.";
    public const string EmbeddingChangeAdminOnly = "Only administrators can change the embedding models of projects here.";
    public const string EmbeddingChangeNoProjects = "Select at least one project.";
    public const string EmbeddingChangeSelectionConflict = "Either select projects or change all projects, not both.";
    public const string EmbeddingChangeConfirmationRequired = "Changing all projects requires the confirmation phrase '{0}'.";

    // ------------------------------------------------------------------ knowledge
    public const string EntityNotFound = "No indexed entity matches '{0}'.";
    public const string EntityAmbiguous = "'{0}' matches {1} entities. Use one of the keys.";
    public const string EntityNotATable = "'{0}' resolves to a {1}, not a table or view.";
    public const string MinimumCertaintyInvalid = "minimumCertainty must be verified, documented or inferred.";

    // ------------------------------------------------------------------ architecture and graph explorer
    public const string ExplorerProjectRequired = "Choose exactly one project for the file graph.";
    public const string ExplorerFocusRequired = "An entity key or name is required for the knowledge graph.";
    public const string ExplorerDirectionInvalid = "direction must be both, outgoing or incoming.";
    public const string ExplorerFileNotFound = "No indexed file matches '{0}'.";
    public const string ExplorerTooManyExpansions = "At most {0} expanded nodes are supported per request.";

    // ------------------------------------------------------------------ database connectors and project databases
    public const string ConnectorExists = "A {0} connection profile already exists. Edit or replace it; a second profile is not allowed.";
    public const string ConnectorTypeUnavailable = "The connector type '{0}' is not available in this build.";
    public const string ConnectorProfileMissing = "No {0} connection profile exists.";
    public const string ConnectorChangedConcurrently = "The connection profile was changed by someone else. Reload it and apply your changes again.";
    public const string ConnectorInUse = "The connection profile is used by {0} project(s) ({1}). Move them to another database first.";
    public const string ConnectorHostInvalid = "Enter a host name or IP address.";
    public const string ConnectorPortRange = "The port must be between 1 and 65535.";
    public const string ConnectorRoleInvalid = "Enter a valid PostgreSQL role name.";
    public const string ConnectorPasswordRequired = "A password is required.";
    public const string ConnectorPasswordTooLong = "The password is too long.";
    public const string ConnectorRuntimeRoleSame = "The runtime role must differ from the provisioning role (or be left empty).";
    public const string ConnectorTlsModeInvalid = "TLS mode must be disable, prefer or require.";
    public const string ConnectorValidationInvalid = "Certificate validation must be none, ca or full.";
    public const string ConnectorCertificateMissing = "Select a certificate file from the certificates folder of the data directory.";
    public const string ConnectorConnectTimeoutRange = "The connection timeout must be between 1 and 300 seconds.";
    public const string ConnectorCommandTimeoutRange = "The command timeout must be between 1 and 3600 seconds.";
    public const string ConnectorDatabaseNameInvalid = "Enter a valid database name.";
    public const string ConnectorNameTooLong = "The name is too long.";
    public const string ConnectorAdministratorRequired = "Administrator permission is required to manage database connections.";
    public const string StorageProviderInvalid = "The database provider must be sqlite, postgresql or shared.";
    public const string StorageFallbackSqliteOnly = "A confirmed fallback always uses SQLite.";
    public const string StorageSharedNotAllowed = "New projects cannot use the shared database: compatibility mode is not enabled (ContextIndex:Storage:AllowSharedStorage).";
    public const string StorageSqliteCreateFailed = "The SQLite database of the project could not be created. Check free disk space and permissions of the data directory.";
    public const string StoragePostgresNotInBuild = "PostgreSQL is not available in this build.";
    public const string StoragePostgresNotConfigured = "No PostgreSQL connection is configured (Administration → Database connections).";
    public const string StoragePostgresNotVerified = "The PostgreSQL connection could not be verified.";
    public const string StorageNoFreeName = "No free database name could be found on the server.";
    public const string StorageProvisioningFailed = "Provisioning the PostgreSQL database failed: {0}";
    public const string StorageProvisioningUnavailable = "PostgreSQL cannot provision a database for this project. The project was not created. You can use SQLite instead (explicit confirmation required) and move the project to PostgreSQL later.";
    public const string StorageMaxDatabases = "The maximum number of project databases has been reached.";
    public const string StorageTargetRequired = "Choose the target database provider.";
    public const string StorageTargetInvalid = "The target must be a dedicated SQLite or PostgreSQL database.";
    public const string StorageMethodInvalid = "The method must be copy (migrate data) or reindex (rebuild from sources).";
    public const string StorageChangeRunning = "Another database change of this project is already running.";
    public const string StorageCopySourceUnreadable = "The current database cannot be read, so its data cannot be copied. Use reindex instead.";
    public const string StorageReindexSourceUnreadable = "The current database cannot be read; the project will be rebuilt from its source folders.";
    public const string StorageDiskSpace = "Not enough free disk space for the new SQLite database (about {0} MB needed, {1} MB free).";
    public const string StorageDiskSpaceUnknown = "The free disk space could not be determined.";
    public const string StorageAlreadySqlite = "The project already uses a dedicated SQLite database; the change rebuilds it into a new SQLite file.";
    public const string StoragePostgresProblem = "PostgreSQL: {0}";
    public const string StorageNotEncrypted = "The PostgreSQL connection is not encrypted with TLS.";
    public const string StorageReindexWarning = "Reindexing rebuilds documents, chunks, embeddings and relationships from the source folders. Knowledge that cannot be reproduced from the current sources (files deleted or changed since the last run, history of earlier runs, analyzer state) is not carried over.";
    public const string StorageNoSourceFolders = "The project has no enabled source folders to rebuild from.";
    public const string StorageCopyWarning = "Copying keeps documents, chunks, facts, relationships, analyzer state and vectors with their identifiers inside the new database. Knowledge ids shown in links or bookmarks change because they include the database slot.";
    public const string StorageVectorsCopied = "Vectors of {0} embedding models are copied; vectors of models no longer in use are pruned later.";
    public const string StorageOriginalKept = "The current database is kept unchanged until the new one is validated, and is not deleted automatically afterwards.";
    public const string StorageConfirmWarning = "Confirm the warning before changing the database.";
    public const string StorageConfirmNameChange = "Type the project name exactly to confirm the database change.";
    public const string StorageCannotChange = "The database cannot be changed: {0}";
    public const string StorageJobWaiting = "Waiting to start.";
    public const string StorageTargetCreateFailed = "The new {0} database could not be created: {1}";
    public const string StorageJobNotFound = "The database change was not found.";
    public const string StorageConfirmName = "Type the project name exactly to confirm.";
    public const string StorageChangeInProgress = "A database change of this project is running.";
    public const string StorageDatabaseNotFound = "The database was not found.";
    public const string StorageOnlyRetiredReactivate = "Only a retired database of the project can be reactivated.";
    public const string StorageRetiredMissing = "The retired database no longer exists.";
    public const string StorageAlreadyShared = "The project already uses the shared database.";
    public const string StorageProjectIndexing = "The project is being indexed; try again when the run has finished.";
    public const string StorageOnlyRetiredDelete = "Only retired or failed databases can be removed; the active database of a project cannot be deleted.";
    public const string StorageStillShared = "The project still uses the shared database.";
    public const string StorageAdministratorRequired = "Administrator permission is required to change project databases.";
    public const string JobRestarted = "The application was restarted while the change was running.";
    public const string JobWaitingForIndexing = "Waiting until the project is not being indexed.";
    public const string JobCancelled = "The change was cancelled.";
    public const string JobSourceChanged = "The project's database changed after the job was queued.";
    public const string JobTargetNotEmpty = "The new database is not empty.";
    public const string JobCopying = "Copying documents, chunks, facts and relationships.";
    public const string JobCopied = "Copied {0} of {1} documents.";
    public const string JobCopyingVectors = "Copying vectors.";
    public const string JobRebuilding = "Rebuilding the knowledge from the source folders.";
    public const string JobValidating = "Validating record counts, relationships and search.";
    public const string JobValidationFailed = "Validation failed: {0}";
    public const string JobSwitching = "Switching the project to the new database.";
    public const string JobDoneFromShared = "The project now uses its own database. Its rows in the shared database were kept and can be removed by an administrator.";
    public const string JobDone = "The project now uses the new database. The previous database was kept and can be reactivated or removed by an administrator.";
    public const string JobReindexFinished = "Reindexing finished: {0}. {1}";
    public const string JobRolledBackRemoved = "The project still uses its original database. The new database was removed.";
    public const string JobRolledBack = "The project still uses its original database.";
    public const string JobDatabaseError = "A database error occurred: {0}";
    public const string JobUnexpectedError = "An unexpected error occurred ({0}); see the server log.";
    public const string StorageBeingProvisioned = "The knowledge database of project '{0}' is still being provisioned.";
    public const string StorageDatabaseUnavailable = "The {0} knowledge database of project '{1}' is unavailable. It was not replaced by another database; check the database server and the connection profile.";
    public const string StorageQueryTimeout = "The project's knowledge database did not answer within {0} seconds.";
    public const string StorageQueryError = "The project's knowledge database returned an error.";
    public const string StorageProjectNotManageable = "Project '{0}' was not found or you cannot manage it.";
    public const string StorageHealthy = "Connected and read the knowledge schema in {0} ms.";
    public const string StorageHealthTimeout = "The database did not answer within 30 seconds.";
    public const string StorageHealthError = "The database could not be opened or read; see the server log.";
    public const string StorageProviderNotInBuild = "The {0} provider is not available in this build.";
    public const string StorageNoConnectorForProject = "The PostgreSQL database of project '{0}' cannot be opened: no PostgreSQL connection profile is configured.";
    public const string StoragePostgresBusy = "Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).";
    public const string PgAccepted = "The server {0} accepted the connection.";
    public const string PgSignedIn = "Signed in as '{0}'.";
    public const string PgReachable = "The server {0} is reachable.";
    public const string PgNotTestedUnreachable = "Not tested (the server could not be reached).";
    public const string PgVersionUnsupported = "PostgreSQL {0} is not supported; version {1} or later is required.";
    public const string PgSuperuser = "'{0}' is a superuser (a role with only CREATEDB is sufficient and safer).";
    public const string PgCreateDb = "'{0}' has the CREATEDB privilege.";
    public const string PgNoCreateDb = "'{0}' cannot create databases. Grant it with: ALTER ROLE {1} CREATEDB;";
    public const string PgVectorMissing = "The pgvector extension is not installed on the server. Install the pgvector package for this PostgreSQL version.";
    public const string PgVectorNotTested = "Not tested (pgvector is not available).";
    public const string PgVectorAvailable = "pgvector {0} is available.";
    public const string PgVectorSuperuser = "Superusers can enable pgvector in new databases.";
    public const string PgVectorTrusted = "pgvector is a trusted extension: the owner of a new project database can enable it.";
    public const string PgVectorTemplate = "pgvector {0} is installed in template1: new project databases inherit it.";
    public const string PgVectorTrustedNoCreate = "pgvector is trusted, but this role cannot create (and own) databases.";
    public const string PgVectorUntrusted = "pgvector is not a trusted extension on this server: only a superuser can enable it. Install it into template1 (new databases inherit it) or mark it trusted.";
    public const string PgSchemaOwner = "Project databases are owned by this role, so it can create and migrate their schema.";
    public const string PgSchemaNoCreateDb = "Without CREATEDB this role cannot own project databases and their schema.";
    public const string PgNotTestedNoConnection = "Not tested (no connection).";
    public const string PgProbeNoCreateDb = "Not run (this role cannot create databases).";
    public const string PgProbeNotAuthorized = "Not run. Authorize the provisioning test to create and remove a temporary database.";
    public const string PgTimeoutPlain = "The server did not respond within {0} seconds.";
    public const string PgAuthFailed = "Authentication failed for '{0}': check the user name and password (and pg_hba.conf for this client address).";
    public const string PgMaintenanceMissing = "The maintenance database '{0}' does not exist on {1}.";
    public const string PgRefusesConnections = "The server {0} refused new connections ({1}). Try again later.";
    public const string PgRejected = "The server rejected the connection: {0}";
    public const string PgTimeoutListen = "{0} did not respond within {1} seconds. Check host name, port, firewall and that PostgreSQL listens on this address.";
    public const string PgTlsHandshake = "The TLS handshake with {0} failed: the server certificate could not be validated ({1}). Select the issuing root certificate, use a host name that matches the certificate, or relax the validation.";
    public const string PgHostUnknown = "The host name '{0}' could not be resolved.";
    public const string PgRefused = "Connection to {0} was refused: no PostgreSQL server listens on this port.";
    public const string PgTimedOut = "Connection to {0} timed out. Check the firewall and network route.";
    public const string PgTimeoutShort = "{0} did not respond within {1} seconds. Check host name, port and firewall.";
    public const string PgTlsNotNegotiated = "TLS could not be negotiated with {0}: {1} Choose a different TLS mode or enable SSL on the server.";
    public const string PgCouldNotConnect = "Could not connect to {0}: {1}.";
    public const string PgTlsVerified = "Encrypted with {0} ({1}); {2}.";
    public const string PgTlsValidatedFull = "certificate and host name validated";
    public const string PgTlsValidatedCa = "certificate chain validated (host name not checked)";
    public const string PgTlsNotValidated = "encrypted, but the server certificate is NOT validated";
    public const string PgTlsNotValidatedPrefer = "encrypted, but the server certificate is NOT validated (TLS mode prefer)";
    public const string PgTlsDisabled = "TLS is disabled for this profile: credentials and data travel unencrypted.";
    public const string PgTlsMissing = "The server did not negotiate TLS: the connection is unencrypted. Enable ssl on the server or use TLS mode require.";
    public const string PgNoRuntimeRole = "No separate runtime role is configured: the provisioning role also reads and writes project databases.";
    public const string PgRuntimeCanCreate = "'{0}' signed in, but it can create databases; a runtime role should not have CREATEDB or superuser.";
    public const string PgRuntimeLeastPrivilege = "'{0}' signed in and has no database creation privileges (least privilege).";
    public const string PgNoProjectDatabases = "No project databases use this connector yet.";
    public const string PgProjectDatabasesOk = "All {0} project database(s) are accessible.";
    public const string PgProjectDatabasesFailed = "{0} of {1} project database(s) are not accessible: {2}.";
    public const string PgProbeOk = "A temporary database was created, pgvector enabled, a table created and used, and the database removed again.";
    public const string PgProbeOkRuntime = "A temporary database was created, pgvector enabled, a table created and used by the runtime role, and the database removed again.";
    public const string PgProbeFailed = "Provisioning failed: {0}";
    public const string PgDatabaseExists = "A database named '{0}' already exists on the server.";

    // ------------------------------------------------------------------ updates
    public const string UpdateChannelInvalid = "The update channel must be stable or prerelease.";
    public const string UpdateIntervalRange = "The check interval must be between {0} and {1} hours.";
    public const string UpdatesDisabledByConfiguration = "Update checks are disabled by the server configuration (ContextIndex:Updates:Allowed=false).";
    public const string UpdateUnknownRelease = "The release '{0}' is not among the releases of the last update check.";
    public const string UpdateNoAssetForPlatform = "Release {0} has no archive for this platform ({1}).";
    public const string UpdateNoChecksums = "Release {0} publishes no SHA256SUMS file; the download cannot be verified and was not started.";
    public const string UpdateContainerDownload = "This instance runs in a container: update it by changing the image version (see the instructions), not by downloading an archive.";
    public const string UpdateDownloadRunning = "A download is already running.";

    // ------------------------------------------------------------------ AI chat and local models
    public const string ChatTemperatureRange = "The temperature must be between 0 and 2.";
    public const string ChatRange = "The value must be between {0} and {1}.";
    public const string ChatBudgetExceedsContext = "The context budget plus the maximum answer length (and 512 tokens for instructions) must fit into the context length.";
    public const string ChatGpuAccelerationInvalid = "GPU acceleration must be auto or off.";
    public const string ChatGpuDeviceInvalid = "The GPU name must contain 1-200 characters without control characters or surrounding spaces.";
    public const string ChatModelRefInvalid ="Invalid model reference (expected provider:name, e.g. local:qwen3-4b-q4km).";
    public const string ChatEndpointInvalid = "The endpoint must be an absolute http(s) URL without credentials, query or fragment.";
    public const string ChatEndpointNotLocal = "Only endpoints on this machine (loopback) are allowed. Allow remote endpoints with an explicit consent first.";
    public const string ChatEndpointRemoteHttps = "Remote endpoints must use HTTPS.";
    public const string ChatRemoteConsentRequired = "Allowing remote endpoints requires confirming that questions and source excerpts will be sent to them.";
    public const string ChatDisabled = "The AI chat is disabled. An administrator can enable it under Administration > Local AI models.";
    public const string ChatDisabledByConfiguration = "The AI chat is disabled by the server configuration (ContextIndex:Chat:Allowed=false).";
    public const string ChatNoModel = "No chat model is selected. An administrator can install a model and choose a default under Administration > Local AI models.";
    public const string ChatModelUnavailable = "The model '{0}' is not available: {1}";
    public const string ChatModelNotInstalled = "The model '{0}' is not installed.";
    public const string ChatProviderUnknown = "No provider handles the model '{0}'.";
    public const string ChatProviderDisabled = "The provider of the model '{0}' is not enabled.";
    public const string ChatBusy = "The model is busy: {0} question(s) are already waiting. Try again in a moment.";
    public const string ChatTimeout = "The answer took longer than {0} seconds and was stopped.";
    public const string ChatQuestionLength = "The question must contain 1-4000 characters.";
    public const string ChatConversationNotFound = "The conversation was not found.";
    public const string ChatTitleLength = "The title must contain 1-200 characters.";
    public const string ChatScopeInvalid = "The scope must be project, projects or all.";
    public const string ChatScopeProjectRequired = "Choose exactly one project for this scope.";
    public const string ChatScopeProjectsRequired = "Choose at least one project for this scope.";
    public const string ChatGenerationRunning = "An answer is already being generated in this conversation.";
    public const string ChatNoGenerationRunning = "No answer is being generated in this conversation.";
    public const string ChatModelUnknown = "Unknown model '{0}'.";
    public const string ChatModelInUse = "The model '{0}' is generating an answer; try again when it has finished.";
    public const string ChatModelNotLoaded = "The model '{0}' is not loaded and automatic loading is off. Please contact your administrator.";
    public const string ChatModelNoRoom = "There is not enough memory to load the model '{0}': it needs about {1}, but only {2} of the memory budget for models are free. Choose another model or try again later.";
    public const string ChatModelTooManyLoaded = "The model '{0}' cannot be loaded now: {1} models are loaded (the limit) and none of them is idle. Choose another model or try again later.";
    public const string ChatModelLoadFailed = "The model '{0}' could not be loaded: {1}";
    public const string ChatModelEjected = "An administrator unloaded the model '{0}' during this answer.";
    public const string ChatModelNotLoadedNow = "The model '{0}' is not loaded.";
    public const string ChatScheduleInvalid = "A schedule needs a name of 1-60 characters, at least one weekday, times as HH:mm and a minimum idle time of 0-1440 minutes.";
    public const string ChatParallelTooMuchMemory = "The model '{0}' needs about {1} with {2} parallel chat(s) at a context of {3} tokens, but the memory budget for models is {4}. Lower its parallel chats or the context length.";
    public const string ChatModelLicenseNotAccepted = "Downloading '{0}' requires accepting its license ({1}).";
    public const string ChatDownloadRunning = "A download of '{0}' is already running.";
    public const string ChatDownloadNotFound = "No download with this id exists.";
    public const string ChatDownloadHostNotAllowed = "Refusing to download from {0}: only HTTPS from {1} is allowed.";
    public const string ChatDownloadNotGguf = "Only .gguf model files can be downloaded.";
    public const string ChatDownloadInvalidName = "'{0}' is not an acceptable model file name.";
    public const string ChatDownloadTooLarge = "The file is {0} bytes; at most {1} bytes are allowed.";
    public const string ChatDownloadNoChecksum = "Hugging Face reports no SHA-256 checksum for '{0}'; the file cannot be verified and was not downloaded.";
    public const string ChatDownloadChecksumMismatch = "Checksum mismatch for '{0}': expected {1}, received {2}. The file was discarded.";
    public const string ChatDownloadSizeMismatch = "'{0}' has {1} bytes instead of the expected {2}. The file was discarded.";
    public const string ChatDownloadDiskSpace = "Not enough free disk space: {0} MB needed, {1} MB available.";
    public const string ChatDownloadGated = "The repository '{0}' is gated: accept its terms on Hugging Face and store a Hugging Face access token, or download the file manually.";
    public const string ChatDownloadRepoInvalid = "Enter a Hugging Face repository as organization/name or https://huggingface.co/organization/name.";
    public const string ChatDownloadRepoNotFound = "The repository '{0}' was not found on Hugging Face (or is private).";
    public const string ChatDownloadFileNotFound = "The repository has no file '{0}' at this revision.";
    public const string ChatDownloadUrlInvalid = "Enter an HTTPS link to a .gguf file on huggingface.co (.../resolve/<revision>/<file>.gguf).";
    public const string ChatDownloadSplitUnsupported = "Split GGUF files (...-00001-of-0000N.gguf) are not supported; choose a single-file quantization.";
    public const string ChatDownloadProjectorUnsupported = "Multimodal projector files (mmproj) are not chat models.";
    public const string ChatDownloadAuxiliaryUnsupported = "Draft, MTP (multi-token prediction) and imatrix files are helpers of a model, not chat models.";
    public const string ChatDownloadNotGgufContent = "The downloaded file is not a GGUF model (wrong file header). The file was discarded.";
    public const string ChatDownloadFailed = "The download failed: {0}";
    public const string ChatDownloadMirrorCatalogOnly = "A download mirror is configured: only catalog models can be downloaded (custom repositories need the Hugging Face API).";
    public const string ChatHuggingFaceUnavailable = "Hugging Face could not be reached: {0}";
    public const string ChatHfTokenInvalid = "The Hugging Face token has an unexpected format (expected hf_...).";
    public const string ChatLimitsBelowDefaults = "The limits for conversations must not be lower than the defaults.";
    public const string ChatWebProviderUnknown = "Unknown web search provider.";
    public const string ChatWebEndpointInvalid = "The web search URL must be an absolute http(s) URL without credentials, query or fragment.";
    public const string ChatWebConsentRequired = "Enabling web search requires confirming that the questions of users who switch it on are sent to the search provider.";
    public const string ChatWebSearchDisabled = "Web search is not enabled by an administrator.";
    public const string ChatWebSearchSkipped = "Web search is on for this conversation but an administrator disabled it; the answer does not use the web.";
    public const string ChatWebSearchFailed = "The web search failed: {0}";
    public const string ChatNoWebResults = "The web search returned no usable results.";
    public const string ChatWebSearchJsonDisabled = "The SearXNG instance refused the JSON format (HTTP 403). Most public instances block it: run a local instance with search.formats: [html, json] (see the web search setup in the chat settings).";
    public const string ChatWebSearchRateLimited = "The SearXNG instance rejected the request (HTTP 429, rate limiter). For a private instance set server.limiter: false.";
    public const string ChatWebTestOk = "SearXNG answers in JSON format: {0} results for the test query.";
    public const string ChatWebTestNoResults = "SearXNG answers in JSON format but returned no results for the test query; check its search engines.";
    public const string ChatWebTestUnreachable = "SearXNG at {0} is not reachable: {1}";
    public const string ChatWebTestFailed = "The SearXNG test failed: {0}";
    public const string ChatToolRoundsExhausted = "The model asked for more project data than one answer allows; the answer uses the data looked up so far.";
    public const string ChatModelNotActive = "The model '{0}' is not activated for the chat.";
    public const string ChatModelFallback = "The model '{0}' of this conversation is no longer available; this answer was generated by '{1}'.";
    public const string ChatNoProjectEvidence = "Nothing relevant was found in the selected projects; the answer is based on the model's general knowledge.";
    public const string ChatRetrievalFailed = "The project search failed: {0}";
    public const string ChatInvalidCitationsWarning = "The answer cites sources that were not retrieved: {0}. They are marked as unverified.";
    public const string ChatNoCitationsWarning = "The answer cites none of the retrieved sources; verify it against the evidence before relying on it.";
    public const string ChatUnknownFilesWarning = "The answer mentions files that are not part of the retrieved evidence: {0}.";
    public const string ChatContextTooSmall = "The context window of the model is too small for all retrieved passages; the lowest-ranked ones were left out.";
    public const string ChatMemoryTooLong = "The memory may contain at most {0} characters.";
    public const string ChatMemoryNotAllowed = "Memory notes are not enabled by an administrator.";
    public const string ChatMemoryRedacted = "Secret-like values were replaced in the memory before it was saved.";
    public const string ChatMemoryShortened = "The memory notes did not fit into the memory budget and were shortened for this answer.";
    public const string ChatNothingToRegenerate = "There is no answer to regenerate in this conversation.";
    public const string ChatAnswerTruncated = "The answer reached the maximum answer length and may be cut off; ask to continue or raise the answer length in the chat settings.";
    public const string ChatFeedbackInvalid = "Feedback must be 'up', 'down' or empty.";
    public const string ChatConsentNotFound = "This access request was not found or has already been answered.";
    /// <summary>Formats a template with invariant culture (the English text that services throw).</summary>
    public static string Format(string template, params object?[] arguments) => string.Format(CultureInfo.InvariantCulture, template, arguments);

    /// <summary>All templates by code.</summary>
    public static IReadOnlyList<(string Code, string Template)> All { get; } = typeof(ServiceMessages)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (f.Name, (string)f.GetRawConstantValue()!))
        .ToList();
}
