// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.Cli.Framework;

/// <summary>
/// The dispatcher of the command-line tool: finds the command (the longest match of its words), checks its options, chooses local or remote
/// mode and runs it. Every error is one <c>error:</c> line with an exit code (<see cref="CliExitCodes"/>), never a stack trace.
/// </summary>
public static class CliApplication
{
    private static readonly HashSet<string> GlobalValueOptions = new(StringComparer.Ordinal) { "data", "server", "api-key-file" };

    /// <param name="secrets">
    /// Values of the secret variables (<c>CONTEXTINDEX_ADMIN_PASSWORD</c>, ...) for this run, read before the process environment: a host that
    /// runs the tool in its own process (the tests) passes them without changing the environment of every other caller.
    /// </param>
    /// <param name="installedServices">The services installed on this computer (default: discovered, <see cref="LocalStoreGuard"/>).</param>
    public static async Task<int> RunAsync(string[] args, TextWriter? output = null, TextWriter? error = null, TextReader? input = null, bool? inputRedirected = null,
        IReadOnlyDictionary<string, string>? secrets = null, Func<IReadOnlyList<InstalledService>>? installedServices = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;
        input ??= Console.In;
        var redirected = inputRedirected ?? Console.IsInputRedirected;
        Core.Text.RegexDefaults.Apply();

        var (words, ordered) = LeadingWords(args);
        args = ordered;
        var firstOptionIndex = words.Count;
        if (words.Count == 0)
        {
            if (args.Contains("--version")) return Version(output, verbose: false);
            var help = args.Any(a => a is "--help" or "-h");
            (help ? output : error).WriteLine(CliUsage.General());
            return help ? CliExitCodes.Success : CliExitCodes.Negative;
        }
        if (words[0] is "help" or "-h")
        {
            if (words.Count > 1 && CliCatalog.Find(words.Skip(1).ToList(), out _) is { } topic) output.WriteLine(CliUsage.Command(topic));
            else if (words.Count > 1 && CliCatalog.Noun(words[1]) is { Count: > 0 } nounCommands) output.WriteLine(CliUsage.Noun(words[1], nounCommands));
            else output.WriteLine(CliUsage.General());
            return CliExitCodes.Success;
        }

        var command = CliCatalog.Find(words, out var consumed);
        if (command is null)
        {
            // A noun alone runs its list command (projects, models, plugins) or shows its commands.
            if (CliCatalog.Noun(words[0]) is { Count: > 0 } commands)
            {
                if (words.Count == 1 && commands.FirstOrDefault(c => c.Name == words[0] + " list") is { } list && !args.Contains("--help")) command = list;
                else if (words.Count > 1)
                    return Fail(error, $"Unknown command '{words[0]} {words[1]}'.", CliUsage.Noun(words[0], commands));
                else if (args.Contains("--help"))
                {
                    output.WriteLine(CliUsage.Noun(words[0], commands));
                    return CliExitCodes.Success;
                }
                else
                {
                    // A noun without its verb (contextindex service): which commands it has, with their options.
                    return Fail(error, $"'{words[0]}' needs a command: {string.Join(", ", commands.Select(c => c.Name[(words[0].Length + 1)..]))}.",
                        string.Join("\n\n", commands.Select(CliUsage.Command)));
                }
                consumed = 1;
            }
            else return Fail(error, $"Unknown command '{words[0]}'.", CliUsage.General());
        }

        // Arguments: the leading words after the command and every positional token after the first option.
        var arguments = words.Skip(consumed!.Value).ToList();
        var options = new List<(string, string?)>();
        for (var i = firstOptionIndex; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal) || arg == "--")
            {
                if (arg != "--") arguments.Add(arg);
                continue;
            }
            var name = arg[2..];
            string? value = null;
            var eq = name.IndexOf('=');
            if (eq >= 0) { value = name[(eq + 1)..]; name = name[..eq]; }
            var option = command.Option(name);
            if (option is null)
            {
                var allowed = command.Options.Select(o => "--" + o.Name).ToList();
                return Fail(error, allowed.Count == 0
                    ? $"Unknown option '--{name}': '{command.Name}' has no options."
                    : $"Unknown option '--{name}' for '{command.Name}'. Its options: {string.Join(", ", allowed)}.", CliUsage.Command(command));
            }
            if (!option.IsFlag && value is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) value = args[++i];
            if (!option.IsFlag && string.IsNullOrEmpty(value)) return Fail(error, $"The option '--{name}' needs a value.", CliUsage.Command(command));
            if (option.IsFlag && value is not null) return Fail(error, $"The option '--{name}' takes no value.", CliUsage.Command(command));
            options.Add((name, value));
        }
        if (options.Any(o => o.Item1 == "help"))
        {
            output.WriteLine(CliUsage.Command(command));
            return CliExitCodes.Success;
        }

        // Local or remote mode.
        var explicitServer = options.LastOrDefault(o => o.Item1 == "server").Item2;
        string? server;
        if (command.Modes == CliModes.Local)
        {
            server = null;
        }
        else
        {
            server = explicitServer ?? (Environment.GetEnvironmentVariable(RemoteApi.ServerVariable) is { Length: > 0 } fromEnvironment ? fromEnvironment : null);
            if (server is null && !command.Modes.HasFlag(CliModes.Local))
                return Fail(error, $"'{command.Name}' changes or reads the live state of a running server: pass --server <url> (or set {RemoteApi.ServerVariable}) " +
                                   $"and an API key ({RemoteApi.ApiKeyVariable} or --api-key-file <file>).", null);
        }
        var data = options.LastOrDefault(o => o.Item1 == "data").Item2;
        if (server is not null && data is not null) return Fail(error, "--data and --server exclude each other: --data is local mode, --server remote mode.", null);

        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .AddInMemoryCollection(data is null ? [] : [new KeyValuePair<string, string?>("ContextIndex:DataDirectory", data)])
            .Build();
        // Before anything is opened: which data directory local mode works on, and whether an installed service uses another one.
        if (server is null && !LocalStoreGuard.Check(command, configuration, error, installedServices)) return CliExitCodes.Failed;
        // Anonymous usage statistics (feature usage): the command's name only, counted by the commands that open the database.
        CliFeatureUsage.Command = UsageKey(command, remote: server is not null);
        // Every audited action of a local command is attributed to the operating-system user who ran the CLI (cli:<user>, channel cli).
        using var actor = Core.Auditing.AuditContext.Begin(Core.Auditing.AuditActor.Cli(Environment.UserName));
        await using var context = new CliContext(command, arguments, options, configuration, output, error, input, redirected, server, secrets);
        try
        {
            return await command.Run(context);
        }
        catch (CliException ex)
        {
            return Fail(error, ex.Message, null, ex.ExitCode);
        }
        catch (Exception ex) when (CliErrors.Describe(ex) is { } network)
        {
            // An unreachable database server or download host, a timeout: one line and exit code 3 instead of a stack trace.
            return Fail(error, network.Message, null, network.ExitCode);
        }
        catch (ValidationException ex)
        {
            return Fail(error, Describe(ex), null);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Core.Security.NotFoundException or Core.Security.AccessDeniedException
                                       or IOException or TimeoutException or InvalidDataException or FormatException or UnauthorizedAccessException)
        {
            return Fail(error, ex.Message, null);
        }
    }

    private static string Describe(ValidationException ex)
    {
        var parts = ex.Errors.SelectMany(e => e.Value.Select(m => $"{e.Key}: {m}")).ToList();
        return parts.Count == 0 ? ex.Message : string.Join(" ", parts);
    }

    /// <summary>
    /// The command words before the first option, and the arguments in the order they are parsed: global options given before the command
    /// (--data dir, --server url, --api-key-file f) are moved behind it.
    /// </summary>
    private static (List<string> Words, string[] Ordered) LeadingWords(string[] args)
    {
        var rest = args.ToList();
        var leading = new List<string>();
        while (rest.Count > 0 && rest[0].StartsWith("--", StringComparison.Ordinal) && GlobalValueOptions.Contains(rest[0][2..].Split('=')[0]))
        {
            leading.Add(rest[0]);
            rest.RemoveAt(0);
            if (!leading[^1].Contains('=') && rest.Count > 0)
            {
                leading.Add(rest[0]);
                rest.RemoveAt(0);
            }
        }
        var words = rest.TakeWhile(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        return (words, [.. rest, .. leading]);
    }

    private static int Fail(TextWriter error, string message, string? usage, int exitCode = CliExitCodes.Failed)
    {
        error.WriteLine("error: " + message);
        if (usage is not null)
        {
            error.WriteLine();
            error.WriteLine(usage);
        }
        return exitCode;
    }

    /// <summary>
    /// The feature usage key of a command run (cli:&lt;words joined by dots&gt;.&lt;local|remote&gt;): the command and the mode, never its
    /// arguments. Local runs are stored with the local database's counts; remote runs send it once to the server (X-ContextIndex-Cli),
    /// which counts it like its own (only allow-listed keys are counted).
    /// </summary>
    public static string UsageKey(CliCommand command, bool remote) => command.Name.Replace(' ', '.') + (remote ? ".remote" : ".local");

    /// <summary>Every feature usage key a command run can produce (the allow-list of the cli category is this list).</summary>
    public static IEnumerable<string> UsageKeys() => CliCatalog.All
        .Where(c => c.Noun is not ("version" or "service" or "tray" or "setup-info"))
        .SelectMany(c => new[] { c.Modes.HasFlag(CliModes.Local) ? UsageKey(c, false) : null, c.Modes.HasFlag(CliModes.Remote) ? UsageKey(c, true) : null })
        .OfType<string>();

    public static int Version(TextWriter output, bool verbose) => AdminCommands.PrintVersion(output, verbose);
}

