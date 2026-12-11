// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.State;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;

namespace ContextIndex.Agent;

/// <summary>Adding and removing synced folders.</summary>
public static class AgentFolders
{
    private static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// Registers a local folder: resolves it once (links are followed here, never during scans), refuses overlaps with other synced folders,
    /// and creates its synced folder on the server (a new personal project, an existing one with <paramref name="project"/> = its id, or
    /// takes over another device's folder with <paramref name="takeover"/>). Only the leaf name, an agent-generated id and the sanitized Git
    /// remote leave the computer; never the local path.
    /// </summary>
    public static async Task<AgentRoot> AddAsync(AgentWorkspace workspace, AgentApiClient api, string directory, string? project, Guid? takeover, SourceKind? kind,
        CancellationToken cancellationToken = default)
    {
        var path = Resolve(directory);
        var leaf = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(leaf)) throw new AgentException("A whole drive or the file system root cannot be synced; choose a folder.");
        var state = Path.GetFullPath(workspace.Paths.StateDirectory);
        if (IsSameOrBelow(state, path) || IsSameOrBelow(path, state)) throw new AgentException("The agent's own data folder cannot be synced.");
        foreach (var existing in workspace.State.ListRoots())
        {
            if (string.Equals(existing.LocalPath, path, PathComparison)) throw new AgentException($"{path} is already synced.");
            if (IsSameOrBelow(path, existing.LocalPath) || IsSameOrBelow(existing.LocalPath, path))
                throw new AgentException($"{path} overlaps with the synced folder {existing.LocalPath}; synced folders cannot be nested.");
        }
        var rootId = Guid.NewGuid();
        ClientSourceInfo source;
        if (takeover is { } sourceId)
        {
            source = await api.TakeoverAsync(sourceId, cancellationToken);
        }
        else
        {
            var request = new CreateClientSourceRequest(rootId, leaf.Length > 120 ? leaf[..120] : leaf) { GitRemote = GitRemote.Read(path) };
            if (project is { Length: > 0 })
                request = project.StartsWith("u-", StringComparison.Ordinal) ? request with { ExistingProjectId = project } : request with { ProjectName = project };
            source = await api.CreateSourceAsync(request, cancellationToken);
        }
        var root = new AgentRoot
        {
            RootId = takeover is null ? rootId : source.RootId == Guid.Empty ? rootId : source.RootId,
            LocalPath = path, SourceId = source.SourceId, ProjectId = source.ProjectId, DisplayName = source.DisplayName,
            Kind = kind ?? source.Kind ?? SourceKind.Mixed, Generation = 0, NeedsFull = true, State = AgentRootStates.New, AddedAt = DateTimeOffset.UtcNow,
        };
        workspace.State.SaveRoot(root);
        workspace.Log.Info($"Added {path} as synced folder {source.SourceId} of project {source.ProjectId}.");
        return root;
    }

    /// <summary>
    /// Stops syncing a folder and forgets its local state. The server copy is kept (owner decision Q21) unless
    /// <paramref name="deleteServerCopy"/>: then the synced folder and its personal project are deleted on the server.
    /// </summary>
    public static async Task RemoveAsync(AgentWorkspace workspace, AgentApiClient? api, AgentRoot root, bool deleteServerCopy, CancellationToken cancellationToken = default)
    {
        if (api is not null && root.OpenSession is { } session)
        {
            try { await api.AbortSessionAsync(session, cancellationToken); }
            catch (AgentApiException ex) when (ex.ExitCode != AgentExitCodes.Forbidden) { }
        }
        if (deleteServerCopy)
        {
            ArgumentNullException.ThrowIfNull(api);
            await api.DeleteSourceAsync(root.SourceId, deleteProject: true, cancellationToken);
        }
        workspace.State.RemoveRoot(root.RootId);
        workspace.Log.Info($"Removed {root.LocalPath}{(deleteServerCopy ? " and its server copy" : "; the server copy is kept")}.");
    }

    /// <summary>The synced folder for a path given on the command line (the folder itself, after resolving).</summary>
    public static AgentRoot? Find(AgentWorkspace workspace, string directory)
    {
        var full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? resolved = null;
        try { resolved = Directory.Exists(full) ? Resolve(full) : null; }
        catch (AgentException) { resolved = null; }
        return workspace.State.ListRoots().FirstOrDefault(r => string.Equals(r.LocalPath, full, PathComparison) || string.Equals(r.LocalPath, resolved, PathComparison));
    }

    /// <summary>The full path of an existing directory, with a link or junction at the folder itself resolved.</summary>
    public static string Resolve(string directory)
    {
        var full = Path.GetFullPath(directory);
        var info = new DirectoryInfo(full);
        if (!info.Exists) throw new AgentException($"The folder {full} does not exist.");
        if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target) full = target.FullName;
        var root = Path.GetPathRoot(full);
        return full.Length > (root?.Length ?? 0) ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    private static bool IsSameOrBelow(string path, string parent)
    {
        var p = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return string.Equals(path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, p, PathComparison)
               || path.StartsWith(p, PathComparison);
    }
}

