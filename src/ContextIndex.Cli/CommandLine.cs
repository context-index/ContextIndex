using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;

namespace ContextIndex.Cli;

public sealed record ParsedCommand(string? Command, IReadOnlyList<string> Arguments, IReadOnlyList<(string Name, string? Value)> Options, string? DataDirectory)
{
    public bool Has(string name) => Options.Any(o => o.Name == name);
    public string? Value(string name) => Options.LastOrDefault(o => o.Name == name).Value;
    public IEnumerable<string> Values(string name) => Options.Where(o => o.Name == name && o.Value is not null).Select(o => o.Value!);
}

/// <summary>Minimal, dependency-free argument parsing (commands, positional arguments, --name value / --flag).</summary>
public static class CommandLine
{
    private static readonly HashSet<string> Flags = new(StringComparer.Ordinal)
        { "full", "help", "accept-license", "version", "status", "confirm-backup", "skip-backup", "management-only", "allow-unverified", "json", "no-start", "new" };

    /// <summary>Usage of <c>projects add</c> (the error of a call without an id); the same folder specification as <see cref="Usage"/>.</summary>
    public const string ProjectsAddUsage =
        "contextindex projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit] --folder " + FolderSpecification.Syntax + " ...";

    /// <summary>The options of each command (besides <c>--data</c> and <c>--help</c>). Any other option is an error, not silently ignored.</summary>
    private static readonly Dictionary<string, string[]> CommandOptions = new(StringComparer.Ordinal)
    {
        ["mcp"] = [], ["index"] = ["full"], ["search"] = ["project", "mode", "limit"], ["projects"] = ["name", "schedule", "folder"],
        ["setup-admin"] = ["display-name", "email"], ["setup-token"] = ["new"], ["reset-password"] = [], ["reset-sign-in-methods"] = [], ["unlock"] = [], ["models"] = ["accept-license"],
        ["plugins"] = ["allow-unverified"], ["version"] = [], ["migrate"] = ["status", "confirm-backup", "skip-backup"],
        ["backup"] = ["output", "management-only"], ["info"] = ["json"],
        ["service"] = ["web", "name", "account", "user", "no-start"],
    };

    /// <summary>
    /// The first problem with the options of a known command: an option the command does not have, or an option without its value
    /// (<c>--project</c> at the end, <c>--data</c> without a directory). Null when the options are fine or the command is unknown
    /// (reported separately).
    /// </summary>
    public static string? Validate(ParsedCommand parsed)
    {
        if (parsed.Command is null || !CommandOptions.TryGetValue(parsed.Command, out var allowed)) return null;
        foreach (var (name, value) in parsed.Options)
        {
            if (name != "data" && !allowed.Contains(name, StringComparer.Ordinal))
                return allowed.Length == 0
                    ? $"Unknown option '--{name}': '{parsed.Command}' has no options."
                    : $"Unknown option '--{name}' for '{parsed.Command}'. Its options: {string.Join(", ", allowed.Select(o => "--" + o))}.";
            if (!Flags.Contains(name) && string.IsNullOrEmpty(value)) return $"The option '--{name}' needs a value.";
        }
        return null;
    }

    public const string Usage = """
        ContextIndex command-line tool

        Usage: contextindex <command> [arguments] [--data <data-directory>]

        Commands:
          mcp                                   Run the local read-only MCP server on stdio (for coding agents).
          index [project ...] [--full]          Index projects in-process (all enabled projects by default).
          search <query> [--project id] [--mode hybrid|keyword|semantic] [--limit n]
          projects list
          projects add <id> [--name N] [--schedule Manual|Interval|Watch|Inherit]
                       --folder name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
                                                Repeat --folder for more folders. After name=path the parts may come in any
                                                order: ref= indexes a branch, tag or commit; remote= (with ref=) a mirror of a
                                                remote repository (path empty: name=); git= sets the Git mode explicitly
                                                (Auto|WorkingTree|Ref|RemoteMirror|None).
          projects remove <id>                  Remove a project and its index data (source files are never touched).
          setup-admin [user] [--display-name N] [--email E]   Create the first administrator (password via prompt
                                                or CONTEXTINDEX_ADMIN_PASSWORD) and print its 10 recovery codes once.
          setup-token [--new]                   Where to find the first-run setup token; --new issues a new one (valid 30
                                                minutes, the previous one stops working) and prints it.
          reset-password <user>                 Reset a user's password (also unlocks the account and ends its sessions; the
                                                user saves new recovery codes at the next sign-in).
          reset-sign-in-methods <user>          Remove a user's second factors and passkeys (also ends its sessions; the user
                                                saves new recovery codes and sets up a second factor again if one is required).
          unlock <user>                         Clear a sign-in lockout.
          models list|download|verify|delete [model] [--accept-license]
                                                Manage local embedding models (default: multilingual-e5-small). Models with
                                                license terms (EmbeddingGemma: Gemma Terms of Use) need --accept-license.
          plugins list                          List plugin packages with status and publisher verification.
          plugins install <package.cipkg> [--allow-unverified]
                                                Install or update a plugin package (validated and signature-checked like an
                                                upload in the UI; a running server picks it up without a restart). It runs
                                                only after an administrator approved it (Administration > Plugins).
          plugins uninstall <plugin-id>         Revoke, deactivate and remove an installed plugin package.
          migrate [status] [--confirm-backup] [--skip-backup]
                                                Show or apply pending schema migrations of the management database and the
                                                project databases (SQLite: verified backup first; PostgreSQL: back up with
                                                pg_dump, then confirm with --confirm-backup). See docs/UPGRADING.md.
          backup [--output dir] [--management-only]
                                                Verified backup of the SQLite databases, the key ring and database.json.
          backup verify <dir>                   Check a backup against its manifest (hashes, SQLite integrity).
          info [--json]                         Show version, build, runtime, data directory, database and model status as
                                                JSON (the only format; --json may be given explicitly).
          service install|uninstall|status      Run the web host as a Windows service or systemd service ('contextindex service'
                                                shows the options). See docs/DEPLOYMENT.md, "Running as a service".
          version | --version                   Show the version (--version prints only the version number).

        Configuration: --data or ContextIndex__DataDirectory; database: ContextIndex__Database__Provider (Sqlite|PostgreSql)
        and ContextIndex__Database__ConnectionString.

        Exit codes: 0 success; 1 see the command (e.g. a project failed to index); 2 the command could not run (an "error:" line
        says why); 3 a server could not be reached or did not answer in time (database server, model download host).
        """;

