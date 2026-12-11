// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// Puts the new version in place, or the previous one back, while the server is stopped. Linux and macOS do it in the stopping process
/// itself (a running program's folder can be renamed there; a helper process would be ended by systemd with the service's other
/// processes); Windows keeps the files of a running program locked, so <see cref="WindowsUpdateHelper"/> does the same renames after the
/// process ended. Every step is a rename on the same volume; a failed second step undoes the first.
/// </summary>
public static class InstallationSwitch
{
    /// <summary>Swap: installation → previous, staged → installation. Link: the link points at the staged folder.</summary>
    public static void Apply(string strategy, string root, string staged, string previous, string? link)
    {
        if (!Directory.Exists(staged)) throw new IOException($"The prepared version {staged} is missing.");
        if (strategy == InstallStrategies.Link)
        {
            SwitchLink(link ?? throw new IOException("The installation link is not known."), staged);
            return;
        }
        Directory.Move(root, previous);
        try
        {
            Directory.Move(staged, root);
        }
        catch
        {
            Directory.Move(previous, root);
            throw;
        }
    }

    /// <summary>Swap: installation → failed, previous → installation. Link: the link points at the previous folder again.</summary>
    public static void Rollback(string strategy, string root, string previous, string failed, string? link)
    {
        if (!Directory.Exists(previous)) throw new IOException($"The previous version {previous} is missing; it cannot be put back.");
        if (strategy == InstallStrategies.Link)
        {
            SwitchLink(link ?? throw new IOException("The installation link is not known."), previous);
            return;
        }
        Directory.Move(root, failed);
        try
        {
            Directory.Move(previous, root);
        }
        catch
        {
            Directory.Move(failed, root);
            throw;
        }
    }

    /// <summary>Points the symbolic link <paramref name="link"/> at <paramref name="target"/> (the server is stopped while this runs).</summary>
    public static void SwitchLink(string link, string target)
    {
        var info = new DirectoryInfo(link);
        var old = info.LinkTarget ?? throw new IOException($"{link} is not a symbolic link.");
        info.Delete();
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch
        {
            Directory.CreateSymbolicLink(link, old);
            throw;
        }
    }

    /// <summary>Starts the web host of <paramref name="root"/> with the arguments and working directory of the process that ends (no service manager).</summary>
    public static ProcessStartInfo StartInfo(string root, IReadOnlyList<string> arguments, string? workingDirectory, bool windows)
    {
        var info = new ProcessStartInfo(InstallationLayout.WebExecutable(root, windows)) { UseShellExecute = false };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        info.WorkingDirectory = workingDirectory is { Length: > 0 } && Directory.Exists(workingDirectory) ? workingDirectory : Path.Combine(root, InstallationLayout.WebFolder);
        return info;
    }

    /// <summary>A Windows command line of <paramref name="arguments"/> (the quoting rules of CommandLineToArgvW).</summary>
    public static string WindowsCommandLine(IEnumerable<string> arguments) => string.Join(' ', arguments.Select(QuoteWindows));

    private static string QuoteWindows(string argument)
    {
        if (argument.Length > 0 && argument.All(c => !char.IsWhiteSpace(c) && c != '"')) return argument;
        var text = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            text.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            backslashes = 0;
            text.Append(c);
        }
        text.Append('\\', backslashes * 2).Append('"');
        return text.ToString();
    }
}
