// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.Cli.Tray;

public enum HostState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    /// <summary>A ContextIndex server that this tray did not start (for example the Windows service) answers on the address.</summary>
    External,
    Failed,
}

/// <summary>What the tray shows: the state, the answer of <c>/health</c> (healthy, degraded, unhealthy), the address and the setup token.</summary>
public sealed record HostSnapshot(HostState State, string? Health, string Url, string? SetupToken);

/// <summary>What the tray menu can do with the web host; the tests pass their own.</summary>
public interface IHostControl
{
    HostSnapshot Snapshot { get; }
    void Start();
    void Stop();
    void OpenDashboard();
    void ShowSetupToken();
}

/// <summary>The processes of the running tray and its server, in <c>tray/state.json</c> of the user's data directory.</summary>
public sealed record HostTrayState(int ServerId, long ServerStarted, string StopEvent, string Url, int TrayId, long TrayStarted)
{
    public static string Directory => Path.Combine(ContextIndex.Infrastructure.Configuration.DataPaths.DefaultDataDirectory(), "tray");

    private static string File => Path.Combine(Directory, "state.json");

    public static HostTrayState? Read()
    {
        try
        {
            if (!System.IO.File.Exists(File)) return null;
            var state = JsonSerializer.Deserialize<HostTrayState>(System.IO.File.ReadAllText(File));
            return state is not null && HostStopSignal.Parse(state.StopEvent) is { } name && HostTray.LocalUrl(state.Url) is { } url
                ? state with { StopEvent = name, Url = url }
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the state; a failure (the file is read or locked right now) must not end the tray: the next change writes it again.</summary>
    public void Write()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
        }
    }

    public static void Delete()
    {
        try
        {
            System.IO.File.Delete(File);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A state of a process that ended is ignored when it is read (Find).
        }
    }

    /// <summary>The process with this id, when it is still the one that was recorded (same program and start time).</summary>
    public static Process? Find(int id, long started, string name)
    {
        try
        {
            var process = Process.GetProcessById(id);
            if (string.Equals(process.ProcessName, name, StringComparison.OrdinalIgnoreCase) && process.StartTime.ToUniversalTime().Ticks == started) return process;
            process.Dispose();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Ended, or another user's process.
        }
        return null;
    }
}

