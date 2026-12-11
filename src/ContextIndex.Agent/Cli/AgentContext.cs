// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Agent.Security;

namespace ContextIndex.Agent.Cli;

/// <summary>The parsed invocation of a command and what it needs: arguments, options, output, the environment and the workspace.</summary>
public sealed class AgentContext : IDisposable
{
    private readonly List<(string Name, string? Value)> options;
    private AgentWorkspace? workspace;

    internal AgentContext(AgentCommand command, IReadOnlyList<string> arguments, List<(string Name, string? Value)> options, TextWriter output, TextWriter error,
        TextReader input, bool inputRedirected, Func<string, string?> environment, CancellationToken cancellationToken)
    {
        Command = command;
        Arguments = arguments;
        this.options = options;
        Output = output;
        Error = error;
        Input = input;
        InputRedirected = inputRedirected;
        Environment = environment;
        CancellationToken = cancellationToken;
    }

    public AgentCommand Command { get; }
    public IReadOnlyList<string> Arguments { get; }
    public TextWriter Output { get; }
    public TextWriter Error { get; }
    public TextReader Input { get; }
    public bool InputRedirected { get; }
    public Func<string, string?> Environment { get; }
    public CancellationToken CancellationToken { get; }

    public bool Json => Has("json");

    public bool Has(string name) => options.Any(o => o.Name == name);

    public string? Get(string name) => options.LastOrDefault(o => o.Name == name).Value;

    public IReadOnlyList<string> GetAll(string name) => options.Where(o => o.Name == name && o.Value is not null).Select(o => o.Value!).ToList();

    /// <summary>The positional argument at <paramref name="index"/>, or null.</summary>
    public string? Argument(int index) => index < Arguments.Count ? Arguments[index] : null;

    /// <summary>The paths, settings (with the run's options as the command-line layer), state and token store of this OS user.</summary>
    public AgentWorkspace Workspace => workspace ??= CreateWorkspace();

    /// <summary>A new workspace with freshly read settings (<c>run --background</c> reads them again after waiting); the caller disposes it.</summary>
    public AgentWorkspace CreateWorkspace()
    {
        var paths = AgentPaths.ForCurrentUser(Environment);
        var layer = new Dictionary<string, string>(StringComparer.Ordinal);
        // Options of network commands that override the stored settings for this run (configure stores them instead).
        if (Command.Name != "configure")
        {
            if (Get("proxy") is { } proxy) layer[AgentSettingKey.Proxy.Name] = proxy;
            if (Get("extra-root-certificate") is { } certificate) layer[AgentSettingKey.ExtraRootCertificate.Name] = Path.GetFullPath(certificate);
        }
        var settings = AgentConfiguration.Load(paths, layer, Environment);
        var log = new AgentLog(paths.LogDirectory);
        foreach (var problem in settings.Problems) log.Warn(problem);
        return new AgentWorkspace(paths, settings, DeviceTokenStore.ForCurrentUser(paths), log);
    }

    /// <summary>Asks before a destructive action: <c>--yes</c> confirms; without a terminal the command fails instead of waiting.</summary>
    public bool Confirm(string question)
    {
        if (Has("yes")) return true;
        if (InputRedirected) throw new AgentException(question + " Pass --yes to confirm without asking.");
        Output.Write(question + " [y/N] ");
        Output.Flush();
        var answer = Input.ReadLine()?.Trim();
        return answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    public void WriteJson(JsonNode node) => Output.WriteLine(node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

    public void Dispose() => workspace?.Dispose();
}
