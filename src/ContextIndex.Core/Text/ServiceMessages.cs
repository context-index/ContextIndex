// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
    public const string PluginBuildRefused = "This plugin runs only on official ContextIndex releases.";
    public const string PluginFirstPartyRequired = "ContextIndex only accepts plugins signed by ContextIndex.";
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
    public const string MaxFileSizeRange = "The maximum file size must be between 1 KB and 4 GB.";
    public const string FolderMaxFileSizeInheritRange = "The maximum file size must be 0 (the project's or the server's limit) or between 1 KB and 4 GB.";
    public const string FolderExtensionInvalid = "'{0}' is not a valid file extension (e.g. .md).";
    public const string FolderExcludesTooMany = "Too many or too long exclusion patterns.";
    public const string ProjectIdExists = "A project with id '{0}' already exists.";
    public const string ProjectCreateAdminOnly = "Only administrators can create projects.";
    public const string ProjectDeleteAdminOnly = "Only administrators can delete projects.";
    public const string ProjectCannotManage = "You cannot manage project '{0}'.";
    public const string ProjectNotFound = "Project '{0}' was not found.";
    public const string FolderNotFound = "Source folder '{0}' was not found in this project.";
    public const string ProjectBeingDeleted = "Project '{0}' is being deleted.";
    public const string ProjectIdBeingDeleted = "The id '{0}' can be used again when the deletion of the earlier project with this id has finished.";
    public const string ProjectDeletionFailed = "Deleting project '{0}' failed: {1} It is retried when the server starts or when you delete the project again.";
    public const string ProjectDeletionStorageFailed = "The database {0} could not be removed ({1}).";
    public const string ProjectLocationAdminOnly = "Only administrators can add folders or change folder paths, Git modes, remote URLs, Git refs, kinds, file extensions, .gitignore handling or knowledge scopes.";
    public const string RelationsDroppedTargetMissing = "{0} relation(s) were dropped: the target key does not exist in the linked project.";
    public const string RelationsDroppedTargetMissingBy = "{0} relation(s) of '{1}' were dropped: the target key does not exist in the linked project.";
    public const string RelationTargetProjectRejected = "Relation skipped because target project '{0}' is invalid or is not directly linked to the emitting project.";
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
    public const string PasswordChangeThrottled = "Too many wrong current passwords. Try again in 15 minutes.";
    public const string WrongCurrentPassword = "The current password is not correct.";
    public const string RecoveryCodesLocalOnly = "Recovery codes are only available for local accounts; accounts of an identity provider reset their password there.";

    // ------------------------------------------------------------------ sign-in methods
    public const string SignInLocalOnly = "Sign-in methods of this account are managed by its identity provider.";
    public const string SignInConfirmIdentity = "Confirm your identity with your current password or a passkey first.";
    public const string SignInMethodNotAllowed = "This sign-in method is not allowed by an administrator.";
    public const string SignInSetupExpired = "The setup has expired. Start again.";
    public const string SignInCodeInvalid = "The code is not valid. Check it and try again.";
    public const string SignInCodeThrottled = "Too many wrong codes. Try again in 15 minutes.";
    public const string SignInNameInvalid = "Enter a name of 1-64 characters.";
    public const string SignInMethodNotFound = "The sign-in method was not found.";
    public const string SignInTooMany = "At most {0} methods of this kind can be set up.";
    public const string SignInLastRequiredFactor = "A second factor is required for your account: add another one before you remove this one.";
    public const string SignInAdminSmsNotAlone = "Administrators need another second factor (authenticator app, passkey or e-mail code) besides SMS.";
    public const string SignInAlreadySetUp = "This address or number is already set up.";
    public const string SignInEmailUnavailable = "E-mail is not working on this server, so codes cannot be sent by e-mail.";
    public const string SignInNoEmailAddress = "Your account has no e-mail address; ask an administrator to add one.";
    public const string SignInSmsUnavailable = "SMS is not set up on this server.";
    public const string SignInPhoneInvalid = "Enter the phone number in international format, e.g. +41 79 123 45 67.";
    public const string SignInCodeTooSoon = "A code was just sent. Wait {0} seconds before asking for another one.";
    public const string SignInCodeTooMany = "Too many codes were sent. Try again in {0} minutes.";
    public const string SignInCodeSendFailed = "The code could not be sent: {0}";
    public const string SignInPasskeyFailed = "The passkey could not be verified.";
    public const string SignInRequirementInvalid = "Choose who needs a second factor: nobody, administrators or everyone.";
    public const string SignInRequirementNeedsMethod = "Allow at least one second factor to require one.";
    public const string SignInSmsNotAlone = "SMS cannot be the only allowed second factor: allow authenticator apps, passkeys or e-mail codes as well.";
    public const string SmsProviderInvalid = "Choose no provider, Twilio or an HTTP gateway.";
    public const string SmsTwilioAccountInvalid = "Enter the Twilio account SID (it starts with AC).";
    public const string SmsTwilioFromInvalid = "Enter the sender as a phone number in international format or a messaging service SID (MG…).";
    public const string SmsHttpUrlInvalid = "Enter an absolute https URL without user name or password (http only for this machine).";
    public const string SmsHttpHeaderInvalid = "The header name may contain letters, digits, '-' and '_' only.";
    public const string SmsHttpNeedsPlaceholders = "The URL or the body must contain both placeholders: the phone number and the text.";
    public const string SmsSecretInvalid = "The secret must not contain line breaks or control characters.";
    public const string SmsTestFailed = "The test SMS could not be sent: {0}";
    public const string PermissionUseRevoke = "Use revoke to remove access.";
    public const string PermissionPrincipalRequired = "A principal is required.";
    public const string PermissionUnknownUser = "Unknown user.";
    public const string PermissionNotFound = "Permission not found.";
    public const string AdministratorRequired = "Administrator permission is required.";
    public const string EmbeddingProfileNotFound = "Embedding profile not found.";
    public const string ApiKeySignInRequired = "API keys can only be created by signed-in users.";
    public const string ApiKeyOtherUsersAdminOnly = "Only administrators can create keys for other users.";
    public const string ApiKeyNameRequired = "A name of 1-100 characters is required.";
    public const string ApiKeyExpiryRange = "Expiry must be between 1 and 3650 days.";
    public const string ApiKeyUnknownProjects = "Unknown project(s): {0}";
    public const string ApiKeyProjectsNotReadable = "You can only scope keys to projects you can read.";
    public const string ApiKeyManageSignIn = "Sign in to manage API keys.";
    public const string ApiKeyNotFound = "API key not found.";
    public const string ApiKeyCannotRevoke = "You cannot revoke this key.";
    public const string ApiKeyCannotRotate = "You cannot rotate this key.";
    public const string ApiKeyAlreadyRevoked = "This key is already revoked and cannot be rotated.";
    public const string ApiKeyScopeUnknown = "Unknown scope: use read, write, admin or mcp:write.";
    public const string ApiKeyScopeExceedsCaller = "An API key cannot create a key with more scopes than it has itself.";
    public const string ApiKeyAdminScopeNeedsAdministrator = "Only keys of administrators can have the admin scope.";
    public const string ApiKeyAdminScopeAllProjects = "Keys with the admin scope cannot be limited to projects.";

    // ------------------------------------------------------------------ settings and embedding profiles
    public const string SettingsIntervalRange = "The default interval must be between 1 and 10080 minutes.";
    public const string SettingsDebounceRange = "The watch debounce must be between 1 and 600 seconds.";
    public const string SettingsRetryRange = "Retry attempts must be between 1 and 10.";
    public const string SettingsChunkTargetRange = "The chunk target must be between 200 and 8000 characters.";
    public const string SettingsChunkMaxRange = "The chunk maximum must be at least the target and at most 16000.";
    public const string SettingsPageSizeRange = "Search page sizes must be between 1 and 50 (default ≤ maximum).";
    public const string SettingsSearchModeInvalid = "The default search mode must be hybrid, keyword or semantic.";
    public const string SettingsTestFilePenaltyRange = "The test file penalty must be between 0 and 50 percent.";
    public const string SettingsGraphDepthInvalid = "Graph depth limits are invalid.";
    public const string SettingsGraphNodesInvalid = "Graph node limits are invalid.";
    public const string SettingsRetentionRange = "Retention periods are out of range.";
    public const string SettingsAuditCleanupConfirmation = "Deleting audit entries automatically needs a second confirmation: entries older than the retention are deleted permanently every day.";
    public const string SettingsExtensionInvalid = "'{0}' is not a valid extension.";
    public const string SettingsTooManyExcludes = "Too many exclusion patterns.";
    public const string SettingsEmbeddingSessionsOrder = "The minimum number of model sessions must not exceed the maximum.";
    public const string SettingsEmbeddingSchedulerInvalid = "The embedding scheduler id is invalid: use core.default or the id of a plugin scheduler (lower-case letters and digits separated by '.', '-' or '/').";
    public const string SettingsEmbeddingSkipFolderInvalid = "'{0}' is not a valid folder name (a single name without slashes or wildcards).";
    public const string SettingsTooManyDeviceLimits = "At most {0} per-device GPU limits.";
    public const string SettingsModelLimitInvalid = "'{0}' is not a valid model setting (kind embedding or chat, a model id, device keys cpu, pci:..., uuid:... or name:... once each), or the model is listed twice.";
    public const string SettingsTooManyModelLimits = "At most {0} models with custom hardware settings.";
    public const string SettingsGpuDeviceKeyInvalid = "'{0}' is not a valid device key (pci:..., uuid:... or name:...), or the device is listed twice.";
    public const string ProfileIdRequired = "A profile id of 1-64 characters is required.";
    public const string ProfilePrefixTooLong = "The query and passage prefixes are limited to 256 characters each.";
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
    public const string EmbeddingHardwareAdminOnly = "Only administrators can change the hardware of embedding models.";
    public const string EmbeddingDeviceInvalid = "Choose \"auto\", \"cpu\" or \"gpu:<id>\" of a detected GPU.";
    public const string EmbeddingDeviceNotLocal = "Only local (ONNX) embedding models run on this machine's hardware; a server's models use the hardware chosen on that server.";
    public const string EmbeddingDeviceNotDetected = "The GPU '{0}' was not detected on this machine.";
    public const string EmbeddingGpuUnavailable = "GPU embeddings are not available: {0}.";
    public const string EmbeddingIdleUnloadRange = "The idle time must be between 0 (never) and 10080 minutes (a week).";
    public const string EmbeddingFallbackPolicyInvalid = "Choose \"pause\", \"continue-mark\" or \"switch-space\" (empty: pause).";
    public const string EmbeddingConsistencyThresholdRange = "The consistency threshold must be between 0.9 and 0.999999 (empty: 0.999).";
    public const string EmbeddingSessionsRange = "The sessions per GPU must be between 1 and 4 (empty: automatic).";
    public const string EmbeddingPlacementStrategyUnknown = "The placement strategy '{0}' is not offered by an active plugin.";
    public const string EmbeddingPlacementSettingsInvalid = "The settings of the placement strategy are invalid: {0}";
    public const string EmbeddingVectorSpaceDeviceInvalid = "Choose \"cpu\" or \"gpu:<id>\" of a GPU that can run this model now.";
    public const string EmbeddingSpotCheckHoursRange = "The spot check interval must be between 0 (off) and 8760 hours (empty: 168, once a week).";
    public const string EmbeddingDeviceGoneDaysRange = "The days a device may be missing must be between 1 and 365 (empty: 7).";
    public const string EmbeddingVectorSpaceDecisionInvalid = "Choose \"re-embed-here\", \"continue-mark\" or \"keep-waiting\".";
    public const string DirectMlAdminOnly = "Only administrators can install or remove the DirectML redistributable.";
    public const string DirectMlNotNeeded = "The DirectML redistributable is not needed here: this system's DirectML is recent enough, it is installed already, or this build or system does not use DirectML.";
    public const string DirectMlUnsupportedArchitecture = "There is no DirectML redistributable for this processor architecture.";
    public const string DirectMlDownloadFailed = "The DirectML redistributable could not be downloaded: {0}";
    /// <summary>A plugin catalog install whose download still does not match the signed catalog after the catalog was loaded again.</summary>
    public const string PluginCatalogStale = "The downloaded package does not match the signed catalog (SHA-256), also after the catalog was loaded again; nothing was installed. Refresh the catalog and try again; if it still fails, the package on the catalog server was changed after the catalog was signed.";
    public const string DirectMlVerificationFailed = "The downloaded DirectML package does not match the SHA-512 listed in the NuGet catalog; it was deleted.";
    public const string DirectMlNotDownloaded = "Download the DirectML redistributable and read its license first.";
    public const string DirectMlLicenseNotAccepted = "Accept the license of the DirectML redistributable that was shown before installing it.";
    public const string DirectMlInstallFailed = "The DirectML redistributable could not be installed or removed: {0}";
    public const string NpuAdminOnly = "Only administrators can install NPU execution providers and prepare models for the NPU.";
    public const string NpuProviderUnknown = "The Windows ML catalog offers no NPU execution provider '{0}' for this computer.";
    public const string NpuProviderInstallFailed = "NPU support for {0} could not be installed: {1}";
    public const string NpuModelNotInstalled = "The embedding model '{0}' is not installed.";
    public const string NpuCannotPrepare = "'{0}' cannot be prepared for the NPU now: {1}";
    public const string EmbeddingSpeedAdminOnly = "Only administrators can see the expected indexing speed of embedding models.";
    public const string EmbeddingSpeedModelInvalid = "Describe the model with an id of at most 200 characters, up to 1 trillion weights, up to 4 TB of files and up to 65,536 dimensions.";

    // ------------------------------------------------------------------ watching folders for changes (projects in watch mode)
    public const string WatchLimitReached = "The folder '{0}' cannot be watched for changes: the operating system's limit of file watches is reached (Linux: raise fs.inotify.max_user_watches and fs.inotify.max_user_instances). Until it is watched, changes are indexed by manual runs.";
    public const string WatchSetupFailed = "The folder '{0}' cannot be watched for changes: {1}";
    public const string WatchStopped = "Watching the folder '{0}' for changes stopped: {1}";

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
    public const string StorageLeftoverDatabases =
        "An earlier project with id '{0}' left databases that are still marked active ({1}). Remove them under Administration → Database connections → " +
        "Storage cleanup, then create the project again.";
    public const string StorageCleanupConfirm = "Type REMOVE to confirm.";
    public const string StorageCleanupNothingSelected = "Select at least one entry to remove.";
    public const string StorageCleanupPostgresUnchecked = "The PostgreSQL server could not be checked for leftover project databases; see the server log.";
    public const string StorageCleanupPostgresPartial = "Some PostgreSQL project databases could not be checked; see the server log.";
    public const string StorageCleanupUnknown ="'{0}' is not a leftover database of this installation (any more). Refresh the list.";
    public const string StorageCleanupScheduled = "Still in use: marked for deletion, it is deleted at the next start of the server.";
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
    public const string EngineIndexDisabled = "The search index of ContextIndex Engine is switched off (setting ContextIndex:Storage:EngineIndex).";
    public const string EngineIndexSharedDatabase = "The project uses the shared database. Move it to its own database first.";
    public const string EngineIndexNothingToConfirm = "There is no checked search index to confirm. Rebuild it first.";
    public const string EngineIndexNothingToRevert = "The project has no search index of ContextIndex Engine; searches already use its own tables.";
    public const string EngineIndexKeptChanging = "The project kept changing while its search index was copied. Try again when no indexing or embedding runs.";
    public const string EngineIndexBuilding = "Building the search index from the stored content.";
    public const string EngineIndexComparing = "Comparing the search index with the project's own tables.";
    public const string EngineIndexReady = "The search index is built and checked. Searches use it after you confirm it.";
    public const string EngineIndexFailed = "The new search index was deleted. Searches work as before.";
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
    /// <summary>Kept for connection reports stored before <see cref="PgTooManyClients"/> and <see cref="PgNotAcceptingConnections"/> (the server's own text in English).</summary>
    public const string PgRefusesConnections = "The server {0} refused new connections ({1}). Try again later.";
    public const string PgTooManyClients = "The server {0} accepts no further connection: the connection limit of the server (max_connections) or of this role (CONNECTION LIMIT) is reached. Close idle connections or raise the limit, then test again.";
    public const string PgNotAcceptingConnections = "The server {0} does not accept connections right now (it is starting up, shutting down or recovering). Test again shortly.";
    public const string PgRejected = "The server rejected the connection: {0}";
    public const string PgTimeoutListen = "{0} did not respond within {1} seconds. Check host name, port, firewall and that PostgreSQL listens on this address.";
    public const string PgTlsHandshake = "The TLS handshake with {0} failed: the server certificate could not be validated ({1}). Select the issuing root certificate, use a host name that matches the certificate, or relax the validation.";
    public const string PgHostUnknown = "The host name '{0}' could not be resolved.";
    public const string PgRefused = "Connection to {0} was refused: no PostgreSQL server listens on this port.";
    public const string PgTimedOut = "Connection to {0} timed out. Check the firewall and network route.";
    public const string PgTimeoutShort = "{0} did not respond within {1} seconds. Check host name, port and firewall.";
    public const string PgTlsNotNegotiated = "TLS could not be negotiated with {0}: {1} Choose a different TLS mode or enable SSL on the server.";
    /// <summary>Kept for connection reports stored before <see cref="PgCannotConnect"/> (it named the exception type).</summary>
    public const string PgCouldNotConnect = "Could not connect to {0}: {1}.";
    public const string PgCannotConnect = "Could not connect to {0}. Check host name, port, firewall and that PostgreSQL listens on this address.";
    public const string PgCheckIncomplete = "The connection test did not verify every requirement.";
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
    public const string PgCreateDbRequired = "'{0}' cannot create databases. Each project can get its own PostgreSQL database, so this role needs CREATEDB. Grant it with: ALTER ROLE {1} CREATEDB;";
    public const string PgCreateDbConfirmed = "'{0}' can create databases (CREATEDB), as project databases require.";
    public const string ConnectorNotSaved = "The PostgreSQL connection was not saved. {0}";
    public const string StorageDefaultPostgresRefused = "PostgreSQL cannot be the default for new projects. {0}";
    public const string ManagementDatabaseNotSaved = "The management database was not changed. {0}";
    public const string ManagementDatabaseLocked = "The management database is set by configuration (appsettings or environment variables) and cannot be changed here.";
    public const string ManagementDatabaseProviderUnknown = "Unknown database provider '{0}'. Use sqlite or postgresql.";
    public const string ManagementConnectionStringRequired = "Enter a connection string, or use the saved PostgreSQL connection with a database name.";
    public const string ManagementSavedConnectionPostgresOnly = "The saved connection can only be used for PostgreSQL.";
    // Management database connection test (Administration → Database).
    public const string DbPgWithVector = "PostgreSQL {0} with pgvector {1}.";
    public const string DbPgVectorNotInstalled = "PostgreSQL {0} is reachable, but the pgvector extension is not installed on the server.";
    public const string DbPgVectorNotPermitted = "PostgreSQL {0} has pgvector {1} available, but this role may not enable it. Ask a database administrator to run: CREATE EXTENSION vector;";
    public const string DbPgVectorWillBeEnabled = "PostgreSQL {0}; pgvector {1} is available and will be enabled when the database is initialized.";
    public const string DbDatabaseCreatedOnStart = "Database '{0}' does not exist yet and will be created when ContextIndex starts. {1}";
    public const string DbConnectionStringInvalid = "The connection string is invalid: {0}";
    public const string DbSqliteReady = "SQLite {0} with FTS5.";
    public const string DbSqliteNoFts5 = "SQLite {0} lacks FTS5 (full-text search), which ContextIndex requires.";
    public const string DbSqliteCannotOpen = "The SQLite database cannot be opened: {0}";
    public const string DbSqliteFileRefused = "The SQLite database must be a file directly in the data directory, with a name of letters, digits, '.', '_' or '-' that ends in .db, .sqlite or .sqlite3, for example contextindex.db. Other folders, network paths, links and in-memory databases are not allowed; a database elsewhere can be set in the configuration (ContextIndex__Database__ConnectionString).";
    public const string DbSqliteSettingRefused = "This SQLite connection string setting is not allowed here. Only Data Source, Mode (ReadWriteCreate or ReadWrite), Cache (Default or Private), Foreign Keys and Pooling can be set.";
    public const string DbPgSettingRefused = "This PostgreSQL connection string setting is not allowed here. Only Host, Port, Database, Username, Password, SSL Mode, Trust Server Certificate, Root Certificate (a file in the certificates folder of the data directory), Timeout, Command Timeout and Maximum Pool Size can be set, each once; other settings can be set in the configuration (ContextIndex__Database__ConnectionString).";
    public const string DbPgHostRefused = "Host must be one host name or IP address, for example postgres, localhost or db.example.org. Lists of hosts, a port in Host and Unix socket paths are not allowed; set the port with Port.";
    public const string DbPgPoolSizeRange = "Maximum Pool Size must be between 1 and 1000.";

    // ------------------------------------------------------------------ updates
    public const string UpdateChannelInvalid = "The update channel must be stable or prerelease.";
    public const string UpdateIntervalRange = "The check interval must be between {0} and {1} hours.";
    public const string UpdatesDisabledByConfiguration = "Update checks are disabled by the server configuration (ContextIndex:Updates:Allowed=false).";
    public const string UpdateUnknownRelease = "The release '{0}' is not among the releases of the last update check.";
    public const string UpdateNoAssetForPlatform = "Release {0} has no archive for this platform ({1}).";
    public const string UpdateNoChecksums = "Release {0} publishes no SHA256SUMS file; the download cannot be verified and was not started.";
    public const string UpdateContainerDownload = "This instance runs in a container: update it by changing the image version (see the instructions), not by downloading an archive.";
    public const string UpdateDownloadRunning = "A download is already running.";
    public const string UpdateInstallNotNewer = "The release '{0}' is not newer than the installed version, or not in the channel of the last update check.";
    public const string UpdateInstallNotPossible = "This instance cannot install updates itself: {0}";
    public const string UpdateInstallConfirmBackup = "The management database is PostgreSQL: confirm that every PostgreSQL database was backed up (pg_dump -Fc) before the new version upgrades them.";
    public const string UpdateInstallRunning = "An update is already being installed.";
    public const string UpdateInstallNotPrepared = "No prepared update is waiting for the restart.";
    // Why a server cannot install an update itself (InstallReadinessEvaluator; the UI shows a translated headline above each).
    public const string UpdateBlockDisabledByConfiguration = "ContextIndex:Updates:Allowed is false: update checks, downloads and installations are off.";
    public const string UpdateBlockDisabledByPolicy = "ContextIndex:Updates:InAppInstall is false: updates are installed by the operator (managed installation).";
    public const string UpdateBlockContainer = "This instance runs from a container image. A container cannot replace its own image, and changed program files would be lost (and the " +
                                               "application silently downgraded) the next time the container is recreated. Pull the new image tag and recreate the container.";
    public const string UpdateBlockPackage = "This instance was installed by an installer package ({0}), so its program files belong to the package manager. Install the new " +
                                             "package of the release with the package manager instead.";
    public const string UpdateBlockDevelopmentBuild = "This is a development build (built from source); it is not installed from a release archive.";
    public const string UpdateBlockUnknownLayout = "The program does not run from an extracted release archive (a folder with web/, cli/ and VERSION), for example dotnet run, a .NET tool " +
                                                   "or a custom layout. Install the new version by hand.";
    public const string UpdateBlockNoRestartHost = "Only the web host installs updates (it stops and restarts itself).";
    public const string UpdateBlockNotWritable = "The account '{0}' cannot create or rename folders in '{1}', so the new version cannot be put next to the running one. " +
                                                 "ContextIndex never asks for more rights by itself; grant them, or upgrade by hand.";
    public const string UpdateBlockRestartNotConfigured = "The service {0} is not restarted by its service manager when the process ends with exit code 75, so it would " +
                                                          "stay stopped after the update.";
    public const string UpdateBlockHelperUnavailable = "Windows PowerShell (powershell.exe) was not found. On Windows the files of a running program cannot be replaced; a PowerShell helper " +
                                                       "replaces them after the server process ended.";
    public const string UpdateBlockManualMigrations = "ContextIndex:Database:Migrations:AutomaticUpgrade is Never: database upgrades are run by the operator (contextindex migrate), so the new " +
                                                      "version could refuse to start. Upgrade by hand.";
    public const string UpdateBlockDiskSpace = "Not enough free disk space next to the installation ({0}): {1} MB needed, {2} MB available.";

    // ------------------------------------------------------------------ AI chat and local models
    public const string ChatTemperatureRange = "The temperature must be between 0 and 2.";
    public const string ChatRange = "The value must be between {0} and {1}.";
    public const string ChatBudgetExceedsContext = "The evidence budget plus the maximum answer length (and 512 tokens for instructions) must fit into the context length.";
    public const string ChatGpuAccelerationInvalid = "GPU acceleration must be auto or off.";
    public const string ChatGpuDeviceInvalid = "The GPU name must contain 1-200 characters without control characters or surrounding spaces.";
    public const string ChatModelRefInvalid ="Invalid model reference (expected provider:name, e.g. local:qwen3-4b-q4km).";
    public const string ChatEndpointInvalid = "The endpoint must be an absolute http(s) URL without credentials, query or fragment.";
    public const string ChatEndpointNotLocal = "Only endpoints on this machine (loopback) are allowed. Allow remote endpoints with an explicit consent first.";
    public const string ChatEndpointRemoteHttps = "Remote endpoints must use HTTPS.";
    public const string ChatRemoteConsentRequired = "Allowing remote endpoints requires confirming that questions and source excerpts will be sent to them.";
    public const string ChatEndpointHttpNotPrivate = "Plain HTTP is only allowed to addresses in the private network (10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, fc00::/7); {0} is not one.";
    public const string ChatPrivateHttpNeedsRemote = "Plain HTTP in the private network needs endpoints on other machines to be allowed first.";
    public const string ChatPrivateHttpConsentRequired = "Allowing plain HTTP in the private network requires confirming that questions, source excerpts and the API key will travel unencrypted.";
    public const string ChatConversationCleanupConfirmation = "Deleting conversations automatically needs a second confirmation: conversations without activity for this long are deleted permanently every day, with their messages and memory notes.";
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
    public const string ChatAttachmentTooLarge = "The file is empty or larger than {0}.";
    public const string ChatAttachmentType = "This type of file cannot be attached.";
    public const string ChatAttachmentPluginNeeded = "Attachments of this kind need the Chat attachments plugin.";
    public const string ChatAttachmentRejected = "The file was not accepted: {0}";
    public const string ChatAttachmentFailed = "The plugin could not take the file. Try again, or ask your administrator.";
    public const string ChatAttachmentCount = "At most {0} attachments can be sent with one question.";
    public const string ChatAttachmentQuota = "Your attachments would use more than the {0} you can store. Delete conversations you no longer need.";
    public const string ChatAttachmentNotFound = "The attachment was not found.";
    public const string ChatAttachmentImagesUnsupported = "The model '{0}' cannot read images. Choose a model that reads images, or remove the images.";
    public const string ChatAttachmentImageUnreadable = "The local model could not read an image. Use a PNG or JPEG image.";
    public const string ChatAttachmentNotUsed = "An attached image or file was not used in this answer.";
    public const string ChatScopeInvalid = "The scope must be project, projects or all.";
    public const string ChatScopeProjectRequired = "Choose exactly one project for this scope.";
    public const string ChatScopeProjectsRequired = "Choose at least one project for this scope.";
    public const string ChatGenerationRunning = "An answer is already being generated in this conversation.";
    public const string ChatNoGenerationRunning = "No answer is being generated in this conversation.";
    public const string ChatTooManyAnswers = "You already have {0} answer(s) being written. Wait until one has finished or stop one, then ask again.";
    public const string ChatAnswerInterrupted = "The server was restarted while this answer was being written. The part written until then is kept; regenerate the answer to get a complete one.";
    public const string ChatModelUnknown = "Unknown model '{0}'.";
    public const string ChatModelInUse = "The model '{0}' is generating an answer; try again when it has finished.";
    public const string ChatModelNotLoaded = "The model '{0}' is not loaded and automatic loading is off. Please contact your administrator.";
    public const string ChatModelNoRoom = "There is not enough memory to load the model '{0}': it needs about {1}, but only {2} of the memory budget for models are free. Choose another model or try again later.";
    public const string ChatModelTooManyLoaded = "The model '{0}' cannot be loaded now: {1} models are loaded (the limit) and none of them is idle. Choose another model or try again later.";
    public const string ChatModelLoadFailed = "The model '{0}' could not be loaded: {1}";
    public const string ChatModelEjected = "An administrator unloaded the model '{0}' during this answer.";
    public const string ChatModelNotLoadedNow = "The model '{0}' is not loaded.";
    public const string ChatModelLoadCancelled = "Loading the model '{0}' was cancelled by an administrator.";
    public const string ChatModelNotLoading = "The model '{0}' is not loading.";
    public const string EmbeddingLoadCancelled = "Loading the embedding model '{0}' was cancelled by {1}; it is loaded again at its next use.";
    public const string ChatScheduleInvalid = "A schedule needs a name of 1-60 characters, at least one weekday, times as HH:mm and a minimum idle time of 0-1440 minutes.";
    public const string ChatDevicePinInvalid = "Choose Automatic, CPU only or a detected GPU.";
    public const string ChatDeviceNotDetected = "The GPU '{0}' is not detected on this server: choose Automatic, CPU only or a detected GPU.";
    public const string ChatDeviceUnusable = "The GPU '{0}' cannot run models ({1}): choose another device.";
    public const string ChatPlacementStrategyInvalid = "Unknown placement strategy: choose Automatic or a strategy of an active model-placement plugin.";
    public const string ChatPlacementSettingsInvalid = "The placement settings are invalid: at most 16 values of up to 500 characters with keys of a-z, 0-9, '.', '_' or '-'.";
    public const string ChatPlacementSettingInvalid = "Invalid value: {0}";
    public const string ChatParallelTooMuchMemory ="The model '{0}' needs about {1} with {2} parallel chat(s) at a context of {3} tokens, but the memory budget for models is {4}. Lower its parallel chats or the context length.";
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
    public const string HfEmbeddingNotOnnxFile = "Choose an ONNX export of the repository (model*.onnx in the repository root or the onnx/ folder).";
    public const string HfEmbeddingIncompatible = "'{0}' cannot run with the built-in ONNX provider: {1}";
    public const string HfEmbeddingTrialFailed = "The files were verified, but the trial inference failed, so the model was removed again: {0}";
    public const string ChatHfTokenInvalid = "The Hugging Face token has an unexpected format (expected hf_...).";
    public const string ChatLimitsBelowDefaults = "The limits for conversations must not be lower than the defaults.";
    public const string ChatWebProviderUnknown = "Unknown web search provider.";
    public const string ChatWebEndpointInvalid = "The web search URL must be an absolute http(s) URL without credentials, query or fragment.";
    public const string ChatWebLocalManagedNotLoopback = "A locally managed SearXNG instance needs a loopback endpoint (127.0.0.1 or localhost).";
    public const string ChatWebConsentRequired = "Enabling web search requires confirming that the questions of users who switch it on are sent to the search provider.";
    public const string ChatWebSearchDisabled = "Web search is not enabled by an administrator.";
    public const string ChatWebSearchSkipped = "Web search is on for this conversation but an administrator disabled it; the answer does not use the web.";
    public const string ChatDocumentationNotCovered = "The ContextIndex documentation has no page about this question.";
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
    // ------------------------------------------------------------------ notifications
    public const string NtfBaseUrlInvalid = "The public address must be an absolute http or https URL without a query.";
    public const string NtfSmtpSecurityInvalid = "Choose none, STARTTLS or TLS as the connection security.";
    public const string NtfSmtpHostInvalid = "The SMTP server name is invalid.";
    public const string NtfSmtpHostRequired = "An SMTP server is required when e-mail is turned on.";
    public const string NtfSenderRequired = "A sender address is required when e-mail is turned on.";
    public const string NtfEmailAddressInvalid = "Enter a valid e-mail address.";
    public const string NtfTooLong = "At most {0} characters are allowed.";
    public const string NtfTelegramBotNameInvalid = "The bot name may contain letters, digits and '_' only.";
    public const string NtfTelegramTokenInvalid = "The bot token has an unexpected format (expected 123456789:AA...).";
    public const string NtfTelegramTokenRequired = "A bot token is required when Telegram is turned on.";
    public const string NtfTelegramChatIdInvalid = "A Telegram chat id is a number (groups and channels start with -) or a public channel's @name.";
    public const string NtfTelegramNotConnected = "Telegram is not connected yet.";
    public const string NtfTelegramCodeNotFound = "The code was not found among the bot's recent messages yet. Send it to the bot and check again.";
    public const string NtfUnknownChannel = "Unknown channel '{0}'.";
    public const string NtfUnknownType = "Unknown event type '{0}'.";
    public const string NtfSeverityInvalid = "The severity must be info, warning or critical.";
    public const string NtfSecretTooLong = "Secrets are limited to 512 characters.";
    public const string NtfSettingsRequired = "The settings are missing.";
    public const string NtfWebhookUrlInvalid = "Enter an absolute https URL without user name or password.";
    public const string NtfWebhookHttpNotAllowed = "Plain http webhook URLs are not allowed; use https or ask an administrator to allow http.";
    public const string NtfWebhookUnresolvable = "The host {0} could not be resolved.";
    public const string NtfWebhookTargetBlocked = "The host {0} resolves to an internal address, and internal webhook targets are not allowed.";
    public const string NtfWebhookFormatInvalid = "Choose generic JSON, Microsoft Teams, Slack or Discord as the format.";
    public const string NtfWebhookNotFound = "The webhook was not found.";
    public const string NtfWebhookNotConfigured = "No personal webhook is configured.";
    public const string NtfPersonalWebhooksDisabled = "Personal webhooks are not allowed by an administrator.";
    public const string NtfHeaderNameInvalid = "The header name may contain letters, digits and '-' only and must not be a standard header.";
    public const string NtfHeaderValueInvalid = "The header value must not contain line breaks or control characters.";
    public const string NtfLanguageInvalid = "Unknown language '{0}'.";
    public const string NtfChannelNotConfigured = "The {0} channel is not set up by an administrator.";
    public const string NtfChannelNotAllowed = "The channel '{0}' is not available to you.";
    public const string NtfTypeNotAllowed = "You cannot receive notifications of type '{0}'.";
    public const string NtfMandatory = "Notifications of type '{0}' are required by an administrator on this channel.";
    public const string NtfQuietHoursInvalid = "Quiet hours need a start and an end between 00:00 and 23:59.";
    public const string NtfTimeZoneInvalid = "Unknown time zone '{0}'.";
    public const string NtfNoEmailAddress = "Your profile has no e-mail address; ask an administrator to add one.";
    public const string NtfTestFailed = "The test message could not be sent: {0}";
    public const string NtfDeliveryNotFound = "The delivery was not found.";
    public const string NtfDeliveryNotRetryable = "Only failed, suppressed or retrying deliveries can be sent again.";
    public const string NtfUserNotFound = "The user was not found.";
    public const string NtfAdministratorRequired = "Only administrators can manage notifications.";
    public const string NtfSignInRequired = "Sign in with your user account to manage your notifications.";

    // ------------------------------------------------------------------ plugin licenses: seat activation
    public const string LicenseOfflineActivationOff = "Offline activation is switched off on this server: activate the seat online (this needs an internet connection). Only by arrangement with the publisher can installations without internet access switch on ContextIndex:Plugins:Licensing:AllowOfflineActivation.";
    public const string LicenseOfflineNotInLicense = "The license {0} allows online activation only; offline activation needs a license that the publisher issued for offline use.";
    public const string LicenseReservedSeatOnlineOnly = "Reserved seats can only be claimed online: activate seat {0} online (this needs an internet connection).";
    public const string LicenseNoService = "The license {0} names no license service, so no seat can be activated online. Ask the publisher for a license with online activation.";
    public const string LicenseServiceUnreachable = "No connection to the license service {0}. Installing and activating this plugin requires an internet connection: connect this server to the internet and try again.";
    public const string LicenseServiceUnavailable = "The license service {0} is not available at the moment ({1}); try again later.";
    public const string LicenseServiceRefused = "The license service {0} refused the activation ({1}): {2}";
    public const string LicenseServiceSeatUnavailable = "All seats of the license {0} are in use: release a seat on another installation or buy more seats.";
    public const string LicenseServiceTransferLimit = "This seat was moved to other hardware as often as the license allows; the next transfer is possible from {0}.";
    public const string LicenseServiceLicenseInvalid = "The license service {0} no longer accepts the license {1} ({2}); contact the publisher.";
    public const string LicenseServiceInvalidAnswer = "The license service {0} sent an answer that does not match the request; nothing was changed.";
    public const string LicenseNoSeatToTransfer = "This installation holds no seat that is bound to other hardware; activate a seat instead.";
    public const string LicenseOnlineUnavailable = "Online activation is not available in this process.";

    // ------------------------------------------------------------------ ContextIndex Cloud (store client: linking, catalog, free licences, trials)
    public const string CloudDisabled = "The ContextIndex Cloud is switched off on this server (ContextIndex:Commerce:Enabled).";
    public const string CloudUnreachable = "No connection to the ContextIndex Cloud {0}. This needs an internet connection: connect this server to the internet and try again.";
    public const string CloudInvalidAnswer = "The ContextIndex Cloud {0} sent no valid answer; try again later.";
    public const string CloudRefused = "The ContextIndex Cloud {0} refused the request ({1}): {2}";
    public const string CloudNotLinked = "This installation is not linked to a ContextIndex Cloud account; link it first.";
    public const string CloudLinkingClosed = "Linking to a ContextIndex Cloud account is not available at the moment.";
    public const string CloudNoPendingLink = "No link is in progress; start linking first.";
    public const string CloudLinkDenied = "The link was refused in the browser.";
    public const string CloudLinkExpired = "The code expired before it was approved; start linking again.";
    public const string CloudTokenUnreadable = "The stored link to the ContextIndex Cloud cannot be read any more (the encryption keys changed); link this installation again.";
    public const string CloudTokenRejected = "The ContextIndex Cloud no longer accepts the link of this installation (revoked or expired); link it again.";
    public const string CloudInsufficientScope = "The link to the ContextIndex Cloud lacks the permission {0}; link this installation again.";
    public const string CloudCatalogNoKeys = "No ContextIndex Cloud licence key is configured (ContextIndex:Commerce:LicenseKeys), so the cloud catalog cannot be verified.";
    public const string CloudCatalogUntrusted = "The cloud catalog is not signed by a trusted ContextIndex Cloud key: {0}";
    public const string CloudCatalogInvalid = "The cloud catalog cannot be read: {0}";
    public const string CloudCatalogWrongVersion = "The cloud catalog is for ContextIndex {0}, not for this version {1}.";
    public const string CloudPluginNotListed = "The cloud catalog lists no plugin '{0}' for ContextIndex {1}; check the catalog first.";
    public const string CloudNonCommercialRequired = "Confirm that you use {0} for non-commercial purposes only: the free Personal licence covers non-commercial use by individuals only.";
    public const string CloudPersonalNonCommercialRequired = "Confirm that you use {0} for non-commercial purposes only: the Personal edition covers non-commercial use by one person only.";
    public const string CloudReconfirmRequired = "Confirm again that you use {0} for non-commercial purposes only (once a year, licence terms {1}).";
    public const string CloudTermsVersionRequired = "Read the licence terms and confirm them (the version of the terms that were shown is missing).";
    public const string CloudTermsOutdated = "The licence terms changed (version {0}); read them and confirm again.";
    public const string CloudFreeLicenseOwned = "The free licence of this installation belongs to another ContextIndex Cloud account: link this installation to that account or enter its e-mail.";
    public const string CloudPluginBecamePaid = "{0} no longer offers a free Personal licence. The current licence runs until it expires.";
    public const string CloudPersonalUnavailable = "{0} offers no free Personal licence.";
    public const string CloudFreePluginLicenseNotFree = "{0} is not an installed free plugin: the free-plugin licence is only for free plugins installed here.";
    public const string CloudFreePluginLicenseNotNeeded = "{0} already has a licence that covers more than the free licence (for example a trial): the free licence was not requested, so that licence stays.";
    public const string CloudFreePluginBecamePaid = "{0} no longer gets a free-plugin licence. The current licence runs until it expires.";
    public const string CloudLicensingChangeAnnounced = "The free licence of {0} is renewed until {1}. Licences issued before run until they expire; then the plugin pauses. ContextIndex keeps working.";
    public const string CloudLicensingChangeReminder = "The free licence of {0} is renewed only until {1} ({2} day(s) left). Licences issued before run until they expire; then the plugin pauses. ContextIndex keeps working.";
    public const string CloudLicensingChangeWithdrawn = "The announced licensing change of {0} on {1} no longer applies: its free licence is still renewed.";
    public const string CloudDeclarationUseInvalid = "Choose who uses ContextIndex: person-private, person-project or organisation.";
    public const string CloudDeclarationRequired = "State who uses ContextIndex before a free licence is requested: use = person-private, person-project or organisation (or make the declaration on the ContextIndex Cloud page). Nothing was sent.";
    public const string CloudTrialUnavailable = "{0} offers no trial.";
    public const string CloudTrialsClosed = "Trials are not available.";
    public const string CloudTrialAlreadyUsed = "This computer, this account or this installation already had a trial of {0}.";
    public const string CloudTrialRefused = "Trials are not available for this account; contact support.";
    public const string CloudTrialPaymentRequired = "A trial of {0} needs a payment method (no charge until the trial ends); continue in the browser: {1}";
    public const string CloudTrialRateLimited = "Too many trials from this network; try again later or contact support.";
    public const string CloudEmailDomainBlocked = "Trials are not available for disposable e-mail addresses.";
    public const string CloudTrialEmailRequired = "Enter the e-mail of the administrator (or link this installation to a ContextIndex Cloud account) to start a trial.";
    public const string CloudSeatEmailMissing = "Set the licence e-mail (the e-mail of an account of this installation) so the seat can be activated.";
    public const string CloudLicenseEmailNoAccount = "The e-mail {0} does not match an enabled account of this installation: {1}";
    public const string CloudLicenseNotFromCloud = "The licence of {0} is not a ContextIndex Cloud licence.";
    public const string CloudLicenseInvalidFile = "The ContextIndex Cloud sent a licence that cannot be read.";
    public const string CloudLicenseOtherPlugin = "The licence from the ContextIndex Cloud is for {0}, not for {1}.";
    public const string CloudPurchaseNeedsLink = "Paid plugins need a ContextIndex Cloud account: link this installation to an account first.";
    public const string CloudSalesClosed = "Purchases are not available.";
    public const string CloudNotForSale = "{0} is not for sale.";
    public const string CloudEditionUnavailable = "{0} has no {1} edition for sale; choose Business or Professional.";
    public const string CloudBillingPeriodUnavailable = "The {1} edition of {0} is not sold for this billing period; choose one of the periods the store shows.";
    public const string CloudPurchaseSeats = "Choose between 1 and {0} device seat(s).";
    public const string CloudUserSeatsRequired = "{0} is licensed per device and per user: enter the number of users (1-{1}).";
    public const string CloudCurrencyInvalid = "Choose CHF or USD, or leave the currency to the checkout.";
    public const string CloudPurchaseEmailRequired = "Enter the e-mail of the licence and confirm it: Checkout is prefilled with it, and the licence and its receipts go to it.";
    public const string CloudNoPendingPurchase = "No purchase is in progress.";
    public const string CloudPurchaseExpired = "The checkout ended without a payment; start the purchase again.";
    public const string CloudLicenceKeyRequired = "Enter the licence key and the e-mail used at checkout.";
    public const string CloudLicenceKeyUnknown = "No licence matches this key and e-mail address.";
    public const string CloudRefundNotPaid = "{0} has no paid ContextIndex Cloud licence on this server to refund.";
    public const string CloudRefundUnavailable = "No refund is available for this subscription.";
    public const string CloudRefundAlreadyRequested = "A refund was already requested for this subscription; the answer comes by e-mail.";
    public const string CloudDownloadKindInvalid = "The kind of download is plugin-package, index-bundle, model or other.";
    public const string CloudDownloadUnknown = "The ContextIndex Cloud does not know this download.";
    public const string CloudDownloadQuotaExceeded = "The download quota is used up: {0} bytes are needed, {1} bytes are left. Buy more download credit (it does not expire) or wait for the next billing cycle ({2}).";
    public const string CloudDownloadNotEntitled = "No licence of the linked account includes this download.";
    public const string CloudDownloadVersionMismatch = "This download is for ContextIndex {0}, not for this version {1}.";
    public const string CloudDownloadSessionExpired = "The download session expired (after 72 hours); start the download again (it is charged again).";
    public const string CloudDownloadChecksum = "Part {0} of the download does not match its checksum, also after downloading it again.";
    public const string CloudDownloadInterrupted = "The download was interrupted ({0}); it resumes with the next check while the server is online.";
    public const string CloudDownloadNotFound = "There is no download {0}.";
    public const string CloudDownloadNotFinished = "The download is not finished yet.";
    public const string CloudDownloadNotPackage = "Only a downloaded plugin package can be installed.";

    // ------------------------------------------------------------------ plugin compatibility (first-party release records, plugin API, platform)
    public const string PluginBlockedRevoked =
        "This plugin version is blocked: version {0} of the plugin was revoked by ContextIndex because of a security problem. Update the plugin to a newer version.";
    public const string PluginBlockedWithdrawn =
        "This plugin version is blocked: version {0} of the plugin was withdrawn by ContextIndex. Install another version of the plugin.";
    public const string PluginBlockedBelowMinimum =
        "This plugin version is blocked: version {0} of the plugin is older than the minimum version {1} (a security fix). Update the plugin to version {1} or later.";
    public const string PluginIncompatibleVersionMissing =
        "This plugin is not compatible: your ContextIndex version is {0}, and the package does not state the ContextIndex version it was built for (first-party plugins are released with every ContextIndex version). Download version {0} of the plugin that matches this dashboard.";
    public const string PluginUntestedNothingToAcknowledge = "No plugin that runs untested with ContextIndex {0} is waiting for an acknowledgement.";
    public const string PluginIncompatiblePluginApi =
        "This plugin is not compatible: your ContextIndex version is {0} with plugin API {1}, the plugin requires plugin API {2}. Update ContextIndex, or install a version of the plugin built for plugin API {1}.";
    public const string PluginIncompatiblePlatform = "This plugin is not compatible with this computer: {0}";
    public const string PluginHostVersionConsentRequired = "Confirm the download of the matching plugin versions first.";
    public const string PluginHostVersionNothingToUpdate = "Every first-party plugin installed here already matches ContextIndex {0}.";
    public const string CloudPackageMissing = "The cloud catalog publishes no package of {0} for ContextIndex {1}.";
    public const string CloudPackageDownloadFailed = "The package of {0} could not be downloaded: {1}";
    public const string CloudPackageDamaged = "The downloaded package of {0} does not match the signed cloud catalog (size or SHA-256); nothing was installed.";
    public const string CloudPackageNotEntitled = "The linked ContextIndex Cloud account has no licence that allows downloading {0}.";
    public const string CloudPackageQuotaExceeded = "The download quota of the linked ContextIndex Cloud account is used up ({0} more needed); buy more download credit in the store.";
    public const string CloudPackageVersionMismatch = "The ContextIndex Cloud has no package of {0} for ContextIndex {1} (it offers version {2}).";

    // ------------------------------------------------------------------ plugin settings fields, downloads and notification types (plugin API 1.6)
    public const string PluginSettingRequired = "A value is required.";
    public const string PluginSettingOneValue = "Enter one value at most.";
    public const string PluginSettingNotANumber = "Enter a number.";
    public const string PluginSettingMin = "The value must be at least {0}.";
    public const string PluginSettingMax = "The value must be at most {0}.";
    public const string PluginSettingStep = "The value must be in steps of {0} (from {1}).";
    public const string PluginSettingTooLong = "Enter at most {0} characters.";
    public const string PluginSettingPattern = "The value does not have the expected format.";
    public const string PluginDownloadTooLarge = "The plugin's file is larger than {0} MB, so it is not offered.";
    public const string PluginDownloadTypeRefused = "The plugin's file has a type that is not offered for download ({0}).";
    public const string PluginDownloadEmpty = "The plugin offered a file without content.";
    public const string PluginDownloadExpired = "The download link is invalid or has expired. Press the button again.";
    public const string NtfPluginTypeUnavailable = "The notification type '{0}' cannot be switched on while its plugin is not usable.";

    // ------------------------------------------------------------------ client agent policy
    public const string AgentPolicyRoleInvalid = "'{0}' is not a role (Administrator, Maintainer or Reader), or it is listed twice.";
    public const string AgentPolicyEntryInvalid = "'{0}' is not a valid entry (1-256 characters without control characters or surrounding spaces), or it is listed twice.";
    public const string AgentPolicyTooManyEntries = "At most {0} entries are allowed.";
    public const string AgentPolicyOptionInvalid = "'{0}' is not one of the allowed values: {1}.";
    public const string AgentPolicyQuotaBelowFileSize = "The storage quota per user must be at least the maximum file size.";
    public const string AgentPolicyVersionInvalid = "'{0}' is not a version number (for example 1.2.0).";
    public const string AgentPolicyStaleAfterInactive = "A device must count as not seen before it is revoked for inactivity: enter fewer days than for revoking inactive devices, or 0.";
    public const string AgentPolicyQuotaWarningRange = "The quota warning must be 0 (off) or between {0} and {1} percent.";

    // ------------------------------------------------------------------ personal areas (client agent administration)
    public const string AgentAreaNotFound = "This user has no personal area.";
    public const string AgentAreaQuotaRange = "The quota must be between {0} MB and {1} MB.";
    public const string AgentAreaOwnerDeleted = "The owner of this area was deleted: the area stays suspended and is deleted on {0}.";

    // ------------------------------------------------------------------ client agent devices and enrollment
    public const string AgentNotAvailable = "The client agent is available only on a server in Central mode.";
    public const string AgentPolicyDisabled = "The client agent is switched off on this server. Ask an administrator to switch it on.";
    public const string AgentUserNotAllowed = "The client agent policy does not allow this user to use the client agent.";
    public const string AgentCodeInvalid = "The enrollment code is invalid, has expired or was already used. Create a new code in your account.";
    public const string AgentCodeNotFound = "Enrollment code not found.";
    public const string AgentCodeOtherUsersAdminOnly = "Only administrators can create enrollment codes for other users.";
    public const string AgentDeviceLimit = "This account already has {0} connected devices, the maximum. Remove a device in your account first.";
    public const string AgentDeviceNotFound = "Device not found.";
    public const string AgentDeviceNameInvalid = "The device name must have 1-64 characters without control characters.";
    public const string AgentFieldInvalid = "{0} is required and may have at most {1} characters.";
    public const string AgentTokenNotCurrent = "Confirm the rotation with the new device token.";
    public const string AgentTooOld ="This agent ({0}) is older than the oldest version the server accepts ({1}). Update the agent.";
    public const string AgentConnectUnknown = "No waiting connect request has this code. Check the code shown by the agent, or start again: the request may have expired or been decided.";
    public const string AgentPackagesNoRepository = "No release repository is configured, so the agent packages cannot be fetched. Import them instead.";
    public const string AgentPackagesFetchRunning = "The agent packages are being fetched already.";
    public const string AgentPackagesNoRelease = "The release {0} was not found. Import the agent packages instead.";
    public const string AgentPackagesNoneInRelease = "The release {0} has no client agent packages.";
    public const string AgentPackagesNotListed = "{0} is not listed in SHA256SUMS.txt.";
    public const string AgentPackagesChecksumMismatch = "The checksum of {0} does not match SHA256SUMS.txt. Nothing was stored.";
    public const string AgentPackagesTooLarge = "{0} is larger than {1} bytes.";
    public const string AgentPackagesBadSignature = "SHA256SUMS.txt.sig is not the owner's signature of SHA256SUMS.txt. Nothing was stored.";
    public const string AgentPackagesChecksumsEmpty = "SHA256SUMS.txt lists no files.";
    public const string AgentPackagesImportNeedsChecksums = "Add the release's SHA256SUMS.txt to the imported files.";
    public const string AgentPackagesImportEmpty = "Add at least one client agent package (contextindex-agent-<version>-<platform>.<type>).";
    public const string AgentPackagesImportMixedVersions = "The packages belong to different versions. Import the packages of one release.";
    public const string AgentPackagesImportWrongVersion = "The packages are version {0}, but this server offers the agent of version {1}.";
    public const string AgentPackagesImportUnknownFile = "'{0}' is not a client agent package, SHA256SUMS.txt or SHA256SUMS.txt.sig, or it was added twice.";
    public const string AgentPackageNotFound = "This agent package is not on the server.";

    // ------------------------------------------------------------------ personal projects (client agent)
    public const string PersonalProjectIdReserved = "Project ids that start with 'u-' are reserved for personal projects.";
    public const string PersonalProjectFoldersFixed = "Project '{0}' is a personal project: its folders and links are managed by the client agent only.";
    public const string ClientSyncFolderNotAllowed = "Folders synced by the client agent are added by the client agent only.";

    /// <summary>Formats a template with invariant culture (the English text that services throw).</summary>
    public static string Format(string template, params object?[] arguments) => string.Format(CultureInfo.InvariantCulture, template, arguments);

    /// <summary>All templates by code.</summary>
    public static IReadOnlyList<(string Code, string Template)> All { get; } = typeof(ServiceMessages)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (f.Name, (string)f.GetRawConstantValue()!))
        .ToList();
}