/// <summary>
/// Starts the web host as a child process without a window, follows its output (the address, the setup token, a log file without the
/// token), asks <c>/health</c>, and stops it through <see cref="HostStopSignal"/>. A server left running by an earlier tray (Hide this
/// icon) is taken over again.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HostSupervisor : IHostControl, IDisposable
{
    public const string ServerProcessName = "ContextIndex.Web";
    private const long LogLimit = 5 * 1024 * 1024;
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(45);

    private readonly string web;
    private readonly string? data;
    private readonly string? listen;
    private readonly Action<string> showToken;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly Lock gate = new();
    private readonly CancellationTokenSource ending = new();
    private Process? server;
    private StreamWriter? log;
    private EventWaitHandle? stopEvent;
    private string stopName = "";
    private HostState state = HostState.Stopped;
    private string? health;
    private string url;
    private string? token;
    private bool tokenShown;

    public HostSupervisor(string web, string? data, string? listen, Action<string> showToken)
    {
        this.web = web;
        this.data = data;
        this.listen = listen is null ? null : HostTray.ListenUrl(listen);
        this.showToken = showToken;
        url = HostTray.LocalUrl(this.listen) ?? HostTray.DefaultUrl;
        Adopt();
    }

    /// <summary>Asks <c>/health</c> once (so that a server already answering is not started a second time), then every two seconds.</summary>
    public void Begin()
    {
        PollOnceAsync().GetAwaiter().GetResult();
        _ = PollAsync();
    }

    public HostSnapshot Snapshot
    {
        get
        {
            lock (gate) return new HostSnapshot(state, health, url, token);
        }
    }

    public void Start()
    {
        lock (gate)
        {
            if (server is { HasExited: false } || state == HostState.External) return;
            var name = stopName = HostStopSignal.NewName();
            stopEvent?.Dispose();
            stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, name);
            var start = new ProcessStartInfo(web)
            {
                WorkingDirectory = Path.GetDirectoryName(web)!, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            start.Environment[HostStopSignal.EnvironmentVariable] = name;
            if (data is not null) start.Environment[ServiceDefinition.DataDirectoryVariable] = Path.GetFullPath(data);
            if (listen is not null) start.Environment["ASPNETCORE_URLS"] = listen;
            token = null;
            health = null;
            try
            {
                OpenLog();
                var process = Process.Start(start) ?? throw new InvalidOperationException($"{web} could not be started.");
                process.OutputDataReceived += (_, e) => Line(e.Data);
                process.ErrorDataReceived += (_, e) => Line(e.Data);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                server = process;
                state = HostState.Starting;
                Save();
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                state = HostState.Failed;
                Console.Error.WriteLine("error: " + ex.Message);
            }
        }
    }

    public void Stop()
    {
        Process process;
        lock (gate)
        {
            if (server is not { HasExited: false } running) return;
            process = running;
            state = HostState.Stopping;
            stopEvent?.Set();
        }
        _ = Task.Run(() =>
        {
            Wait(process, StopTimeout);
            lock (gate)
            {
                state = HostState.Stopped;
                health = token = null;
                server = null;
                HostTrayState.Delete();
            }
        });
    }

    /// <summary>Asks the server of <paramref name="saved"/> to stop and waits; ends it after the time limit.</summary>
    public static bool StopServer(HostTrayState saved)
    {
        using var process = HostTrayState.Find(saved.ServerId, saved.ServerStarted, ServerProcessName);
        if (process is null) return false;
        if (EventWaitHandle.TryOpenExisting(saved.StopEvent, out var handle))
            using (handle) handle.Set();
        Wait(process, StopTimeout);
        return true;
    }

    public void OpenDashboard() => Open(Snapshot.Url);

    public static void Open(string address)
    {
        if (HostTray.LocalUrl(address.Replace("/account/setup", "", StringComparison.Ordinal)) is not { } checkedAddress) return;
        var target = address.EndsWith("/account/setup", StringComparison.Ordinal) ? checkedAddress + "/account/setup" : checkedAddress;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
        }
    }

    public void ShowSetupToken()
    {
        if (Snapshot.SetupToken is { } value) showToken(value);
    }

    /// <summary>Ends the supervision; the server keeps running (the next tray takes it over).</summary>
    public void Dispose()
    {
        ending.Cancel();
        lock (gate)
        {
            log?.Dispose();
            log = null;
        }
        http.Dispose();
    }

    private static void Wait(Process process, TimeSpan timeout)
    {
        try
        {
            if (process.WaitForExit(timeout)) return;
            process.Kill(entireProcessTree: true);
            process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // Ended meanwhile.
        }
    }

    private void Adopt()
    {
        if (HostTrayState.Read() is not { } saved || HostTrayState.Find(saved.ServerId, saved.ServerStarted, ServerProcessName) is not { } process) return;
        if (!EventWaitHandle.TryOpenExisting(saved.StopEvent, out stopEvent))
        {
            process.Dispose();
            return;
        }
        server = process;
        stopName = saved.StopEvent;
        url = saved.Url;
        state = HostState.Starting;
        Save();
    }

    private void Save()
    {
        if (server is null) return;
        using var self = Process.GetCurrentProcess();
        new HostTrayState(server.Id, server.StartTime.ToUniversalTime().Ticks, stopName, url, self.Id,
            self.StartTime.ToUniversalTime().Ticks).Write();
    }

    private void OpenLog()
    {
        log?.Dispose();
        System.IO.Directory.CreateDirectory(HostTrayState.Directory);
        log = new StreamWriter(new FileStream(Path.Combine(HostTrayState.Directory, "server.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(false)) { AutoFlush = true };
    }

    private void Line(string? line)
    {
        if (line is null) return;
        string? show = null;
        lock (gate)
        {
            if (log is { } writer && writer.BaseStream.Length < LogLimit) writer.WriteLine(HostTray.Redact(line));
            if (HostTray.ListeningAddress(line) is { } address && address != url)
            {
                url = address;
                Save();
            }
            if (HostTray.SetupToken(line) is { } found)
            {
                token = found;
                if (!tokenShown) show = found;
                tokenShown = true;
            }
        }
        if (show is not null) showToken(show);
    }

    private async Task PollAsync()
    {
        while (!ending.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ending.Token);
                await PollOnceAsync();
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task PollOnceAsync()
    {
        string address;
        lock (gate) address = url;
        string? answer = null;
        try
        {
            using var response = await http.GetAsync(address + "/health", ending.Token).ConfigureAwait(false);
            var text = (await response.Content.ReadAsStringAsync(ending.Token).ConfigureAwait(false)).Trim();
            answer = text is "Healthy" or "Degraded" or "Unhealthy" ? text.ToLowerInvariant() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // Not listening (yet).
        }
        lock (gate)
        {
            health = answer;
            if (state == HostState.Stopping) { }
            else if (server is { HasExited: false }) state = answer is null ? HostState.Starting : HostState.Running;
            else if (server is not null)
            {
                // It ended without being asked to.
                server = null;
                token = null;
                state = HostState.Failed;
                HostTrayState.Delete();
            }
            else if (answer is not null) state = HostState.External;
            else if (state == HostState.External) state = HostState.Stopped;
        }
    }
}
