// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Projects;

/// <summary>A registered folder that the current source policy rejects (it is skipped by every indexing run).</summary>
public sealed record SourcePolicyFolderViolation
{
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }
    public required Guid FolderId { get; init; }
    public required string FolderName { get; init; }
    /// <summary>The folder path, or the remote URL for remote mirrors.</summary>
    public required string Location { get; init; }
    public required GitMode GitMode { get; init; }
    public required SourcePathViolationReason Reason { get; init; }
    /// <summary>Actionable English message (<see cref="SourcePathViolation.Message"/>).</summary>
    public required string Message { get; init; }
    /// <summary>The configuration entry that would accept the folder (null when configuration cannot fix it).</summary>
    public string? SuggestedEntry { get; init; }
    /// <summary>Time of the latest indexing diagnostic that reported the folder as not indexed (null: no run since).</summary>
    public DateTimeOffset? LastReportedAt { get; init; }
    /// <summary>The structured violation (for localized rendering).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public SourcePathViolation? Violation { get; init; }
}

/// <summary>Effective source policy of the server and the registered folders that violate it, with the configuration to fix them.</summary>
public sealed record SourcePolicyReport
{
    public required DeploymentMode DeploymentMode { get; init; }
    /// <summary>Configured <c>ContextIndex:AllowedSourceRoots</c> (empty: see <see cref="AnyLocalPath"/>).</summary>
    public required IReadOnlyList<string> AllowedSourceRoots { get; init; }
    /// <summary>True in local mode without roots: any local fixed path outside the denied paths is accepted.</summary>
    public bool AnyLocalPath => AllowedSourceRoots.Count == 0 && DeploymentMode == DeploymentMode.Local;
    /// <summary>True in central mode without roots: no local folder is indexed.</summary>
    public bool RootsMissing => AllowedSourceRoots.Count == 0 && DeploymentMode == DeploymentMode.Central;
    /// <summary>Always denied paths (the data directory with its parents and subfolders).</summary>
    public required IReadOnlyList<string> DeniedPaths { get; init; }
    /// <summary>Configured <c>ContextIndex:Git:AllowedRemoteHosts</c> (empty: any host).</summary>
    public required IReadOnlyList<string> AllowedRemoteHosts { get; init; }
    public required IReadOnlyList<SourcePolicyFolderViolation> Violations { get; init; }
    /// <summary>Roots to add so that every folder fixable by configuration is accepted.</summary>
    public required IReadOnlyList<string> SuggestedRoots { get; init; }
    /// <summary>Remote hosts to add so that every rejected remote mirror is accepted.</summary>
    public required IReadOnlyList<string> SuggestedRemoteHosts { get; init; }
    /// <summary>appsettings.json fragment with the complete root (and host) lists; null when nothing needs to be added.</summary>
    public string? AppSettingsSnippet { get; init; }
    /// <summary>Environment-variable form of <see cref="AppSettingsSnippet"/> (one <c>KEY=value</c> per line).</summary>
    public string? EnvironmentSnippet { get; init; }

