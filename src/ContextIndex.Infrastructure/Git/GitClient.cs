// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Git;

public sealed record GitResult(int ExitCode, byte[] Output, string Error)
{
    public bool Success => ExitCode == 0;
    public string Text => Encoding.UTF8.GetString(Output);
}

/// <summary>
/// Runs the Git CLI with argument arrays (no shell), timeouts, no terminal prompts and hardened configuration:
/// fsmonitor hooks are disabled so that indexing an untrusted repository never executes repository-provided commands.
/// Only read operations are used on indexed repositories; writes happen only in ContextIndex's own mirror directory.
/// </summary>
public sealed class GitClient(ILogger<GitClient> logger, Configuration.GitOptions? options = null)
{
    /// <summary>Default SSH command for remote mirrors: batch mode, no SSH agent of the service account.</summary>
    public const string DefaultSshCommand = "ssh -o BatchMode=yes -o IdentityAgent=none";

    /// <summary>
    /// Configuration for operations that contact a remote (clone/fetch of mirrors): no credential helpers, only the https
    /// and ssh transports (no file://, git://, ext::), no HTTP redirects to other hosts.
    /// </summary>
    internal static readonly string[] RemoteHardening =
    [
        "credential.helper=", "protocol.allow=never", "protocol.https.allow=always", "protocol.ssh.allow=always", "http.followRedirects=false",
    ];

    private readonly Lazy<bool> available = new(() => Probe(logger));

    /// <summary>Opt-in via CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true (e.g. container deployments with foreign-owned mounts).</summary>
    internal static readonly bool TrustAllRepositories =
        string.Equals(Environment.GetEnvironmentVariable("CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES"), "true", StringComparison.OrdinalIgnoreCase);

    public bool IsAvailable => available.Value;

    public Task<GitResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunCoreAsync(["-C", workingDirectory], workingDirectory, arguments, timeout, cancellationToken);