    public static ParsedCommand Parse(string[] args)
    {
        string? command = null;
        string? data = null;
        var arguments = new List<string>();
        var options = new List<(string, string?)>();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var name = arg[2..];
                string? value = null;
                var eq = name.IndexOf('=');
                if (eq >= 0) { value = name[(eq + 1)..]; name = name[..eq]; }
                else if (!Flags.Contains(name) && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) value = args[++i];
                if (name == "data")
                {
                    data = value;
                    // Without a directory the option is reported by Validate instead of silently using the default data directory.
                    if (string.IsNullOrEmpty(value)) options.Add((name, value));
                }
                else if (name == "help") command = "help";
                else options.Add((name, value));
                continue;
            }
            if (command is null) command = arg;
            else arguments.Add(arg);
        }
        return new ParsedCommand(command, arguments, options, data);
    }
}

/// <summary>
/// The <c>--folder</c> value of <c>projects add</c>: <c>name=path</c>, then <c>;key=value</c> parts in any order. The Git mode follows from
/// the parts, not from their order: <c>git=</c> when given, else <c>RemoteMirror</c> with <c>remote=</c>, else <c>Ref</c> with <c>ref=</c>,
/// else <c>Auto</c> (<c>ref=main;remote=url</c> and <c>remote=url;ref=main</c> are the same mirror; the last of ref/remote used to win).
/// </summary>
public static class FolderSpecification
{
    public const string Syntax = "name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]";

    public static SourceFolder Parse(string spec)
    {
        var parts = spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var first = spec.Split(';', 2)[0].Trim().Split('=', 2);
        if (first is not { Length: 2 } || first[0].Length == 0) throw new ArgumentException($"Folder '{spec}' must start with name=path ({Syntax}).");
        var folder = new SourceFolder { Name = first[0], Path = first[1], GitMode = GitMode.Auto };
        string? gitRef = null, remote = null;
        GitMode? git = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts.Skip(1))
        {
            var kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            var key = kv[0].ToLowerInvariant();
            if (kv.Length != 2 || kv[1].Length == 0)
                throw new ArgumentException($"Folder '{spec}': '{part}' must look like key=value ({Syntax}).");
            if (!seen.Add(key)) throw new ArgumentException($"Folder '{spec}': '{key}=' is given twice.");
            switch (key)
            {
                case "kind": folder.Kind = ParseEnum<SourceKind>(spec, key, kv[1]); break;
                case "ref": gitRef = kv[1]; break;
                case "remote": remote = kv[1]; break;
                case "scope": folder.Scope = ParseEnum<KnowledgeScope>(spec, key, kv[1]); break;
                case "git": git = ParseEnum<GitMode>(spec, key, kv[1]); break;
                default: throw new ArgumentException($"Folder '{spec}': unknown part '{kv[0]}='. Use kind=, ref=, remote=, scope= or git= ({Syntax}).");
            }
        }
        folder.GitRef = gitRef;
        folder.RemoteUrl = remote;
        folder.GitMode = git ?? (remote is not null ? GitMode.RemoteMirror : gitRef is not null ? GitMode.Ref : GitMode.Auto);
        return folder;
    }

    private static T ParseEnum<T>(string spec, string key, string value) where T : struct, Enum =>
        !value.Any(char.IsAsciiDigit) && Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new ArgumentException($"Folder '{spec}': '{value}' is not a valid {key}= value. Use one of: " +
                                          string.Join(", ", Enum.GetNames<T>().Select(n => key == "git" ? n : n.ToLowerInvariant())) + ".");
}

public static class CliProviders
{
    public static IReadOnlyList<IDatabaseProviderModule> All { get; } = Discover();

    private static IReadOnlyList<IDatabaseProviderModule> Discover()
    {
        var list = new List<IDatabaseProviderModule> { new SqliteProviderModule() };
        var postgres = Type.GetType("ContextIndex.Infrastructure.PostgreSql.PostgreSqlProviderModule, ContextIndex.Infrastructure.PostgreSql", throwOnError: false);
        if (postgres is not null && Activator.CreateInstance(postgres) is IDatabaseProviderModule module) list.Add(module);
        return list;
    }
}