    /// <summary>Builds the report for the given folders (with their project) under a policy.</summary>
    public static SourcePolicyReport Build(SourcePathPolicy policy, IEnumerable<(Project Project, SourceFolder Folder)> folders,
        IReadOnlyDictionary<Guid, DateTimeOffset>? lastReported = null)
    {
        var violations = new List<SourcePolicyFolderViolation>();
        foreach (var (project, folder) in folders)
        {
            if (policy.CheckFolder(folder) is not { } violation) continue;
            violations.Add(new SourcePolicyFolderViolation
            {
                ProjectId = project.Id, ProjectName = project.Name, FolderId = folder.Id, FolderName = folder.Name,
                Location = folder.GitMode == GitMode.RemoteMirror ? folder.RemoteUrl ?? "" : folder.Path, GitMode = folder.GitMode,
                Reason = violation.Reason, Message = violation.Message, SuggestedEntry = violation.SuggestedEntry, Violation = violation,
                LastReportedAt = lastReported is not null && lastReported.TryGetValue(folder.Id, out var at) ? at : null,
            });
        }
        violations = violations.OrderBy(v => v.ProjectId, StringComparer.Ordinal).ThenBy(v => v.FolderName, StringComparer.Ordinal).ToList();

        var roots = policy.ConfiguredRoots;
        var hosts = policy.Options.AllowedRemoteHosts.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToList();
        var suggestedRoots = MinimalRoots(violations.Where(v => v.Reason != SourcePathViolationReason.RemoteHostNotAllowed)
            .Select(v => v.SuggestedEntry).OfType<string>(), roots);
        var suggestedHosts = violations.Where(v => v.Reason == SourcePathViolationReason.RemoteHostNotAllowed)
            .Select(v => v.SuggestedEntry).OfType<string>()
            .Where(h => !hosts.Contains(h, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var (json, env) = Snippets([.. roots, .. suggestedRoots], suggestedRoots.Count > 0, [.. hosts, .. suggestedHosts], suggestedHosts.Count > 0);
        return new SourcePolicyReport
        {
            DeploymentMode = policy.Options.DeploymentMode, AllowedSourceRoots = roots,
            DeniedPaths = policy.Options.DeniedPaths.Where(d => !string.IsNullOrWhiteSpace(d)).ToList(), AllowedRemoteHosts = hosts,
            Violations = violations, SuggestedRoots = suggestedRoots, SuggestedRemoteHosts = suggestedHosts,
            AppSettingsSnippet = json, EnvironmentSnippet = env,
        };
    }

    /// <summary>
    /// The configuration fragments for the complete lists (arrays in configuration are merged by index, so the complete
    /// list is given): appsettings.json and environment variables (<c>ContextIndex__AllowedSourceRoots__0=…</c>).
    /// </summary>
    public static (string? Json, string? Environment) Snippets(IReadOnlyList<string> roots, bool includeRoots, IReadOnlyList<string> hosts, bool includeHosts)
    {
        if (!includeRoots && !includeHosts) return (null, null);
        var section = new Dictionary<string, object>(StringComparer.Ordinal);
        var env = new StringBuilder();
        if (includeRoots)
        {
            section["AllowedSourceRoots"] = roots;
            for (var i = 0; i < roots.Count; i++) env.Append(SourcePathViolation.RootsEnvironmentPrefix).Append(i).Append('=').Append(roots[i]).Append('\n');
        }
        if (includeHosts)
        {
            section["Git"] = new Dictionary<string, object> { ["AllowedRemoteHosts"] = hosts };
            for (var i = 0; i < hosts.Count; i++) env.Append(SourcePathViolation.HostsEnvironmentPrefix).Append(i).Append('=').Append(hosts[i]).Append('\n');
        }
        var json = JsonSerializer.Serialize(new Dictionary<string, object> { ["ContextIndex"] = section },
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return (json.Replace("\r\n", "\n", StringComparison.Ordinal), env.ToString().TrimEnd('\n'));
    }

    /// <summary>Distinct suggestions that are not already covered by a configured root or by another suggestion.</summary>
    private static List<string> MinimalRoots(IEnumerable<string> candidates, IReadOnlyList<string> existing)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        static string Trim(string p) => p.Length > 3 ? p.TrimEnd('\\', '/') : p;
        bool Under(string path, string root)
        {
            path = Trim(path);
            root = Trim(root);
            return string.Equals(path, root, comparison)
                   || path.StartsWith(root.EndsWith('\\') || root.EndsWith('/') ? root : root + Path.DirectorySeparatorChar, comparison);
        }
        var distinct = candidates.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ToList();
        return distinct
            .Where(c => !existing.Any(e => Under(c, e)))
            .Where(c => !distinct.Any(o => !string.Equals(o, c, comparison) && Under(c, o)))
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
