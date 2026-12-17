// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Modules.Projects;

/// <summary>Why <see cref="SourcePathPolicy"/> rejects a source folder location or remote.</summary>
public enum SourcePathViolationReason
{
    /// <summary>No path was entered.</summary>
    Required,
    /// <summary>The path contains characters that are never valid (e.g. NUL).</summary>
    InvalidCharacters,
    /// <summary>Device namespace paths (<c>\\?\</c>, <c>\\.\</c>, <c>\??\</c>).</summary>
    DevicePath,
    /// <summary>The path is relative.</summary>
    Relative,
    /// <summary>A symbolic link or junction in the path cannot be resolved.</summary>
    Unresolvable,
    /// <summary>A network (UNC) path that is not under an explicitly allowed UNC root.</summary>
    UncNotAllowed,
    /// <summary>The path is the data directory, one of its parents or one of its subfolders.</summary>
    DataDirectory,
    /// <summary>Allowed roots are configured and the path is not inside one of them.</summary>
    OutsideAllowedRoots,
    /// <summary>The path lies inside an allowed root but is a link whose target is outside every root.</summary>
    LinkOutsideAllowedRoots,
    /// <summary>Central deployment without any allowed root.</summary>
    NoRootsConfigured,
    /// <summary>Local deployment without roots: only local fixed drives are accepted.</summary>
    NotLocalFixedDrive,
    /// <summary>The folder does not exist or is not accessible (live validation only; not a policy violation).</summary>
    DoesNotExist,
    /// <summary>The remote URL is not an https/ssh URL without credentials.</summary>
    RemoteNotSupported,
    /// <summary>The remote host is not in <c>ContextIndex:Git:AllowedRemoteHosts</c>.</summary>
    RemoteHostNotAllowed,
    /// <summary>The path overlaps another protected location of the installation (program directory, database, backups, certificates).</summary>
    InstallationDirectory,
    /// <summary>
    /// A Windows path on a Linux or macOS server (ContextIndex in Docker) that is not inside a folder of the host mounted into the container.
    /// </summary>
    HostFolderNotShared,
}

/// <summary>
/// A rejected source location with everything needed for an actionable message: the effective allowed roots, the
/// resolved link target, the denied data directory and a suggested configuration entry. <see cref="Message"/> is the
/// English text used by the API, validation errors and the UI (the web UI renders the same text from its resources,
/// localized); <see cref="Summary"/> omits server paths and is used for indexing diagnostics, which project readers see.
/// </summary>
public sealed record SourcePathViolation
{
    public const string RootsConfigKey = "ContextIndex:AllowedSourceRoots";
    public const string RootsEnvironmentPrefix = "ContextIndex__AllowedSourceRoots__";
    public const string HostsConfigKey = "ContextIndex:Git:AllowedRemoteHosts";
    public const string HostsEnvironmentPrefix = "ContextIndex__Git__AllowedRemoteHosts__";

    public required SourcePathViolationReason Reason { get; init; }
    /// <summary>The path or remote URL as entered.</summary>
    public string Path { get; init; } = "";
    /// <summary>The location after resolving links (link violations) or the remote host (remote violations).</summary>
    public string? ResolvedPath { get; init; }
    /// <summary>The configured allowed roots (or remote hosts for <see cref="SourcePathViolationReason.RemoteHostNotAllowed"/>).</summary>
    public IReadOnlyList<string> AllowedRoots { get; init; } = [];
    /// <summary>The denied path (data directory) the location overlaps.</summary>
    public string? DeniedPath { get; init; }
    /// <summary>
    /// The value an administrator can add to <see cref="RootsConfigKey"/> (or <see cref="HostsConfigKey"/>) to accept the
    /// location; null when configuration cannot fix the violation (data directory, device or relative path, ...).
    /// </summary>
    public string? SuggestedEntry { get; init; }

    /// <summary>True when adding <see cref="SuggestedEntry"/> to the configuration resolves the violation.</summary>
    public bool FixableByConfiguration => SuggestedEntry is not null;

    /// <summary>Index of the next array entry (environment-variable form <c>…__{n}</c>).</summary>
    public int NextIndex => AllowedRoots.Count;

    /// <summary>The configured roots (or hosts) for display, "none" when empty.</summary>
    public string RootList => AllowedRoots.Count == 0 ? "none" : string.Join("; ", AllowedRoots);

    /// <summary>Environment-variable line that accepts the location, e.g. <c>ContextIndex__AllowedSourceRoots__0=C:\docs</c>.</summary>
    public string? SuggestedEnvironmentVariable => SuggestedEntry is null ? null
        : (Reason == SourcePathViolationReason.RemoteHostNotAllowed ? HostsEnvironmentPrefix : RootsEnvironmentPrefix) + NextIndex + "=" + SuggestedEntry;