/// <summary>The Git remote of a working copy, without credentials (sent so the server can match citations to the AI tool's checkout).</summary>
public static class GitRemote
{
    /// <summary>The sanitized URL of the remote <c>origin</c> (else the first remote) of the repository at <paramref name="directory"/>, or null.</summary>
    public static string? Read(string directory)
    {
        try
        {
            var git = Path.Combine(directory, ".git");
            string? config = null;
            if (Directory.Exists(git)) config = Path.Combine(git, "config");
            else if (File.Exists(git) && File.ReadAllText(git).Trim() is { } pointer && pointer.StartsWith("gitdir:", StringComparison.Ordinal))
            {
                // A worktree: .git/worktrees/<name> has a commondir that points at the main .git directory with the config.
                var gitDir = Path.GetFullPath(Path.Combine(directory, pointer["gitdir:".Length..].Trim()));
                var common = Path.Combine(gitDir, "commondir");
                config = File.Exists(common) ? Path.Combine(Path.GetFullPath(Path.Combine(gitDir, File.ReadAllText(common).Trim())), "config") : Path.Combine(gitDir, "config");
            }
            return config is not null && File.Exists(config) ? Parse(File.ReadAllLines(config)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static string? Parse(IEnumerable<string> lines)
    {
        string? section = null;
        string? origin = null;
        string? first = null;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                section = line;
                continue;
            }
            if (section is null || !section.StartsWith("[remote ", StringComparison.Ordinal)) continue;
            var eq = line.IndexOf('=');
            if (eq < 0 || !line[..eq].Trim().Equals("url", StringComparison.OrdinalIgnoreCase)) continue;
            var url = Sanitize(line[(eq + 1)..].Trim());
            if (url is null) continue;
            first ??= url;
            if (section == "[remote \"origin\"]") origin ??= url;
        }
        return origin ?? first;
    }

    /// <summary>Removes user names, passwords and tokens, the query and the fragment; null for local paths and invalid values.</summary>
    public static string? Sanitize(string url)
    {
        if (url.Length == 0 || url.Length > 2000) return null;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "ssh" or "git")
        {
            var builder = new UriBuilder(uri) { UserName = "", Password = "", Query = "", Fragment = "" };
            var text = builder.Uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
            return text.Length <= 500 ? text : null;
        }
        // scp-like: [user@]host:path (the user of an SSH remote is not a secret, but it is dropped as well).
        var colon = url.IndexOf(':');
        if (colon > 0 && !url.Contains("://", StringComparison.Ordinal) && !(colon == 1 && char.IsAsciiLetter(url[0])))
        {
            var host = url[..colon];
            var at = host.LastIndexOf('@');
            if (at >= 0) host = host[(at + 1)..];
            var text = host + ":" + url[(colon + 1)..];
            return text.Length <= 500 && !text.Any(char.IsWhiteSpace) ? text : null;
        }
        return null;
    }
}
