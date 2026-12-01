// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Cli.Framework;

/// <summary>Where a command can run.</summary>
[Flags]
public enum CliModes
{
    /// <summary>In this process, directly on the data directory and the database (no server, no API key).</summary>
    Local = 1,
    /// <summary>Against a running server's HTTP API (<c>--server</c> or CONTEXTINDEX_SERVER, an API key).</summary>
    Remote = 2,
    Both = Local | Remote,
}

/// <summary>An option of a command: <c>--name value</c> (<see cref="Value"/> names the value) or a flag (<see cref="Value"/> null).</summary>
/// <param name="Name">Without the leading dashes.</param>
/// <param name="Value">The placeholder of the value in the help ("id", "n"), or null for a flag.</param>
/// <param name="Help">One line.</param>
/// <param name="Repeatable">The option may be given more than once.</param>
public sealed record CliOption(string Name, string? Value, string Help, bool Repeatable = false)
{
    public bool IsFlag => Value is null;

    public string Usage => IsFlag ? "--" + Name : $"--{Name} <{Value}>";

    public static CliOption Flag(string name, string help) => new(name, null, help);
    public static CliOption Text(string name, string value, string help, bool repeatable = false) => new(name, value, help, repeatable);
}

/// <summary>
/// A command of the command-line tool (<c>contextindex &lt;noun&gt; &lt;verb&gt; [arguments] [options]</c>). Commands are data: the
/// dispatcher, <c>--help</c>, the usage text, the CLI reference of the documentation site and the parity guard test (docs/CLI-API-PARITY.md)
/// all read these definitions.
/// </summary>
/// <param name="Name">The words of the command ("projects update", "index").</param>
/// <param name="Arguments">The positional arguments in the usage ("&lt;id&gt;", "[project ...]"), or "".</param>
/// <param name="Summary">What it does (one sentence, English).</param>
/// <param name="Modes">Where it runs.</param>
/// <param name="Options">Its options (besides the global ones).</param>
/// <param name="Api">The HTTP endpoint(s) it calls in remote mode ("PUT /api/v1/manage/projects/{id}"), or null.</param>
/// <param name="Audit">The audit actions it writes (local mode, or the endpoint in remote mode); empty for reads.</param>
/// <param name="Confirm">Destructive: asks for confirmation (or needs <c>--yes</c>), like the dialog of the user interface.</param>
/// <param name="Details">More text for <c>--help</c> and the reference (optional).</param>
public sealed record CliCommand(
    string Name,
    string Arguments,
    string Summary,
    CliModes Modes,
    IReadOnlyList<CliOption> Options,
    string? Api,
    IReadOnlyList<string> Audit,
    Func<CliContext, Task<int>> Run,
    bool Confirm = false,
    string? Details = null)
{
    /// <summary>The noun (the first word), the group of the reference.</summary>
    public string Noun => Name.Split(' ')[0];

    /// <summary>True for commands that only read.</summary>
    public bool ReadOnly => Audit.Count == 0;

    public string Usage => ("contextindex " + Name + (Arguments.Length > 0 ? " " + Arguments : "") + " " +
                            string.Join(" ", Options.Select(o => "[" + o.Usage + "]"))).TrimEnd();

    public CliOption? Option(string name) => Options.FirstOrDefault(o => o.Name == name) ?? CliGlobalOptions.Find(name, this);
}

/// <summary>The options every command accepts.</summary>
public static class CliGlobalOptions
{
    public static readonly CliOption Data = CliOption.Text("data", "dir", "The data directory (local mode; default: ContextIndex__DataDirectory or the platform default).");
    public static readonly CliOption Server = CliOption.Text("server", "url", "Remote mode: the server's address (default: CONTEXTINDEX_SERVER). The API key comes from CONTEXTINDEX_API_KEY or --api-key-file.");
    public static readonly CliOption ApiKeyFile = CliOption.Text("api-key-file", "file", "Remote mode: a file that contains the API key (instead of CONTEXTINDEX_API_KEY).");
    public static readonly CliOption Json = CliOption.Flag("json", "Print the result as JSON (the API's JSON in remote mode).");
    public static readonly CliOption Yes = CliOption.Flag("yes", "Confirm a destructive action without asking (scripts).");
    public static readonly CliOption Help = CliOption.Flag("help", "Show the help of the command.");

    public static IReadOnlyList<CliOption> All { get; } = [Data, Server, ApiKeyFile, Json, Yes, Help];

    /// <summary>A global option that applies to the command (--server and --api-key-file only where it can run remotely, --yes only where it asks).</summary>
    public static CliOption? Find(string name, CliCommand command) => name switch
    {
        "data" => Data,
        "server" or "api-key-file" when command.Modes.HasFlag(CliModes.Remote) => name == "server" ? Server : ApiKeyFile,
        "json" => Json,
        "yes" when command.Confirm || !command.ReadOnly => Yes,
        "help" => Help,
        _ => null,
    };
}

/// <summary>An error that ends a command with an <c>error:</c> line and an exit code.</summary>
public sealed class CliException(string message, int exitCode = CliExitCodes.Failed) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>The exit codes of the command-line tool.</summary>
public static class CliExitCodes
{
    public const int Success = 0;
    /// <summary>The command ran but its outcome is negative (a project failed to index, a verification failed, a test failed).</summary>
    public const int Negative = 1;
    /// <summary>The command could not run: wrong usage, validation, not found, conflict.</summary>
    public const int Failed = 2;
    /// <summary>A server could not be reached or did not answer in time (database, download host, the ContextIndex server).</summary>
    public const int Unreachable = 3;
    /// <summary>The server refused the credentials (401) or the permission (403): an API key without the scope, a disabled owner.</summary>
    public const int Forbidden = 4;
}
