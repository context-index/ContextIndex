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

    // ------------------------------------------------------------------ knowledge
    public const string EntityNotFound = "No indexed entity matches '{0}'.";
    public const string EntityAmbiguous = "'{0}' matches {1} entities. Use one of the keys.";
    public const string EntityNotATable = "'{0}' resolves to a {1}, not a table or view.";
    public const string MinimumCertaintyInvalid = "minimumCertainty must be verified, documented or inferred.";

    /// <summary>Formats a template with invariant culture (the English text that services throw).</summary>
    public static string Format(string template, params object?[] arguments) => string.Format(CultureInfo.InvariantCulture, template, arguments);

    /// <summary>All templates by code.</summary>
    public static IReadOnlyList<(string Code, string Template)> All { get; } = typeof(ServiceMessages)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (f.Name, (string)f.GetRawConstantValue()!))
        .ToList();
}