/// <summary>The help texts, generated from the command definitions.</summary>
public static class CliUsage
{
    public const string Header = "Usage: contextindex <command> [arguments] [options]";

    public static string General()
    {
        var text = new StringBuilder();
        text.AppendLine("ContextIndex command-line tool").AppendLine().AppendLine(Header).AppendLine();
        text.AppendLine("Commands (contextindex <command> --help shows the options of a command; L = local, R = remote mode):");
        foreach (var group in CliCatalog.All.GroupBy(c => c.Noun))
        {
            text.AppendLine();
            foreach (var command in group)
            {
                var head = (command.Name + (command.Arguments.Length > 0 ? " " + command.Arguments : "")).PadRight(44);
                text.Append("  ").Append(head).Append(' ').Append(ModeMark(command)).Append("  ").AppendLine(command.Summary);
            }
        }
        text.AppendLine().AppendLine(Modes()).AppendLine().AppendLine(ExitCodes());
        return text.ToString().TrimEnd();
    }

    public static string Noun(string noun, IReadOnlyList<CliCommand> commands)
    {
        var text = new StringBuilder($"{Header}\n\nCommands of '{noun}':\n");
        foreach (var command in commands)
            text.Append("  ").Append((command.Name + (command.Arguments.Length > 0 ? " " + command.Arguments : "")).PadRight(44)).Append(' ')
                .Append(ModeMark(command)).Append("  ").AppendLine(command.Summary);
        return text.ToString().TrimEnd();
    }

