// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// Windows: the files of a running program are locked, so the switch to the new version (and a rollback) is done by a small PowerShell
/// script after the server process ended. The script is written into the update folder of the data directory (not into either program
/// folder), runs as the server's own account with Windows PowerShell 5.1 (present on every supported Windows), only renames the two folders
/// and starts the program again when no service manager does. It reports through two files: <c>ready</c> as soon as it runs (the server
/// stops only after that) and <c>result</c> (<c>swapped</c>, <c>rolled-back</c> or <c>failed: …</c>), read by the version that starts next.
/// <c>-ExecutionPolicy Bypass</c> applies to this one script (the execution policy is not a security boundary; a group policy that
/// forbids scripts makes the helper fail to start, and the update is refused before anything is stopped).
/// </summary>
public static class WindowsUpdateHelper
{
    public const string ScriptName = "apply-update.ps1";
    public const string ParametersName = "apply-update.json";
    public const string ReadyName = "helper.ready";
    public const string ResultName = "helper.result";
    public const string LogName = "helper.log";
    public const string ModeApply = "Apply";
    public const string ModeRollback = "Rollback";
    public static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(45);

    public static string PowerShellPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    public sealed record Parameters
    {
        public string Root { get; init; } = "";
        public string Staged { get; init; } = "";
        public string Previous { get; init; } = "";
        public string Failed { get; init; } = "";
        /// <summary>The program to start after the switch (no service manager), or "" (the service manager starts it).</summary>
        public string Start { get; init; } = "";
        /// <summary>Its command line (Windows quoting), or "".</summary>
        public string Arguments { get; init; } = "";
        public string WorkingDirectory { get; init; } = "";
        /// <summary>A Windows service to start when its recovery actions did not (best effort; usually not permitted for the service account).</summary>
        public string ServiceName { get; init; } = "";
        public string Ready { get; init; } = "";
        public string Result { get; init; } = "";
        public string Log { get; init; } = "";
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>Writes the script and its parameters into <paramref name="directory"/>; returns their paths.</summary>
    public static (string Script, string ParametersFile) Write(string directory, Parameters parameters, string writtenBy)
    {
        Directory.CreateDirectory(directory);
        var script = Path.Combine(directory, ScriptName);
        var file = Path.Combine(directory, ParametersName);
        File.WriteAllText(script, Script(writtenBy), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.WriteAllText(file, JsonSerializer.Serialize(parameters, Json));
        return (script, file);
    }

    public static ProcessStartInfo StartInfo(string script, string parametersFile, string mode, int waitPid)
    {
        var info = new ProcessStartInfo(PowerShellPath) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-Mode", mode, "-WaitPid",
                     waitPid.ToString(System.Globalization.CultureInfo.InvariantCulture), "-ParamsFile", parametersFile })
            info.ArgumentList.Add(argument);
        return info;
    }

    /// <summary>Starts the helper and waits until it reports that it runs. Throws (and ends the helper) when it does not.</summary>
    public static async Task StartAsync(IUpdateProcessRunner runner, string script, string parametersFile, Parameters parameters, string mode, int waitPid,
        CancellationToken cancellationToken)
    {
        if (File.Exists(parameters.Ready)) File.Delete(parameters.Ready);
        if (File.Exists(parameters.Result)) File.Delete(parameters.Result);
        var pid = runner.Start(StartInfo(script, parametersFile, mode, waitPid));
        var deadline = DateTimeOffset.UtcNow + ReadyTimeout;
        while (!File.Exists(parameters.Ready))
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                try
                {
                    using var helper = Process.GetProcessById(pid);
                    helper.Kill();
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Ended already.
                }
                throw new IOException("The update helper (Windows PowerShell) did not start within " + ReadyTimeout.TotalSeconds +
                                      " seconds; a policy may forbid PowerShell scripts. Nothing was changed; install the update by hand.");
            }
            await Task.Delay(200, cancellationToken);
        }
    }

    /// <summary>The helper's result (<c>swapped</c>, <c>rolled-back</c>, <c>failed: …</c>), or null.</summary>
    public static string? ReadResult(string directory)
    {
        try
        {
            var path = Path.Combine(directory, ResultName);
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The script (Windows PowerShell 5.1, constrained-language compatible: cmdlets only).</summary>
    public static string Script(string writtenBy) => $$"""
        # ContextIndex update helper, written by ContextIndex {{writtenBy}} (docs-site/docs/administration/updates.mdx, "Installing an update").
        # Windows keeps the files of a running program locked: this script waits until the server process ended, then renames two folders
        # (Apply: installation -> previous, new -> installation; Rollback: installation -> failed, previous -> installation) and starts the
        # program again when no service manager does. It runs as the server's account and changes nothing else.
        param(
            [Parameter(Mandatory = $true)][ValidateSet('Apply', 'Rollback')][string]$Mode,
            [Parameter(Mandatory = $true)][int]$WaitPid,
            [Parameter(Mandatory = $true)][string]$ParamsFile
        )
        $ErrorActionPreference = 'Stop'
        $p = Get-Content -LiteralPath $ParamsFile -Raw | ConvertFrom-Json
        function Write-Log([string]$text) { Add-Content -LiteralPath $p.log -Encoding UTF8 -Value ((Get-Date).ToUniversalTime().ToString('o') + ' ' + $Mode + ' ' + $text) }
        function Write-Result([string]$text) { Set-Content -LiteralPath $p.result -Encoding UTF8 -Value $text; Write-Log $text }
        function Move-Folder([string]$from, [string]$to) {
            $last = ''
            for ($i = 0; $i -lt 40; $i++) {
                try { Move-Item -LiteralPath $from -Destination $to -ErrorAction Stop; return }
                catch { $last = $_.Exception.Message; Start-Sleep -Milliseconds 250 }
            }
            throw ("Could not move '" + $from + "' to '" + $to + "': " + $last)
        }
        Set-Content -LiteralPath $p.ready -Encoding UTF8 -Value $Mode
        Write-Log ('waiting for process ' + $WaitPid)
        $deadline = (Get-Date).AddMinutes(10)
        while (Get-Process -Id $WaitPid -ErrorAction SilentlyContinue) {
            if ((Get-Date) -gt $deadline) { Write-Result ('failed: the server process ' + $WaitPid + ' did not end within 10 minutes; nothing was changed'); exit 1 }
            Start-Sleep -Milliseconds 200
        }
        try {
            if ($Mode -eq 'Apply') {
                Move-Folder $p.root $p.previous
                try { Move-Folder $p.staged $p.root } catch { Move-Folder $p.previous $p.root; throw }
                Write-Result 'swapped'
            } else {
                Move-Folder $p.root $p.failed
                try { Move-Folder $p.previous $p.root } catch { Move-Folder $p.failed $p.root; throw }
                Write-Result 'rolled-back'
            }
        } catch {
            Write-Result ('failed: ' + $_.Exception.Message)
        }
        if ($p.start) {
            if ($p.arguments) { Start-Process -FilePath $p.start -ArgumentList $p.arguments -WorkingDirectory $p.workingDirectory }
            else { Start-Process -FilePath $p.start -WorkingDirectory $p.workingDirectory }
            Write-Log ('started ' + $p.start)
        } elseif ($p.serviceName) {
            Start-Sleep -Seconds 8
            try {
                if ((Get-Service -Name $p.serviceName).Status -eq 'Stopped') { Start-Service -Name $p.serviceName -ErrorAction Stop; Write-Log 'service started' }
            } catch { Write-Log ('the service was not started by the helper (its recovery actions start it): ' + $_.Exception.Message) }
        }
        """;
}
