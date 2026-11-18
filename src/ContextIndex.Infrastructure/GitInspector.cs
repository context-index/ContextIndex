using System.Diagnostics;
namespace ContextIndex.Infrastructure;

public sealed record GitSnapshot(string Folder, bool IsRepository, string? Branch,
    string? Commit, int? ModifiedFiles, string? Error);

/// <summary>Read-only Git commands, with argument lists and a strict timeout.</summary>
public static class GitInspector
{
    public static async Task<GitSnapshot> InspectAsync(string folder, CancellationToken ct = default)
    {
        if (!Directory.Exists(folder)) return new GitSnapshot(folder, false, null, null, null, "Folder does not exist");
        try
        {
            var root = await InvokeAsync(folder, ["rev-parse", "--show-toplevel"], ct);
            if (root.ExitCode != 0) return new GitSnapshot(folder, false, null, null, null, "Not a Git repository");
            var branch = await InvokeAsync(folder, ["branch", "--show-current"], ct);
            var commit = await InvokeAsync(folder, ["rev-parse", "HEAD"], ct);
            var changed = await InvokeAsync(folder, ["status", "--porcelain", "--untracked-files=no"], ct);
            return new GitSnapshot(folder, true, branch.Output.Trim(), commit.Output.Trim(),
                changed.ExitCode == 0 ? changed.Output.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length : null,null);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or TimeoutException)
        { return new GitSnapshot(folder, false, null, null, null, ex.Message); }
    }
    private static async Task<(int ExitCode,string Output)> InvokeAsync(string folder, string[] arguments, CancellationToken ct)
    {
        using var process = new Process { StartInfo = new ProcessStartInfo("git") {
            WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true } };
        process.StartInfo.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        foreach (var arg in arguments) process.StartInfo.ArgumentList.Add(arg);
        if (!process.Start()) throw new IOException("Cannot start Git");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await errors;
            var content = await output;
            return (process.ExitCode,content.Length > 16_000 ? content[..16_000] : content);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw new TimeoutException("Git read exceeded 4 seconds");
        }
    }
}
