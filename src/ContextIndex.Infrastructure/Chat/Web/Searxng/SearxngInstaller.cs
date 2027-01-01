// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Chat.Web.Searxng;

/// <summary>The installed instance's record (<see cref="SearxngLocalInstance.MarkerFilePath"/>), read by the CLI's status and the supervisor.</summary>
public sealed record SearxngInstalled(
    [property: JsonPropertyName("commit")] string Commit,
    [property: JsonPropertyName("port")] int Port,
    [property: JsonPropertyName("installedAtUtc")] DateTimeOffset InstalledAtUtc);

/// <summary>Where a step of <see cref="SearxngInstaller.InstallAsync"/> failed, for the CLI and the admin API to report plainly.</summary>
public sealed class SearxngInstallException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Downloads the pinned SearXNG source, creates its virtual environment, installs its requirements and Granian, writes the Windows
/// compatibility shim (<see cref="SearxngLocalInstance.WindowsPosixCompatibilityShim"/>) and the generated <c>settings.yml</c> - the actual
/// work behind <c>contextindex searxng install</c>. Everything here needs network access and runs external processes;
/// <see cref="SearxngLocalInstance"/> carries the pure, tested logic (paths, commands, rendered files).
/// </summary>
public sealed class SearxngInstaller(HttpClient httpClient)
{
    public const string HttpClientName = "searxng-install";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Finds a Python 3 interpreter on PATH: <c>python3</c> (Linux, macOS), then <c>python</c> (also common on Windows venvs), then
    /// Windows's <c>py -3</c> launcher. Null when none answered <c>--version</c> with "Python 3".
    /// </summary>
    public static (string Executable, IReadOnlyList<string> Arguments)? FindSystemPython()
    {
        var candidates = OperatingSystem.IsWindows()
            ? new (string, string[])[] { ("python3", []), ("python", []), ("py", ["-3"]) }
            : [("python3", Array.Empty<string>()), ("python", Array.Empty<string>())];
        foreach (var (executable, prefix) in candidates)
        {
            try
            {
                var start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (var a in prefix) start.ArgumentList.Add(a);
                start.ArgumentList.Add("--version");
                using var process = Process.Start(start);
                if (process is null) continue;
                var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit(5000);
                if (process.ExitCode == 0 && output.Contains("Python 3", StringComparison.Ordinal)) return (executable, prefix);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Not on PATH; try the next candidate.
            }
        }
        return null;
    }

    /// <summary>
    /// Downloads the pinned commit, extracts it, creates the venv, installs the requirements and Granian, writes the Windows shim and
    /// settings.yml, and records the marker file. Safe to run again (replaces an existing installation); the port already recorded is
    /// reused when it is still free.
    /// </summary>
    public async Task<SearxngInstalled> InstallAsync(string dataDirectory, string instanceName, CancellationToken cancellationToken)
    {
        var install = SearxngLocalInstance.InstallDirectory(dataDirectory);
        (string Executable, IReadOnlyList<string> Arguments) python;
        if (FindSystemPython() is { } systemPython)
        {
            python = systemPython;
        }
        else
        {
            Directory.CreateDirectory(install);
            await DownloadBundledPythonAsync(dataDirectory, cancellationToken);
            python = (SearxngLocalInstance.BundledPythonExecutable(dataDirectory), []);
        }
        var source = SearxngLocalInstance.SourceDirectory(dataDirectory);
        var venv = SearxngLocalInstance.VenvDirectory(dataDirectory);
        Directory.CreateDirectory(install);
        if (Directory.Exists(source)) Directory.Delete(source, recursive: true);
        if (Directory.Exists(venv)) Directory.Delete(venv, recursive: true);

        await DownloadAndExtractAsync(SearxngLocalInstance.PinnedCommit, source, cancellationToken);

        var pythonCommand = new List<string> { python.Executable };
        pythonCommand.AddRange(python.Arguments);
        var steps = SearxngLocalInstance.BootstrapCommands(string.Join(' ', pythonCommand), dataDirectory);
        for (var i = 0; i < steps.Count; i++)
        {
            // Step 0 (venv creation) uses the resolved python command, which may be several tokens ("py" "-3"); later steps call the
            // venv's own interpreter directly and need no such substitution.
            var arguments = i == 0 ? [.. pythonCommand, .. steps[i].Skip(1)] : steps[i];
            await RunCheckedAsync(arguments, workingDirectory: Directory.Exists(source) ? source : install, cancellationToken);
            // The compatibility shim must exist before pip (and anything it runs) could import searx; writing it right after venv
            // creation, while site-packages is otherwise still empty, is the simplest point that is still early enough.
            if (i == 0 && OperatingSystem.IsWindows())
            {
                var sitePackages = SearxngLocalInstance.WindowsSitePackagesDirectory(dataDirectory);
                Directory.CreateDirectory(sitePackages);
                await File.WriteAllTextAsync(Path.Combine(sitePackages, "sitecustomize.py"), SearxngLocalInstance.WindowsPosixCompatibilityShim(), cancellationToken);
            }
        }

        var port = SearxngLocalInstance.PickPort(PreferredPort(dataDirectory), IsPortFree);
        var secretKey = SearxngLocalInstance.GenerateSecretKey(RandomNumberGenerator.GetBytes);
        await File.WriteAllTextAsync(SearxngLocalInstance.SettingsFilePath(dataDirectory), SearxngLocalInstance.RenderSettingsYaml(secretKey, instanceName), cancellationToken);
        var installed = new SearxngInstalled(SearxngLocalInstance.PinnedCommit, port, DateTimeOffset.UtcNow);
        await File.WriteAllTextAsync(SearxngLocalInstance.MarkerFilePath(dataDirectory), JsonSerializer.Serialize(installed, Json), cancellationToken);
        return installed;
    }

