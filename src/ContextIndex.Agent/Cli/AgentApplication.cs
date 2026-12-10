// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;

namespace ContextIndex.Agent.Cli;

/// <summary>
/// The dispatcher of <c>contextindex-agent</c>: finds the command, checks its options and runs it. Every error is one <c>error:</c> line with
/// an exit code (<see cref="AgentExitCodes"/>, the same values as the <c>contextindex</c> tool's), never a stack trace.
/// </summary>
public static class AgentApplication
{
    /// <param name="environment">Reads environment variables (default: the process environment); the tests pass their own.</param>
    public static async Task<int> RunAsync(string[] args, TextWriter? output = null, TextWriter? error = null, TextReader? input = null, bool? inputRedirected = null,
        Func<string, string?>? environment = null, CancellationToken cancellationToken = default)
    {
        output ??= Console.Out;
        error ??= Console.Error;
        input ??= Console.In;
        environment ??= Environment.GetEnvironmentVariable;
        var redirected = inputRedirected ?? Console.IsInputRedirected;
        Core.Text.RegexDefaults.Apply();

        if (args.Length == 0)
        {
            error.WriteLine(AgentUsage.General());
            return AgentExitCodes.Negative;
        }
        if (args[0] is "--version" or "version")
        {
            output.WriteLine($"contextindex-agent {Protocol.AgentVersion.Current} ({Core.Versioning.ProductInfo.RuntimeIdentifier})");
            return AgentExitCodes.Success;
        }
        if (args[0] is "--help" or "-h" or "help")
        {
            if (args.Length > 1 && AgentCatalog.Find(args[1]) is { } topic) output.WriteLine(AgentUsage.Command(topic));
            else output.WriteLine(AgentUsage.General());
            return AgentExitCodes.Success;
        }
        var command = AgentCatalog.Find(args[0]);
        if (command is null) return Fail(error, $"Unknown command '{args[0]}'.", AgentUsage.General());

        var arguments = new List<string>();
        var options = new List<(string, string?)>();
        for (var i = 1; i < args.Length; i++)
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
                    : $"Unknown option '--{name}' for '{command.Name}'. Its options: {string.Join(", ", allowed)}.", AgentUsage.Command(command));
            }
            if (!option.IsFlag && value is null && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) value = args[++i];
            if (!option.IsFlag && string.IsNullOrEmpty(value)) return Fail(error, $"The option '--{name}' needs a value.", AgentUsage.Command(command));
            if (option.IsFlag && value is not null) return Fail(error, $"The option '--{name}' takes no value.", AgentUsage.Command(command));
            if (!option.Repeatable && !option.IsFlag && options.Any(o => o.Item1 == name))
                return Fail(error, $"The option '--{name}' can be given only once.", AgentUsage.Command(command));
            options.Add((name, value));
        }
        if (options.Any(o => o.Item1 == "help"))
        {
            output.WriteLine(AgentUsage.Command(command));
            return AgentExitCodes.Success;
        }
        var maxArguments = command.Arguments.Length == 0 ? 0 : command.Arguments.Split(' ').Length;
        if (arguments.Count > maxArguments)
            return Fail(error, $"Too many arguments for '{command.Name}': {string.Join(" ", arguments.Skip(maxArguments))}.", AgentUsage.Command(command));
        if (command.Arguments.StartsWith('<') && arguments.Count == 0)
            return Fail(error, $"'{command.Name}' needs {command.Arguments}.", AgentUsage.Command(command));

        using var context = new AgentContext(command, arguments, options, output, error, input, redirected, environment, cancellationToken);
        var exitCode = await RunCommandAsync(command, context, error, cancellationToken);
        // A link opened from the browser runs in a console window of its own that closes when the command ends: keep the result readable.
        if (context.Get("link") is not null && !redirected)
        {
            output.WriteLine("Press Enter to close this window.");
            input.ReadLine();
        }
        return exitCode;
    }

    private static async Task<int> RunCommandAsync(AgentCommand command, AgentContext context, TextWriter error, CancellationToken cancellationToken)
    {
        try
        {
            return await command.Run(context);
        }
        catch (AgentException ex)
        {
            return Fail(error, ex.Message, null, ex.ExitCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Fail(error, "Cancelled.", null, AgentExitCodes.Negative);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
                                       or Microsoft.Data.Sqlite.SqliteException or System.Security.Cryptography.CryptographicException)
        {
            return Fail(error, ex.Message, null);
        }
    }

    private static int Fail(TextWriter error, string message, string? usage, int exitCode = AgentExitCodes.Failed)
    {
        error.WriteLine("error: " + Core.ClientAgents.SecretPatterns.Redact(message, out _));
        if (usage is not null)
        {
            error.WriteLine();
            error.WriteLine(usage);
        }
        return exitCode;
    }
}

/// <summary>The help texts, generated from the command definitions.</summary>
public static class AgentUsage
{
    public const string Header = "Usage: contextindex-agent <command> [arguments] [options]";

    public static string General()
    {
        var text = new StringBuilder();
        text.AppendLine("ContextIndex client agent: syncs folders of this computer to your personal area on a ContextIndex server.").AppendLine();
        text.AppendLine(Header).AppendLine().AppendLine("Commands (contextindex-agent <command> --help shows the options of a command):").AppendLine();
        foreach (var command in AgentCatalog.All)
            text.Append("  ").Append((command.Name + (command.Arguments.Length > 0 ? " " + command.Arguments : "")).PadRight(28)).Append(' ').AppendLine(command.Summary);
        text.AppendLine().AppendLine(ExitCodes);
        return text.ToString().TrimEnd();
    }

    public static string Command(AgentCommand command)
    {
        var text = new StringBuilder();
        text.AppendLine(Header).AppendLine();
        text.AppendLine("  " + command.Usage).AppendLine();
        text.AppendLine(command.Summary);
        if (command.Details is { Length: > 0 } details) text.AppendLine().AppendLine(details);
        text.AppendLine();
        if (command.Api is { } api) text.AppendLine("Server API: " + api);
        if (command.Audit.Count > 0) text.AppendLine("Audited on the server: " + string.Join(", ", command.Audit));
        var options = command.Options.Concat(AgentGlobalOptions.All.Where(g => command.Option(g.Name) == g && command.Options.All(o => o.Name != g.Name))).ToList();
        if (options.Count > 0)
        {
            text.AppendLine().AppendLine("Options:");
            foreach (var option in options)
                text.Append("  ").Append(option.Usage.PadRight(32)).Append(' ').AppendLine(option.Help + (option.Repeatable ? " (repeatable)" : ""));
        }
        return text.ToString().TrimEnd();
    }

    public const string ExitCodes =
        "Exit codes: 0 success; 1 the outcome is negative (a folder could not be synced completely, not enrolled); 2 the command could not run " +
        "(an \"error:\" line says why); 3 the server could not be reached or did not answer in time; 4 the server refused this device " +
        "(revoked, unknown or expired token, disabled owner) or the action.";
}
