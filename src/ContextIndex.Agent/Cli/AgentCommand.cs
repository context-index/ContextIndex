// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Agent.Cli;

/// <summary>An option of an agent command: <c>--name value</c> (<see cref="Value"/> names the value) or a flag (<see cref="Value"/> null).</summary>
public sealed record AgentOption(string Name, string? Value, string Help, bool Repeatable = false)
{
    public bool IsFlag => Value is null;

    public string Usage => IsFlag ? "--" + Name : $"--{Name} <{Value}>";

    public static AgentOption Flag(string name, string help) => new(name, null, help);

    public static AgentOption Text(string name, string value, string help, bool repeatable = false) => new(name, value, help, repeatable);
}

/// <summary>
/// A command of <c>contextindex-agent</c>. Commands are data, like the <c>contextindex</c> tool's: the dispatcher, <c>--help</c>, the usage
/// text and the generated reference page of the documentation site read these definitions.
/// </summary>
/// <param name="Name">The command word ("enroll").</param>
/// <param name="Arguments">The positional arguments in the usage ("&lt;dir&gt;", "[server]"), or "".</param>
/// <param name="Summary">What it does (one sentence, English).</param>
/// <param name="Options">Its options (besides the global ones).</param>
/// <param name="Api">The agent endpoints it calls, or null when it works locally only.</param>
/// <param name="Audit">The audit actions the server writes for it; empty when nothing changes on the server.</param>
/// <param name="Confirm">Destructive: asks for confirmation (or needs <c>--yes</c>).</param>
/// <param name="Details">More text for <c>--help</c> and the reference (optional).</param>
public sealed record AgentCommand(
    string Name,
    string Arguments,
    string Summary,
    IReadOnlyList<AgentOption> Options,
    string? Api,
    IReadOnlyList<string> Audit,
    Func<AgentContext, Task<int>> Run,
    bool Confirm = false,
    string? Details = null)
{
    public string Usage => ("contextindex-agent " + Name + (Arguments.Length > 0 ? " " + Arguments : "") + " " +
                            string.Join(" ", Options.Select(o => "[" + o.Usage + "]"))).TrimEnd();

    /// <summary>The option of this command or a global option that applies to it.</summary>
    public AgentOption? Option(string name) => Options.FirstOrDefault(o => o.Name == name) ?? AgentGlobalOptions.Find(name, this);
}

/// <summary>The options every command accepts.</summary>
public static class AgentGlobalOptions
{
    public static readonly AgentOption Json = AgentOption.Flag("json", "Print the result as JSON.");
    public static readonly AgentOption Yes = AgentOption.Flag("yes", "Confirm a destructive action without asking (scripts).");
    public static readonly AgentOption Help = AgentOption.Flag("help", "Show the help of the command.");

    public static IReadOnlyList<AgentOption> All { get; } = [Json, Yes, Help];

    public static AgentOption? Find(string name, AgentCommand command) => name switch
    {
        "json" => Json,
        "yes" when command.Confirm => Yes,
        "help" => Help,
        _ => null,
    };
}