    /// <summary>The installed instance, or null when <c>contextindex searxng install</c> was never run (successfully) for this data directory.</summary>
    public static SearxngInstalled? GetStatus(string dataDirectory)
    {
        var path = SearxngLocalInstance.MarkerFilePath(dataDirectory);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<SearxngInstalled>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Removes the installed instance (source, virtual environment, settings and marker); does nothing when none exists.</summary>
    public static void Uninstall(string dataDirectory)
    {
        var install = SearxngLocalInstance.InstallDirectory(dataDirectory);
        if (Directory.Exists(install)) Directory.Delete(install, recursive: true);
    }

    private int PreferredPort(string dataDirectory) => GetStatus(dataDirectory)?.Port ?? SearxngLocalInstance.DefaultPort;

    private static bool IsPortFree(int port)
    {
        try
        {
            using var listener = new TcpListener(System.Net.IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private async Task DownloadAndExtractAsync(string commit, string targetSourceDirectory, CancellationToken cancellationToken) =>
        await DownloadAndExtractTarGzAsync(SearxngLocalInstance.SourceArchiveUrl(commit), SearxngLocalInstance.ArchiveRootFolder(commit),
            targetSourceDirectory, "SearXNG", cancellationToken);

    /// <summary>Used only when no Python 3 interpreter is found on PATH (<see cref="FindSystemPython"/>): downloads and extracts the
    /// matching python-build-standalone "install_only" build so the install needs nothing preinstalled.</summary>
    private async Task DownloadBundledPythonAsync(string dataDirectory, CancellationToken cancellationToken)
    {
        var asset = SearxngLocalInstance.BundledPythonAsset() ?? throw new SearxngInstallException(
            "No Python 3 interpreter was found on PATH, and no bundled Python build is available for this operating system or processor " +
            "architecture. Install Python 3.11 or later and run this again.");
        var target = SearxngLocalInstance.BundledPythonDirectory(dataDirectory);
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        await DownloadAndExtractTarGzAsync(asset.Url, "python", target, "the bundled Python runtime", cancellationToken);
    }

    /// <summary>Downloads a .tar.gz, extracts it to a temporary folder, and moves its single expected top-level folder into place.</summary>
    private async Task DownloadAndExtractTarGzAsync(Uri url, string expectedRootFolder, string targetDirectory, string what, CancellationToken cancellationToken)
    {
        var temp = targetDirectory + ".extract-tmp";
        if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        Directory.CreateDirectory(temp);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new SearxngInstallException($"Downloading {what} ({url}) failed: HTTP {(int)response.StatusCode}.");
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var gzip = new GZipStream(body, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(gzip, temp, overwriteFiles: true, cancellationToken);
            var extractedRoot = Path.Combine(temp, expectedRootFolder);
            if (!Directory.Exists(extractedRoot))
                throw new SearxngInstallException($"The downloaded archive of {what} has no '{expectedRootFolder}' folder; its layout may have changed.");
            Directory.Move(extractedRoot, targetDirectory);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException)
        {
            throw new SearxngInstallException($"Downloading or extracting {what} failed: {ex.Message}", ex);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    private static async Task RunCheckedAsync(IReadOnlyList<string> command, string workingDirectory, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(command[0])
        {
            WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var argument in command.Skip(1)) start.ArgumentList.Add(argument);
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new SearxngInstallException($"'{command[0]}' could not be started.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new SearxngInstallException($"'{command[0]}' could not be started: {ex.Message}", ex);
        }
        using (process)
        {
            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode != 0)
                throw new SearxngInstallException($"'{string.Join(' ', command)}' failed (exit code {process.ExitCode}): {(output + error).Trim()}");
        }
    }
}