    public Task<GitResult> RunBareAsync(string gitDirectory, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunCoreAsync(["--git-dir", gitDirectory], gitDirectory, arguments, timeout, cancellationToken);

    /// <summary>Runs Git without a repository context (e.g. clone into the private mirror directory).</summary>
    public Task<GitResult> RunGlobalAsync(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunCoreAsync([], null, arguments, timeout, cancellationToken);

    /// <summary>Clone of a remote mirror with <see cref="RemoteHardening"/>.</summary>
    public Task<GitResult> RunRemoteCloneAsync(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunCoreAsync([], null, arguments, timeout, cancellationToken, remote: true);

    /// <summary>Fetch in a private bare mirror with <see cref="RemoteHardening"/>.</summary>
    public Task<GitResult> RunRemoteBareAsync(string gitDirectory, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunCoreAsync(["--git-dir", gitDirectory], gitDirectory, arguments, timeout, cancellationToken, remote: true);

    private async Task<GitResult> RunCoreAsync(IReadOnlyList<string> location, string? safeDirectory, IReadOnlyList<string> arguments,
        TimeSpan timeout, CancellationToken cancellationToken, bool remote = false)
    {
        using var process = new Process { StartInfo = CreateStartInfo(location, safeDirectory, arguments, remote, options?.SshCommand) };
        try
        {
            if (!process.Start()) throw new IOException("Git could not be started.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new IOException("Git is not installed or not on PATH.", ex);
        }
        process.StandardInput.Close();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            using var output = new MemoryStream();
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(output, cts.Token);
            var stderr = process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token);
            await stdout;
            var error = await stderr;
            return new GitResult(process.ExitCode, output.ToArray(), error.Length > 4000 ? error[..4000] : error);
        }
        catch (OperationCanceledException)
        {
            TryKill(process, entireTree: remote);
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException($"git {string.Join(' ', arguments.Take(3))} exceeded {timeout.TotalSeconds:0} s.");
        }
    }

    internal static ProcessStartInfo CreateStartInfo(IReadOnlyList<string> location, string? safeDirectory, IReadOnlyList<string> arguments,
        bool remote = false, string? sshCommand = null)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = null,
        };
        foreach (var hardening in new[] { "core.fsmonitor=false", "core.untrackedCache=false", "protocol.ext.allow=never", "core.quotePath=false" })
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(hardening);
        }
        if (remote)
        {
            foreach (var hardening in RemoteHardening)
            {
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add(hardening);
            }
            start.Environment["GIT_SSH_COMMAND"] = string.IsNullOrWhiteSpace(sshCommand) ? DefaultSshCommand : sshCommand;
            start.Environment.Remove("GIT_SSH");
            start.Environment.Remove("SSH_AUTH_SOCK");
            start.Environment["GIT_ASKPASS"] = "";
            start.Environment["SSH_ASKPASS"] = "";
        }
        // Git refuses repositories owned by another OS user ("dubious ownership"). That protection is kept by default.
        // Deployments that index read-only mounts owned by another user (Docker) can opt in explicitly.
        if (safeDirectory is not null && TrustAllRepositories)
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("safe.directory=*");
        }
        foreach (var l in location) start.ArgumentList.Add(l);
        foreach (var a in arguments) start.ArgumentList.Add(a);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        // Ignore system-wide configuration and attributes (filters/textconv defined there are never used).
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        start.Environment["LC_ALL"] = "C";
        return start;
    }

    /// <summary>
    /// Stops a cancelled or timed-out Git process. Local commands (status, ls-files, cat-file, rev-parse) start no children: only
    /// remote operations (credential helpers, ssh, http) kill the process tree, because a tree kill walks every process of the
    /// system and throws and catches "access denied" for each protected one (hundreds of first-chance exceptions per call,
    /// each one slow under a debugger) whenever a page with Git information is left early.
    /// </summary>
    private static void TryKill(Process process, bool entireTree)
    {
        try { if (!process.HasExited) process.Kill(entireTree); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private static bool Probe(ILogger logger)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
            if (process is null) return false;
            var version = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            var ok = process.HasExited && process.ExitCode == 0;
            if (ok) logger.LogInformation("Using {GitVersion}", version.Trim());
            return ok;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            logger.LogWarning("Git is not available; Git-aware indexing falls back to file-system enumeration.");
            return false;
        }
    }

    /// <summary>Splits NUL-separated Git output.</summary>
    public static IEnumerable<string> SplitNul(byte[] output) =>
        Encoding.UTF8.GetString(output).Split('\0', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>Persistent <c>git cat-file --batch</c> process for fast blob reads.</summary>
public sealed class GitBlobReader : IDisposable
{
    private readonly Process process;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Stream input;
    private readonly Stream output;
    private bool disposed;

    public GitBlobReader(IReadOnlyList<string> location, string safeDirectory)
    {
        process = new Process { StartInfo = GitClient.CreateStartInfo(location, safeDirectory, ["cat-file", "--batch"]) };
        if (!process.Start()) throw new IOException("git cat-file could not be started.");
        input = process.StandardInput.BaseStream;
        output = process.StandardOutput.BaseStream;
        _ = process.StandardError.ReadToEndAsync();
        LastUsed = DateTimeOffset.UtcNow;
    }

    public DateTimeOffset LastUsed { get; private set; }

    public async Task<byte[]> ReadBlobAsync(string objectId, CancellationToken cancellationToken)
    {
        if (objectId.Length is < 4 or > 64 || !objectId.All(Uri.IsHexDigit)) throw new ArgumentException("Invalid object id.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            LastUsed = DateTimeOffset.UtcNow;
            var request = Encoding.ASCII.GetBytes(objectId + "\n");
            await input.WriteAsync(request, cancellationToken);
            await input.FlushAsync(cancellationToken);
            var header = await ReadLineAsync(cancellationToken);
            var parts = header.Split(' ');
            if (parts.Length < 3 || parts[1] != "blob" || !long.TryParse(parts[2], out var size))
                throw new IOException($"Unexpected cat-file response: {header}");
            if (size > 200 * 1024 * 1024) throw new IOException("Blob too large.");
            var buffer = new byte[size];
            await output.ReadExactlyAsync(buffer, cancellationToken);
            var newline = new byte[1];
            await output.ReadExactlyAsync(newline, cancellationToken);
            return buffer;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string> ReadLineAsync(CancellationToken cancellationToken)
    {
        var bytes = new List<byte>(64);
        var one = new byte[1];
        while (true)
        {
            var read = await output.ReadAsync(one, cancellationToken);
            if (read == 0) throw new IOException("git cat-file terminated unexpectedly.");
            if (one[0] == (byte)'\n') break;
            bytes.Add(one[0]);
            if (bytes.Count > 512) throw new IOException("Malformed cat-file header.");
        }
        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { input.Dispose(); } catch (IOException) { }
        try { if (!process.WaitForExit(2000)) process.Kill(true); } catch (InvalidOperationException) { }
        process.Dispose();
        gate.Dispose();
    }
}

/// <summary>
/// The content of one Git blob as a stream (<c>git cat-file blob</c> in its own process): large files of a Git ref are read in pieces instead of
/// through the batch reader, which holds a blob in memory. Disposing the stream ends the process.
/// </summary>
public sealed class GitBlobStream : Stream
{
    private readonly Process process;
    private readonly Stream output;
    private bool disposed;

    private GitBlobStream(Process process)
    {
        this.process = process;
        output = process.StandardOutput.BaseStream;
    }

    public static GitBlobStream Open(IReadOnlyList<string> location, string safeDirectory, string objectId)
    {
        if (objectId.Length is < 4 or > 64 || !objectId.All(Uri.IsHexDigit)) throw new ArgumentException("Invalid object id.");
        var process = new Process { StartInfo = GitClient.CreateStartInfo(location, safeDirectory, ["cat-file", "blob", objectId]) };
        if (!process.Start()) throw new IOException("git cat-file could not be started.");
        process.StandardInput.Close();
        _ = process.StandardError.ReadToEndAsync();
        return new GitBlobStream(process);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => output.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => output.Read(buffer);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => output.ReadAsync(buffer, cancellationToken);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => output.ReadAsync(buffer, offset, count, cancellationToken);
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            try { output.Dispose(); } catch (IOException) { }
            try { if (!process.WaitForExit(2000)) process.Kill(true); } catch (InvalidOperationException) { }
            process.Dispose();
        }
        base.Dispose(disposing);
    }
}
