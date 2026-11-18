using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;

namespace ContextIndex.Modules.Projects;

/// <summary>
/// Enforces the <see cref="SystemSettings.WorktreeMixing"/> policy: with <see cref="WorktreeMixingPolicy.Block"/> (the
/// effective default in Central mode) a project whose enabled working-tree folders are different worktrees or branches of
/// the same Git repository cannot be saved, and an existing one (configured before the policy applied) is not indexed.
/// </summary>
public sealed class WorktreeMixingGuard(ISettingsStore settings, IGitInspector? git = null, SourcePathPolicy? pathPolicy = null)
{
    private readonly DeploymentMode mode = (pathPolicy ?? SourcePathPolicy.Unrestricted).Options.DeploymentMode;

    /// <summary>Automatic resolves to Block in Central mode and Warn in Local mode.</summary>
    public static WorktreeMixingPolicy Effective(WorktreeMixingPolicy configured, DeploymentMode mode) => configured switch
    {
        WorktreeMixingPolicy.Automatic => mode == DeploymentMode.Central ? WorktreeMixingPolicy.Block : WorktreeMixingPolicy.Warn,
        _ => configured,
    };

    public async Task<WorktreeMixingPolicy> GetEffectivePolicyAsync(CancellationToken cancellationToken) =>
        Effective((await settings.GetAsync(cancellationToken)).WorktreeMixing, mode);

    /// <summary>Mixing among the enabled Auto/WorkingTree folders (Ref and remote folders are committed snapshots, not worktrees).</summary>
    public async Task<IReadOnlyList<WorktreeMixingWarning>> DetectAsync(IEnumerable<SourceFolder> folders, CancellationToken cancellationToken)
    {
        if (git is null || !git.IsGitAvailable) return [];
        var revisions = new List<(string Folder, SourceRevision Revision)>();
        foreach (var folder in folders.Where(f => f.Enabled && f.GitMode is GitMode.Auto or GitMode.WorkingTree && !string.IsNullOrWhiteSpace(f.Path)))
            revisions.Add((folder.Name, await git.ProbeAsync(folder.Path, cancellationToken)));
        return WorktreeMixing.Detect(revisions);
    }

    /// <summary>The mixing that blocks <paramref name="folders"/> under the effective policy (empty when allowed).</summary>
    public async Task<IReadOnlyList<WorktreeMixingWarning>> FindBlockingAsync(IEnumerable<SourceFolder> folders, CancellationToken cancellationToken) =>
        await GetEffectivePolicyAsync(cancellationToken) == WorktreeMixingPolicy.Block ? await DetectAsync(folders, cancellationToken) : [];

    /// <summary>Rejects saving a project configuration that mixes worktrees/branches while the policy blocks it.</summary>
    public async Task EnsureAllowedAsync(IEnumerable<SourceFolder> folders, CancellationToken cancellationToken)
    {
        var list = folders.ToList();
        var blocking = await FindBlockingAsync(list, cancellationToken);
        if (blocking.Count == 0) return;
        var order = list.Select((f, i) => (f.Name, i)).GroupBy(x => x.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
        var errors = new Dictionary<string, string[]>();
        foreach (var warning in blocking)
        {
            // Folders in configuration order; the error is attached to every folder involved (key "Worktree": not a single field).
            var mixing = warning with { Folders = warning.Folders.OrderBy(f => order.GetValueOrDefault(f, int.MaxValue)).ToList() };
            foreach (var folder in mixing.Folders)
                errors[$"Folders[{folder}].Worktree"] = [BlockedMessage(mixing)];
        }
        throw new ValidationException(errors);
    }

    /// <summary>An actionable explanation of why the configuration is rejected and how to fix it.</summary>
    public static string BlockedMessage(WorktreeMixingWarning mixing) =>
        $"Folders {string.Join(", ", mixing.Folders.Select(f => $"'{f}'"))} are different worktrees or branches " +
        $"({string.Join(", ", mixing.Branches)}) of the same Git repository, and this server blocks mixing them in one project " +
        "(setting 'Worktree mixing'). Put each worktree/branch into its own project, index the other branch as a committed snapshot " +
        "(Git mode 'Ref' with the branch name), or disable one of the folders.";
}
