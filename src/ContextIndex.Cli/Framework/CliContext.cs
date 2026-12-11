// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli.Framework;

/// <summary>The parsed invocation of one command: its arguments and options, the mode, the services (local) or the HTTP API (remote).</summary>
public sealed class CliContext : IAsyncDisposable
{
    private readonly IConfiguration configuration;
    private readonly IReadOnlyDictionary<string, string>? secrets;
    private ServiceProvider? services;
    private RemoteApi? remote;
    private bool initialized;

    public CliContext(CliCommand command, IReadOnlyList<string> arguments, IReadOnlyList<(string Name, string? Value)> options, IConfiguration configuration,
        TextWriter output, TextWriter error, TextReader input, bool inputRedirected, string? server, IReadOnlyDictionary<string, string>? secrets = null)
    {
        this.secrets = secrets;
        Command = command;
        Arguments = arguments;
        Options = options;
        this.configuration = configuration;
        Out = output;
        Error = error;
        In = input;
        InputRedirected = inputRedirected;
        Server = server;
    }

    public CliCommand Command { get; }
    public IReadOnlyList<string> Arguments { get; }
    public IReadOnlyList<(string Name, string? Value)> Options { get; }
    public TextWriter Out { get; }
    public TextWriter Error { get; }
    public TextReader In { get; }
    public bool InputRedirected { get; }

    /// <summary>The server of remote mode (--server or CONTEXTINDEX_SERVER), null in local mode.</summary>
    public string? Server { get; }

    public bool IsRemote => Server is not null;
    public bool Json => Has("json");

    public bool Has(string name) => Options.Any(o => o.Name == name);
    public string? Value(string name) => Options.LastOrDefault(o => o.Name == name).Value;
    public IReadOnlyList<string> Values(string name) => Options.Where(o => o.Name == name && o.Value is not null).Select(o => o.Value!).ToList();

    /// <summary>The positional argument at <paramref name="index"/>, or an error naming it.</summary>
    public string Argument(int index, string name) =>
        index < Arguments.Count ? Arguments[index] : throw new CliException($"Missing {name}. Usage: {Command.Usage}");

    public string? OptionalArgument(int index) => index < Arguments.Count ? Arguments[index] : null;

    public int? IntValue(string name)
    {
        if (Value(name) is not { } text) return null;
        return int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value : throw new CliException($"--{name} needs a whole number, not '{text}'.");
    }

    public bool? BoolValue(string name)
    {
        if (Value(name) is not { } text) return null;
        return text.ToLowerInvariant() switch
        {
            "true" or "yes" or "on" or "1" => true,
            "false" or "no" or "off" or "0" => false,
            _ => throw new CliException($"--{name} needs true or false, not '{text}'."),
        };
    }

    /// <summary>The services of local mode (built at the first use; the database schema is checked like every local command).</summary>
    public IServiceProvider Services
    {
        get
        {
            if (services is not null) return services;
            if (IsRemote) throw new InvalidOperationException("Remote mode has no local services.");
            services = CliHost.BuildServices(configuration, CliHost.SchemaOwnerFor(Command));
            // A console application has no synchronization context: waiting here is safe.
            CliHost.InitializeAsync(services, CliHost.SchemaOwnerFor(Command), CancellationToken.None).GetAwaiter().GetResult();
            initialized = true;
            return services;
        }
    }

    /// <summary>The configuration (environment variables and --data).</summary>
    public IConfiguration Configuration => configuration;

    /// <summary>A scope of the local services (dispose it).</summary>
    public IServiceScope CreateScope() => Services.CreateScope();

    /// <summary>The HTTP API of remote mode.</summary>
    public RemoteApi Remote => remote ??= RemoteApi.Create(Server ?? throw new CliException("No server: pass --server <url> or set CONTEXTINDEX_SERVER."),
        Value("api-key-file"), CliApplication.UsageKey(Command, remote: true));

    /// <summary>Asks before a destructive action (like the confirmation dialog of the user interface); --yes answers yes.</summary>
    public void Confirm(string question)
    {
        if (Has("yes")) return;
        if (InputRedirected)
            throw new CliException($"{question} Repeat with --yes to confirm (no terminal to ask on).");
        Error.Write(question + " [y/N] ");
        var answer = In.ReadLine()?.Trim().ToLowerInvariant();
        if (answer is not ("y" or "yes")) throw new CliException("Cancelled.", CliExitCodes.Negative);
    }

    /// <summary>Reads a secret (password, token): from <paramref name="variable"/> (the run's own values first), else from a prompt without echo.</summary>
    public string ReadSecret(string prompt, string variable)
    {
        if (secrets?.GetValueOrDefault(variable) is { Length: > 0 } given) return given;
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } fromEnvironment) return fromEnvironment;
        if (InputRedirected) throw new CliException($"Set {variable} when input is redirected.");
        Error.Write(prompt);
        var buffer = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (buffer.Length > 0) buffer.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
        }
        Error.WriteLine();
        return buffer.ToString();
    }

    /// <summary>Prints a result: JSON with --json, else the human form.</summary>
    public void Print(object? value, Action<CliContext>? human = null)
    {
        if (Json || human is null)
        {
            Out.WriteLine(CliOutput.Json(value));
            return;
        }
        human(this);
    }

    /// <summary>Prints a JSON result of the API: as JSON with --json, else as a table (arrays) or "name: value" lines (objects).</summary>
    public void PrintNode(JsonNode? node, params string[] columns)
    {
        if (Json) Out.WriteLine(node is null ? "null" : node.ToJsonString(CliOutput.Indented));
        else CliOutput.Human(Out, node, columns);
    }

    public void Line(string text = "") => Out.WriteLine(text);

    public async ValueTask DisposeAsync()
    {
        remote?.Dispose();
        if (services is not null)
        {
            // Feature usage only of commands that reached the database (an unreachable server is reported once, not again here).
            if (initialized) await CliFeatureUsage.StoreAsync(services);
            await services.DisposeAsync();
        }
    }

    /// <summary>Serializes a value of local mode the way the API would (camelCase, enums as text).</summary>
    public static JsonNode? ToNode(object? value) => value is null ? null : JsonSerializer.SerializeToNode(value, CliOutput.Web);
}