    /// <summary>Precise, actionable English message (shown to administrators and returned by the API).</summary>
    public string Message => Reason switch
    {
        SourcePathViolationReason.Required => "An absolute folder path is required.",
        SourcePathViolationReason.InvalidCharacters => "The path contains invalid characters.",
        SourcePathViolationReason.DevicePath =>
            @"Device paths (\\?\…, \\.\…) are not accepted. Enter the folder as a drive path (C:\…) or, if allowed, as a UNC path (\\server\share\…).",
        SourcePathViolationReason.Relative => "The path must be absolute (as seen by the server).",
        SourcePathViolationReason.Unresolvable =>
            "The path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. Fix the link or register its target folder directly.",
        SourcePathViolationReason.UncNotAllowed =>
            $"Network (UNC) paths are only accepted under an explicitly allowed UNC root. Allowed roots: {RootList}. To allow this share, an administrator adds it to {RootsConfigKey}, e.g. {SuggestedEnvironmentVariable}, and restarts the server.",
        SourcePathViolationReason.DataDirectory =>
            $"The folder overlaps the ContextIndex data directory ({DeniedPath}), which holds the keys, the database and the Git mirrors. The data directory, its parent folders and its subfolders are never indexed; choose a folder outside it.",
        SourcePathViolationReason.InstallationDirectory =>
            $"The folder overlaps a protected location of the ContextIndex installation ({DeniedPath}: the program, its database, backups or certificates), which is never indexed; choose a folder outside it.",
        SourcePathViolationReason.OutsideAllowedRoots =>
            $"{SourcePathPolicy.NotAllowedMessage} Allowed roots: {RootList}. To allow it, an administrator adds a root to {RootsConfigKey}, e.g. {SuggestedEnvironmentVariable}, and restarts the server.",
        SourcePathViolationReason.LinkOutsideAllowedRoots =>
            $"The folder is a symbolic link or junction that resolves to {ResolvedPath}, which is outside the allowed source roots ({RootList}). Register a folder inside a root, or have an administrator add the link target to {RootsConfigKey}, e.g. {SuggestedEnvironmentVariable}, and restart the server.",
        SourcePathViolationReason.NoRootsConfigured =>
            $"Central deployments index only folders under {RootsConfigKey}, and no roots are configured. An administrator must add one, e.g. {SuggestedEnvironmentVariable}, and restart the server.",
        SourcePathViolationReason.NotLocalFixedDrive =>
            $"Without configured source roots only folders on local fixed drives are accepted; this folder is on a network, optical or unknown drive. To allow it, an administrator adds it to {RootsConfigKey}, e.g. {SuggestedEnvironmentVariable}, and restarts the server.",
        SourcePathViolationReason.DoesNotExist => "The folder does not exist or is not accessible to the server.",
        SourcePathViolationReason.HostFolderNotShared =>
            $"{Path} is a folder of your computer that ContextIndex in Docker cannot see. Run the start file (start-contextindex) again and add this folder or a folder above it, or mount it in your Compose file; then choose it again.",
        SourcePathViolationReason.RemoteNotSupported =>
            "A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.",
        SourcePathViolationReason.RemoteHostNotAllowed =>
            $"The remote host {ResolvedPath} is not in the list of allowed remote hosts of this server ({RootList}). To allow it, an administrator adds it to {HostsConfigKey}, e.g. {SuggestedEnvironmentVariable}, and restarts the server.",
        _ => SourcePathPolicy.NotAllowedMessage,
    };

    /// <summary>Short English message without server paths or roots (indexing diagnostics are visible to project readers).</summary>
    public string Summary => Reason switch
    {
        SourcePathViolationReason.DataDirectory => "the folder overlaps the ContextIndex data directory, which is never indexed.",
        SourcePathViolationReason.InstallationDirectory => "the folder overlaps a protected location of the ContextIndex installation, which is never indexed.",
        SourcePathViolationReason.NoRootsConfigured => $"central deployments index only folders under {RootsConfigKey}, and no roots are configured.",
        SourcePathViolationReason.OutsideAllowedRoots => $"the folder is not inside an allowed source root ({RootsConfigKey}).",
        SourcePathViolationReason.LinkOutsideAllowedRoots => $"the folder is a link whose target is outside the allowed source roots ({RootsConfigKey}).",
        SourcePathViolationReason.UncNotAllowed => $"network (UNC) paths are only accepted under an explicitly allowed UNC root ({RootsConfigKey}).",
        SourcePathViolationReason.NotLocalFixedDrive => $"the folder is not on a local fixed drive and no source roots ({RootsConfigKey}) are configured.",
        SourcePathViolationReason.RemoteHostNotAllowed => $"the remote host is not allowed ({HostsConfigKey}).",
        SourcePathViolationReason.HostFolderNotShared => "the folder of the Docker host is not mounted into the container.",
        _ => char.ToLowerInvariant(Message[0]) + Message[1..],
    } + (FixableByConfiguration ? " An administrator can see the affected folders and the configuration to add under Administration → Diagnostics." : "");
}
