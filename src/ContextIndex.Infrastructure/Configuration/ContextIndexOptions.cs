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
    public PluginOptions Plugins { get; set; } = new();
    public RemoteMcpOptions RemoteMcp { get; set; } = new();
    public ExternalOidcOptions Oidc { get; set; } = new();
    /// <summary>Public base URL in central deployments (used for OAuth metadata), e.g. https://contextindex.example.org.</summary>
    public string? PublicBaseUrl { get; set; }
    /// <summary>Allow serving a central deployment over plain HTTP (only behind a TLS-terminating proxy).</summary>
    public bool AllowInsecureHttp { get; set; }
    /// <summary>
    /// Folders under which source folders may be registered. Empty: local mode accepts any local fixed path (except the
    /// data directory), central mode accepts none. UNC paths are only accepted under an explicit UNC root.
    /// </summary>
    public List<string> AllowedSourceRoots { get; set; } = [];
    public GitOptions Git { get; set; } = new();
    public DataProtectionOptions DataProtection { get; set; } = new();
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
}

public sealed class PluginOptions
{
    /// <summary>Load external plugin assemblies from the plugins directory. Off by default.</summary>
    public bool Enabled { get; set; }
    /// <summary>SHA-256 hashes (hex) of approved plugin assemblies. Assemblies with other hashes are never loaded.</summary>
    public List<string> ApprovedSha256 { get; set; } = [];
}

public sealed class RemoteMcpOptions
{
    /// <summary>Expose the Streamable HTTP MCP endpoint at /mcp (authenticated). Default: true.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Allow RFC 7591 dynamic client registration for MCP OAuth clients (loopback redirect URIs only).</summary>
    public bool AllowDynamicClientRegistration { get; set; } = true;
    public int RequestsPerMinute { get; set; } = 240;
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
}
