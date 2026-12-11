// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Cli;

/// <summary>The arguments of the older command implementations (plugins, migrate, backup, service): a sub-command and the options.</summary>
public sealed record ParsedCommand(string? Command, IReadOnlyList<string> Arguments, IReadOnlyList<(string Name, string? Value)> Options, string? DataDirectory)
{
    /// <summary>The parsed command of <paramref name="context"/> with <paramref name="sub"/> as the first argument (the verb of the older form).</summary>
    public static ParsedCommand From(Framework.CliContext context, string? sub = null) =>
        new(context.Command.Noun, sub is null ? context.Arguments : [sub, .. context.Arguments], context.Options, context.Value("data"));

    public bool Has(string name) => Options.Any(o => o.Name == name);
    public string? Value(string name) => Options.LastOrDefault(o => o.Name == name).Value;
    public IEnumerable<string> Values(string name) => Options.Where(o => o.Name == name && o.Value is not null).Select(o => o.Value!);
}

/// <summary>
/// The <c>--folder</c> value of <c>projects add</c>: <c>name=path</c>, then <c>;key=value</c> parts in any order. The Git mode follows from
/// the parts, not from their order: <c>git=</c> when given, else <c>RemoteMirror</c> with <c>remote=</c>, else <c>Ref</c> with <c>ref=</c>,
/// else <c>Auto</c> (<c>ref=main;remote=url</c> and <c>remote=url;ref=main</c> are the same mirror; the last of ref/remote used to win).
/// </summary>
public static class FolderSpecification
{
    public const string Syntax = "name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]";

    /// <summary>
    /// Parses a folder and, without <c>kind=</c>, chooses its kind from the files in the folder (<see cref="SourceKindDetector"/>): code, documentation
    /// or mixed. A remote mirror without <c>kind=</c> is mixed; a folder that cannot be read here needs <c>kind=</c>. <paramref name="note"/> says
    /// what was chosen and why.
    /// </summary>
    public static SourceFolder ParseDetectingKind(string spec, Action<string> note)
    {
        var folder = Parse(spec, out var kindGiven);
        if (kindGiven) return folder;
        if (folder.GitMode == GitMode.RemoteMirror)
        {
            folder.Kind = SourceKind.Mixed;
            note($"Folder '{folder.Name}': kind=mixed (a remote mirror; add ;kind=code or ;kind=documentation to choose).");
            return folder;
        }
        if (!Directory.Exists(folder.Path))
            throw new ArgumentException($"Folder '{folder.Name}': '{folder.Path}' cannot be read here to choose its kind; add ;kind=code, ;kind=documentation or ;kind=mixed.");
        var suggestion = ContextIndex.Modules.Projects.SourceKindDetector.Detect(folder.Path);
        folder.Kind = suggestion.Kind;
        note($"Folder '{folder.Name}': kind={suggestion.Kind.ToString().ToLowerInvariant()} ({suggestion.Reason}; add ;kind=... to choose).");
        return folder;
    }

    public static SourceFolder Parse(string spec) => Parse(spec, out _);

    public static SourceFolder Parse(string spec, out bool kindGiven)
    {
        var parts = spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var first = spec.Split(';', 2)[0].Trim().Split('=', 2);
        if (first is not { Length: 2 } || first[0].Length == 0) throw new ArgumentException($"Folder '{spec}' must start with name=path ({Syntax}).");
        var folder = new SourceFolder { Name = first[0], Path = first[1], GitMode = GitMode.Auto };
        kindGiven = false;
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
                case "kind": folder.Kind = ParseEnum<SourceKind>(spec, key, kv[1]); kindGiven = true; break;
                case "ref": gitRef = kv[1]; break;
                case "remote": remote = kv[1]; break;
                case "scope": folder.Scope = ParseEnum<KnowledgeScope>(spec, key, kv[1]); break;
                case "git": git = ParseEnum(spec, key, kv[1], ProjectValidation.UserSelectableGitModes); break;
                default: throw new ArgumentException($"Folder '{spec}': unknown part '{kv[0]}='. Use kind=, ref=, remote=, scope= or git= ({Syntax}).");
            }
        }
        folder.GitRef = gitRef;
        folder.RemoteUrl = remote;
        folder.GitMode = git ?? (remote is not null ? GitMode.RemoteMirror : gitRef is not null ? GitMode.Ref : GitMode.Auto);
        return folder;
    }

    // allowed: the values a user may choose (default: every defined value); internal values are neither accepted nor listed.
    private static T ParseEnum<T>(string spec, string key, string value, IReadOnlyList<T>? allowed = null) where T : struct, Enum
    {
        var choices = allowed ?? Enum.GetValues<T>();
        return !value.Any(char.IsAsciiDigit) && Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && choices.Contains(parsed)
            ? parsed
            : throw new ArgumentException($"Folder '{spec}': '{value}' is not a valid {key}= value. Use one of: " +
                                          string.Join(", ", choices.Select(v => v.ToString()).Select(n => key == "git" ? n : n.ToLowerInvariant())) + ".");
    }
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