    public static string Command(CliCommand command)
    {
        var text = new StringBuilder();
        text.AppendLine(Header).AppendLine();
        text.AppendLine("  " + command.Usage).AppendLine();
        text.AppendLine(command.Summary);
        if (command.Details is { Length: > 0 } details) text.AppendLine().AppendLine(details);
        text.AppendLine().AppendLine("Mode: " + command.Modes switch
        {
            CliModes.Local => "local only (on the data directory; no server, no API key).",
            CliModes.Remote => "remote only (a running server: --server or CONTEXTINDEX_SERVER, and an API key).",
            _ => "local, or remote with --server (or CONTEXTINDEX_SERVER).",
        });
        if (command.Api is { } api) text.AppendLine("HTTP API: " + api);
        if (command.Audit.Count > 0) text.AppendLine("Audited: " + string.Join(", ", command.Audit));
        var options = command.Options.Concat(CliGlobalOptions.All.Where(g => command.Option(g.Name) == g && command.Options.All(o => o.Name != g.Name))).ToList();
        if (options.Count > 0)
        {
            text.AppendLine().AppendLine("Options:");
            foreach (var option in options)
                text.Append("  ").Append(option.Usage.PadRight(30)).Append(' ').AppendLine(option.Help + (option.Repeatable ? " (repeatable)" : ""));
        }
        return text.ToString().TrimEnd();
    }

    private static string ModeMark(CliCommand command) => command.Modes switch { CliModes.Local => "L ", CliModes.Remote => " R", _ => "LR" };

    public static string Modes() => """
        Local mode (default): the command works in this process on the data directory and the database (--data or ContextIndex__DataDirectory;
        database: ContextIndex__Database__Provider and ContextIndex__Database__ConnectionString). Whoever runs it with access to the data directory
        acts as a local administrator, audited as cli:<operating-system user>. A server running on the same data directory sees the changes.
        Remote mode: --server <url> (or CONTEXTINDEX_SERVER) calls a running server's HTTP API with an API key from CONTEXTINDEX_API_KEY or
        --api-key-file <file> (never on the command line). The key's owner is the actor; it needs the write scope for management and the admin
        scope for administration. Commands that change the live state of a server (devices, loading models, running indexing) are remote only.
        """;

    public static string ExitCodes() => """
        Exit codes: 0 success; 1 see the command (e.g. a project failed to index, a check failed, an answer was no); 2 the command could not
        run (an "error:" line says why); 3 a server could not be reached or did not answer in time (database server, download host, the
        ContextIndex server); 4 the server refused the API key or its permission (401, 403).
        """;
}
