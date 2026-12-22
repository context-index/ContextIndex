// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Security;
using ContextIndex.Agent.State;
using ContextIndex.Agent.Sync;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;

namespace ContextIndex.Agent.Cli;

/// <summary>The implementations of the agent commands (<see cref="AgentCatalog"/>).</summary>
internal static class AgentCommands
{
    public const string EnrollCodeVariable = "CONTEXTINDEX_AGENT_ENROLL_CODE";
    /// <summary>The settings file an administrator places next to an installer package (configure --import-next-to).</summary>
    public const string SettingsFileName = "contextindex-agent.json";
    private const string CrockfordAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    // ---- enroll -----------------------------------------------------------------------------------------------------------------------

    public static async Task<int> EnrollAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        var installer = context.Has("installer");
        var link = context.Get("link") is { } linkText ? ParseLink(linkText) : null;
        if (link is not null && (installer || context.Has("force") || context.Argument(0) is not null || context.Get("code") is not null))
            throw new AgentException("--link cannot be combined with a server address, --code, --force or --installer.");
        var serverText = link?.Server ?? context.Argument(0) ?? workspace.Settings.Settings.Server
                         ?? throw new AgentException("Which server? Pass its address: contextindex-agent enroll https://contextindex.example.org --code <code>.");
        var server = AgentHttp.ParseServer(serverText);
        // A link can come from any web page: nothing happens before the user confirms the server it names.
        if (link is not null && !context.Confirm($"Connect this computer to the ContextIndex server {server}? Only continue if you opened this link on that server's dashboard yourself."))
        {
            context.Output.WriteLine("Nothing was changed.");
            return AgentExitCodes.Negative;
        }
        if (workspace.EnrolledServer is { } enrolled && workspace.Tokens.Read() is not null)
        {
            if (installer)
            {
                // A repair or an upgrade that passes the code again never replaces a working enrollment.
                if (context.Json) context.WriteJson(new JsonObject { ["server"] = enrolled.ToString(), ["alreadyEnrolled"] = true });
                else context.Output.WriteLine($"This computer is already enrolled with {enrolled}; the enrollment is kept.");
                return AgentExitCodes.Success;
            }
            if (!context.Has("force"))
                throw new AgentException($"This computer is already enrolled with {enrolled}. Use --force to replace the enrollment, or logout first.");
            await LogoutCoreAsync(context, workspace, quiet: true);
        }
        var given = link?.Code ?? context.Get("code") ?? (context.Environment(EnrollCodeVariable) is { Length: > 0 } fromEnvironment ? fromEnvironment : null);
        if (given is not null && context.Has("browser")) throw new AgentException("Use either --code or --browser.");
        if (given is null && installer) throw new AgentException($"--installer needs the code: pass --code <code> or set {EnrollCodeVariable}.");
        // Without a code: the browser approval when asked for, or at an interactive terminal; a code on standard input otherwise (scripts).
        var browser = given is null && (context.Has("browser") || !context.InputRedirected);
        var code = browser ? null : NormalizeCode(given ?? ReadCode(context));
        var name = context.Get("name") ?? workspace.Settings.Settings.DeviceName ?? Environment.MachineName;
        if (name.Length is 0 or > 64) throw new AgentException("The device name must have 1 to 64 characters.");
        AgentEnrollResponse response;
        try
        {
            if (code is null)
            {
                using var anonymous = new AgentApiClient(server, null, workspace.Settings.Settings);
                response = StoreEnrollment(workspace, server, name, await ConnectInBrowserAsync(context, anonymous, name));
            }
            else
            {
                response = await EnrollCoreAsync(workspace, server, code, name, context.CancellationToken);
            }
        }
        catch (AgentApiException ex) when (installer && ex.IsTransient)
        {
            // Installed offline or before the VPN is up: the background start enrolls once the server answers (an installer code is valid for days;
            // --installer always has a code, checked above).
            PendingEnrollmentStore.ForCurrentUser(workspace.Paths).Write(new PendingEnrollment(server.ToString(), code!, context.Get("name") ?? workspace.Settings.Settings.DeviceName,
                DateTimeOffset.UtcNow));
            workspace.Log.Warn($"The server could not be reached ({ex.Message}); the enrollment is pending until the agent reaches it.");
            if (context.Json) context.WriteJson(new JsonObject { ["server"] = server.ToString(), ["pending"] = true, ["error"] = ex.Message });
            else context.Output.WriteLine($"{server} could not be reached ({ex.Message}). The agent enrolls this computer when it starts and reaches the server.");
            return AgentExitCodes.Success;
        }
        AutostartCommand.StartAfterEnrollment(context, workspace.Paths);
        AgentHelloResponse? hello = null;
        try
        {
            using var api = workspace.CreateClient();
            hello = await new SyncEngine(workspace, api).HelloAsync(context.CancellationToken);
        }
        catch (AgentApiException ex) when (ex.IsTransient)
        {
            workspace.Log.Warn($"Enrolled, but the first handshake failed: {ex.Message}");
        }
        if (context.Json)
        {
            context.WriteJson(new JsonObject
            {
                ["server"] = server.ToString(), ["deviceId"] = response.DeviceId.ToString("D"), ["deviceName"] = name, ["account"] = response.AccountName,
                ["tokenProtection"] = workspace.Tokens.Protection, ["quota"] = hello is null ? null : Quota(hello.Quota),
            });
        }
        else
        {
            context.Output.WriteLine($"Enrolled {name} with {server} for {response.AccountName}.");
            context.Output.WriteLine("Next: contextindex-agent add <folder>, then contextindex-agent sync (once) or run (keeps watching).");
        }
        return AgentExitCodes.Success;
    }

    /// <summary>Exchanges the code for a device token, stores it and the enrollment, and removes a pending installer enrollment.</summary>
    internal static async Task<AgentEnrollResponse> EnrollCoreAsync(AgentWorkspace workspace, Uri server, string code, string name, CancellationToken cancellationToken)
    {
        AgentEnrollResponse response;
        using (var anonymous = new AgentApiClient(server, null, workspace.Settings.Settings))
        {
            try
            {
                response = await anonymous.EnrollAsync(new AgentEnrollRequest(code, name, Core.Versioning.ProductInfo.RuntimeIdentifier, AgentVersion.Current)
                {
                    OsDescription = Truncate(RuntimeInformation.OSDescription, 128),
                }, cancellationToken);
            }
            catch (AgentApiException ex) when (ex.Code == ClientAgentErrorCodes.InvalidCode || ex.Status is System.Net.HttpStatusCode.NotFound)
            {
                throw new AgentException("The enrollment code is invalid, expired or already used. Create a new one in the dashboard (Account › Client agent).",
                    AgentExitCodes.Failed, ex);
            }
        }
        return StoreEnrollment(workspace, server, name, response);
    }

    /// <summary>Stores the device token and the enrollment, and removes a pending installer enrollment.</summary>
    private static AgentEnrollResponse StoreEnrollment(AgentWorkspace workspace, Uri server, string name, AgentEnrollResponse response)
    {
        workspace.Tokens.Write(response.Token);
        var state = workspace.State;
        state.SetMeta(AgentMeta.Server, server.ToString());
        state.SetMeta(AgentMeta.DeviceId, response.DeviceId.ToString("D"));
        state.SetMeta(AgentMeta.DeviceName, name);
        state.SetMeta(AgentMeta.AccountName, response.AccountName);
        state.SetMeta(AgentMeta.EnrolledAt, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        PendingEnrollmentStore.ForCurrentUser(workspace.Paths).Delete();
        workspace.Log.Info($"Enrolled with {server} as device {response.DeviceId} ({name}) of {response.AccountName}.");
        return response;
    }

    /// <summary>The URL scheme the Windows installer registers; the dashboard's "Connect this computer" link uses it.</summary>
    public const string LinkScheme = "contextindex-agent";

    /// <summary>A parsed <c>contextindex-agent://connect?server=…&amp;code=…</c> link (the code is optional).</summary>
    internal sealed record AgentLink(string? Server, string? Code);

    /// <summary>Parses a connect link of the URL protocol handler; any other link is refused.</summary>
    internal static AgentLink ParseLink(string text)
    {
        const string Problem = "The link is not a ContextIndex Agent connect link (contextindex-agent://connect?server=…&code=…).";
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) || !string.Equals(uri.Scheme, LinkScheme, StringComparison.OrdinalIgnoreCase))
            throw new AgentException(Problem);
        // contextindex-agent://connect?… has the action as its host, contextindex-agent:connect?… as its path.
        var action = (uri.Host.Length > 0 ? uri.Host : uri.AbsolutePath).Trim('/');
        if (!string.Equals(action, "connect", StringComparison.OrdinalIgnoreCase)) throw new AgentException(Problem);
        string? server = null, code = null;
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var name = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
            var value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' ')).Trim();
            switch (name)
            {
                case "server" when server is null: server = value.Length > 0 ? value : null; break;
                case "code" when code is null: code = value.Length > 0 ? value : null; break;
                case "server" or "code": throw new AgentException(Problem);
            }
        }
        return new AgentLink(server, code);
    }

    /// <summary>Waits between two polls of the browser connect (tests replace it).</summary>
    internal static Func<TimeSpan, CancellationToken, Task> ConnectDelay { get; set; } = (delay, token) => Task.Delay(delay, token);

    private static readonly AsyncLocal<Action<string>?> connectCodeShown = new();

    /// <summary>Receives the code of a browser approval (the tray shows it in its menu); set per async flow.</summary>
    internal static Action<string>? ConnectCodeShown
    {
        get => connectCodeShown.Value;
        set => connectCodeShown.Value = value;
    }

    /// <summary>Opens an address in the user's browser; false when it could not (tests replace it).</summary>
    internal static Func<string, bool> OpenBrowser { get; set; } = OpenInBrowser;

    /// <summary>
    /// The browser approval (plan ticket P2-04): the server gives a user code; the user approves it on the dashboard's connect page, signed in
    /// as usual; the agent polls until the request is approved (then it receives its device token once), denied or expired.
    /// </summary>
    private static async Task<AgentEnrollResponse> ConnectInBrowserAsync(AgentContext context, AgentApiClient api, string name)
    {
        AgentConnectStartResponse start;
        try
        {
            start = await api.ConnectAsync(new AgentConnectStartRequest(name, Core.Versioning.ProductInfo.RuntimeIdentifier, AgentVersion.Current)
            {
                OsDescription = Truncate(RuntimeInformation.OSDescription, 128),
            }, context.CancellationToken);
        }
        catch (AgentApiException ex) when (ex.Status is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.MethodNotAllowed)
        {
            throw new AgentException("This server does not offer the browser approval. Create an enrollment code in the dashboard and pass it with --code.",
                AgentExitCodes.Failed, ex);
        }
        // The instructions go to standard error with --json, so standard output stays one JSON document.
        var say = context.Json ? context.Error : context.Output;
        say.WriteLine($"To connect this computer, open {start.VerificationUri} in your browser, sign in and approve the code {start.UserCode}.");
        say.WriteLine($"Code: {start.UserCode}   valid until {start.ExpiresAt.ToLocalTime():HH:mm}");
        ConnectCodeShown?.Invoke(start.UserCode);
        if (!context.Has("no-open") && OpenBrowser(start.VerificationUriComplete)) say.WriteLine("The browser was opened. Waiting for the approval...");
        else say.WriteLine("Waiting for the approval...");
        say.Flush();
        var interval = TimeSpan.FromSeconds(Math.Max(1, start.IntervalSeconds));
        while (true)
        {
            await ConnectDelay(interval, context.CancellationToken);
            AgentConnectPollResponse poll;
            try
            {
                poll = await api.PollConnectAsync(start.DeviceCode, context.CancellationToken);
            }
            catch (AgentApiException ex) when (ex.IsTransient)
            {
                continue;
            }
            interval = TimeSpan.FromSeconds(Math.Max(1, poll.IntervalSeconds));
            switch (poll.Status)
            {
                case AgentConnectStatuses.Approved when poll.Enrollment is { } enrollment:
                    return enrollment;
                case AgentConnectStatuses.Denied:
                    throw new AgentException("The connect request was denied in the browser. Nothing was stored.", AgentExitCodes.Failed);
                case AgentConnectStatuses.Expired:
                    throw new AgentException("The connect request expired before it was approved. Run contextindex-agent enroll again.", AgentExitCodes.Failed);
            }
            if (DateTimeOffset.UtcNow > start.ExpiresAt.AddMinutes(1))
                throw new AgentException("The connect request expired before it was approved. Run contextindex-agent enroll again.", AgentExitCodes.Failed);
        }
    }

    private static bool OpenInBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return false;
        try
        {
            var start = OperatingSystem.IsWindows() ? new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }
                : new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open", uri.AbsoluteUri) { UseShellExecute = false };
            using var process = System.Diagnostics.Process.Start(start);
            return process is not null || OperatingSystem.IsWindows();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Normalizes an enrollment code (12 Crockford base32 characters, any case, with or without hyphens) to <c>XXXX-XXXX-XXXX</c>.</summary>
    internal static string NormalizeCode(string code)
    {
        var compact = new string(code.Where(c => c is not ('-' or ' ')).Select(char.ToUpperInvariant).ToArray())
            .Replace('O', '0').Replace('I', '1').Replace('L', '1');
        if (compact.Length != 12 || compact.Any(c => !CrockfordAlphabet.Contains(c)))
            throw new AgentException("An enrollment code has 12 letters and digits (XXXX-XXXX-XXXX); copy it from the dashboard.");
        return $"{compact[..4]}-{compact[4..8]}-{compact[8..]}";
    }

    private static string ReadCode(AgentContext context)
    {
        if (!context.InputRedirected)
        {
            context.Output.Write("Enrollment code: ");
            context.Output.Flush();
        }
        return context.Input.ReadLine()?.Trim() is { Length: > 0 } line
            ? line
            : throw new AgentException($"No enrollment code: pass --code <code>, set {EnrollCodeVariable}, type it when asked, or use --browser.");
    }

    // ---- status and list ------------------------------------------------------------------------------------------------------------------

    public static async Task<int> StatusAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        if (workspace.EnrolledServer is not { } server)
        {
            if (context.Json) context.WriteJson(new JsonObject { ["enrolled"] = false });
            else context.Output.WriteLine("This computer is not enrolled: run contextindex-agent enroll <server> --code <code>.");
            return AgentExitCodes.Negative;
        }
        var state = workspace.State;
        AgentHelloResponse? hello = null;
        AgentApiException? failure = null;
        TimeSpan? latency = null;
        var index = new Dictionary<Guid, ClientSourceStatus>();
        using (var api = workspace.CreateClient())
        {
            try
            {
                var engine = new SyncEngine(workspace, api) { BackoffFactory = () => new Backoff(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1)) };
                hello = await engine.HelloAsync(context.CancellationToken);
                latency = api.LastLatency;
                foreach (var root in state.ListRoots())
                {
                    try { index[root.RootId] = await api.GetSourceStatusAsync(root.SourceId, context.CancellationToken); }
                    catch (AgentApiException ex) when (ex.ExitCode != AgentExitCodes.Forbidden && !ex.IsTransient) { }
                }
            }
            catch (AgentApiException ex) when (ex.IsTransient || ex.ExitCode == AgentExitCodes.Forbidden)
            {
                failure = ex;
            }
        }
        hello ??= state.GetMeta(AgentMeta.LastHello) is { } stored ? JsonSerializer.Deserialize(stored, ClientAgentJsonContext.Default.AgentHelloResponse) : null;
        var roots = state.ListRoots();
        var counts = roots.ToDictionary(r => r.RootId, r => state.Counts(r.RootId));
        var skipped = counts.Values.SelectMany(c => c.Skipped).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Sum(p => p.Value));
        // Offline: since when, what waits, and when the running agent tries again (it records the queue while it waits).
        var offlineSince = failure is { IsTransient: true } ? MetaTime(state, AgentMeta.OfflineSince) : null;
        var nextAttempt = offlineSince is not null && AgentBackground.IsRunning(workspace.Paths) ? MetaTime(state, AgentMeta.NextAttemptAt) : null;
        var queued = counts.Values.Sum(c => c.Pending);
        if (context.Json)
        {
            var folders = new JsonArray();
            foreach (var root in roots)
            {
                var c = counts[root.RootId];
                index.TryGetValue(root.RootId, out var run);
                folders.Add((JsonNode)new JsonObject
                {
                    ["path"] = root.LocalPath, ["sourceId"] = root.SourceId.ToString("D"), ["projectId"] = root.ProjectId, ["name"] = root.DisplayName,
                    ["state"] = root.Paused ? "paused" : root.State, ["generation"] = root.Generation, ["files"] = c.Synced, ["pending"] = c.Pending,
                    ["skipped"] = SkippedJson(c.Skipped), ["lastSync"] = root.LastSyncAt?.ToString("O", CultureInfo.InvariantCulture), ["lastError"] = root.LastError,
                    ["index"] = run is null ? null : new JsonObject
                    {
                        ["state"] = run.RunState, ["finishedAt"] = run.RunFinishedAt?.ToString("O", CultureInfo.InvariantCulture), ["filesIndexed"] = run.FilesIndexed,
                        ["diagnostics"] = run.DiagnosticCount,
                    },
                });
            }
            context.WriteJson(new JsonObject
            {
                ["enrolled"] = true, ["server"] = server.ToString(), ["reachable"] = failure is null, ["latencyMs"] = latency is { } l ? (int)l.TotalMilliseconds : null,
                ["error"] = failure?.Message, ["account"] = hello?.AccountName ?? state.GetMeta(AgentMeta.AccountName),
                ["device"] = new JsonObject
                {
                    ["id"] = state.GetMeta(AgentMeta.DeviceId), ["name"] = workspace.DeviceName, ["tokenProtection"] = workspace.Tokens.Protection,
                },
                ["offlineSince"] = offlineSince?.ToString("O", CultureInfo.InvariantCulture), ["nextAttempt"] = nextAttempt?.ToString("O", CultureInfo.InvariantCulture),
                ["queued"] = queued,
                ["quota"] = hello is null ? null : Quota(hello.Quota), ["folders"] = folders, ["skipped"] = SkippedJson(skipped),
                ["agentVersion"] = AgentVersion.Current,
            });
        }
        else
        {
            var reach = failure is null ? $"reachable {(int)(latency?.TotalMilliseconds ?? 0)} ms" : "NOT reachable";
            context.Output.WriteLine($"Server   {server}  {reach}   Account {hello?.AccountName ?? state.GetMeta(AgentMeta.AccountName)}   Device {workspace.DeviceName}");
            if (failure is not null) context.Output.WriteLine("         " + failure.Message);
            if (offlineSince is { } since)
                context.Output.WriteLine($"         Offline since {since.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}: " +
                                         $"{queued:N0} change(s) queued here (paths and hashes, no content), sent when the server answers" +
                                         (nextAttempt is { } next
                                             ? $"; the running agent tries again at {next.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)} or when the network changes."
                                             : "; no agent runs: start it with contextindex-agent run, or sync once with contextindex-agent sync."));
            WriteFolders(context, roots, counts, index);
            var line = "Skipped: " + (skipped.Count == 0 ? "none" : string.Join(", ", skipped.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"{s.Value} {Describe(s.Key)}")));
            if (hello is not null) line += $"   Storage {Bytes(hello.Quota.UsedBytes)} of {Bytes(hello.Quota.LimitBytes)}";
            context.Output.WriteLine(line);
            if (hello?.RecommendedAgentVersion is { } recommended && recommended != AgentVersion.Current)
                context.Output.WriteLine($"Agent {AgentVersion.Current}; the server recommends {recommended}.");
        }
        return failure?.ExitCode ?? AgentExitCodes.Success;
    }

    private static DateTimeOffset? MetaTime(AgentStateDb state, string key) =>
        DateTimeOffset.TryParse(state.GetMeta(key), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

    public static Task<int> ListAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        if (!workspace.HasState)
        {
            if (context.Json) context.WriteJson(new JsonArray());
            else context.Output.WriteLine("No synced folders.");
            return Task.FromResult(AgentExitCodes.Success);
        }
        var roots = workspace.State.ListRoots();
        var counts = roots.ToDictionary(r => r.RootId, r => workspace.State.Counts(r.RootId));
        if (context.Json)
        {
            context.WriteJson(new JsonArray([.. roots.Select(r => (JsonNode)new JsonObject
            {
                ["path"] = r.LocalPath, ["sourceId"] = r.SourceId.ToString("D"), ["projectId"] = r.ProjectId, ["name"] = r.DisplayName,
                ["state"] = r.Paused ? "paused" : r.State, ["files"] = counts[r.RootId].Synced, ["pending"] = counts[r.RootId].Pending,
                ["lastSync"] = r.LastSyncAt?.ToString("O", CultureInfo.InvariantCulture),
            })]));
        }
        else if (roots.Count == 0) context.Output.WriteLine("No synced folders: add one with contextindex-agent add <folder>.");
        else WriteFolders(context, roots, counts, new Dictionary<Guid, ClientSourceStatus>());
        return Task.FromResult(AgentExitCodes.Success);
    }

    private static void WriteFolders(AgentContext context, IReadOnlyList<AgentRoot> roots, IReadOnlyDictionary<Guid, AgentRootCounts> counts,
        IReadOnlyDictionary<Guid, ClientSourceStatus> index)
    {
        if (roots.Count == 0)
        {
            context.Output.WriteLine("No synced folders: add one with contextindex-agent add <folder>.");
            return;
        }
        var width = Math.Max(roots.Max(r => r.LocalPath.Length) + 2, 8);
        context.Output.WriteLine("Folder".PadRight(width) + "Project".PadRight(18) + "State".PadRight(12) + "Files".PadLeft(9) + "Pending".PadLeft(9) + "   Last sync          Index");
        foreach (var root in roots)
        {
            var c = counts[root.RootId];
            var run = index.TryGetValue(root.RootId, out var status) && status.RunState is { } runState
                ? runState + (status.RunFinishedAt is { } at ? " " + at.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) : "")
                : "";
            context.Output.WriteLine(root.LocalPath.PadRight(width) + Fit(root.DisplayName, 18) + Fit(root.Paused ? "paused" : root.State, 12)
                                     + c.Synced.ToString("N0", CultureInfo.InvariantCulture).PadLeft(9) + c.Pending.ToString("N0", CultureInfo.InvariantCulture).PadLeft(9)
                                     + "   " + (root.LastSyncAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never").PadRight(19) + run);
            if (root.LastError is { } error && root.State is AgentRootStates.Error or AgentRootStates.TakenOver or AgentRootStates.Missing)
                context.Output.WriteLine("  " + error);
        }
    }

    // ---- add and remove -------------------------------------------------------------------------------------------------------------------

    public static async Task<int> AddAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        SourceKind? kind = context.Get("kind") switch
        {
            null => null,
            "code" => SourceKind.Code,
            "documentation" or "docs" => SourceKind.Documentation,
            "mixed" => SourceKind.Mixed,
            var other => throw new AgentException($"--kind must be code, documentation or mixed, not '{other}'."),
        };
        Guid? takeover = context.Get("takeover") is { } id
            ? Guid.TryParse(id, out var sourceId) ? sourceId : throw new AgentException("--takeover needs the id of a synced folder (see the dashboard).")
            : null;
        using var api = workspace.CreateClient();
        var root = await AgentFolders.AddAsync(workspace, api, context.Argument(0)!, context.Get("project"), takeover, kind, context.CancellationToken);
        if (context.Json)
            context.WriteJson(new JsonObject
            {
                ["path"] = root.LocalPath, ["sourceId"] = root.SourceId.ToString("D"), ["projectId"] = root.ProjectId, ["name"] = root.DisplayName,
            });
        else
            context.Output.WriteLine($"Added {root.LocalPath} (project {root.DisplayName}, {root.ProjectId}). Upload it with contextindex-agent sync, or keep it in sync with run.");
        return AgentExitCodes.Success;
    }

    public static async Task<int> RemoveAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        var root = AgentFolders.Find(workspace, context.Argument(0)!) ?? throw new AgentException($"{context.Argument(0)} is not a synced folder (see contextindex-agent list).");
        var deleteServerCopy = context.Has("delete-server-copy");
        if (deleteServerCopy && !context.Confirm($"Delete the server copy of {root.LocalPath} and its personal project {root.DisplayName}? This cannot be undone."))
        {
            context.Output.WriteLine("Nothing was removed.");
            return AgentExitCodes.Negative;
        }
        AgentApiClient? api = null;
        try
        {
            if (deleteServerCopy || root.OpenSession is not null) api = workspace.CreateClient();
            await AgentFolders.RemoveAsync(workspace, api, root, deleteServerCopy, context.CancellationToken);
        }
        finally
        {
            api?.Dispose();
        }
        if (context.Json) context.WriteJson(new JsonObject { ["path"] = root.LocalPath, ["serverCopyDeleted"] = deleteServerCopy });
        else context.Output.WriteLine(deleteServerCopy
            ? $"Removed {root.LocalPath} and deleted its server copy."
            : $"Removed {root.LocalPath}; its server copy (project {root.DisplayName}) is kept.");
        return AgentExitCodes.Success;
    }

    // ---- sync and run ---------------------------------------------------------------------------------------------------------------------

    public static async Task<int> SyncAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        var full = context.Has("full");
        using var api = workspace.CreateClient();
        var engine = new SyncEngine(workspace, api);
        var outcomes = new List<(AgentRoot Root, RootSyncResult? Result, AgentException? Error)>();
        if (context.Argument(0) is { } directory)
        {
            var root = AgentFolders.Find(workspace, directory) ?? throw new AgentException($"{directory} is not a synced folder (see contextindex-agent list).");
            try { outcomes.Add((root, await engine.SyncRootAsync(root.RootId, full, context.CancellationToken), null)); }
            catch (AgentApiException ex) when (ex.ExitCode == AgentExitCodes.Forbidden) { throw; }
            catch (AgentException ex) { outcomes.Add((root, null, ex)); }
        }
        else outcomes.AddRange(await engine.SyncAllAsync(full, context.CancellationToken));
        if (context.Json)
        {
            context.WriteJson(new JsonArray([.. outcomes.Select(o => (JsonNode)new JsonObject
            {
                ["path"] = o.Root.LocalPath, ["mode"] = o.Result?.Mode, ["generation"] = o.Result?.Generation, ["files"] = o.Result?.Files, ["added"] = o.Result?.Added,
                ["changed"] = o.Result?.Changed, ["deleted"] = o.Result?.Deleted, ["renamed"] = o.Result?.Renamed, ["uploadedBlobs"] = o.Result?.UploadedBlobs,
                ["uploadedBytes"] = o.Result?.UploadedBytes, ["seeded"] = o.Result?.Seeded, ["skipped"] = o.Result?.Skipped, ["rejected"] = o.Result?.Rejected, ["error"] = o.Error?.Message,
            })]));
        }
        else if (outcomes.Count == 0) context.Output.WriteLine("No synced folders: add one with contextindex-agent add <folder>.");
        else
        {
            foreach (var (root, result, error) in outcomes)
            {
                if (error is not null) context.Error.WriteLine($"error: {root.LocalPath}: {error.Message}");
                else if (result is not null) context.Output.WriteLine($"{root.LocalPath}: {Describe(result)}");
            }
        }
        var errors = outcomes.Where(o => o.Error is not null).Select(o => o.Error!).ToList();
        if (errors.Count == 0) return AgentExitCodes.Success;
        return errors.Any(e => e.ExitCode == AgentExitCodes.Unreachable) ? AgentExitCodes.Unreachable : AgentExitCodes.Negative;
    }

    internal static string Describe(RootSyncResult result) => result.Mode switch
    {
        "none" => $"up to date ({result.Files:N0} files, {result.Skipped:N0} skipped)",
        "paused" => "paused",
        "skipped" => result.Message ?? "skipped",
        _ => string.Create(CultureInfo.InvariantCulture,
            $"{result.Mode} sync, generation {result.Generation}: {result.Added} added, {result.Changed} changed, {result.Deleted} deleted, {result.Renamed} renamed; " +
            $"{result.UploadedBlobs} uploaded ({Bytes(result.UploadedBytes)}){(result.Seeded > 0 ? $", {result.Seeded} taken from the company repository" : "")}, " +
            $"{result.Skipped} skipped{(result.Rejected > 0 ? $", {result.Rejected} rejected by the server" : "")}"),
    };

    public static async Task<int> RunAsync(AgentContext context)
    {
        if (context.Has("background")) return await AgentBackground.RunAsync(context);
        var workspace = context.Workspace;
        workspace.Paths.EnsureStateDirectory();
        // One loop per OS user: a second run would race the first for the same folders.
        using var gate = AgentBackground.TryLock(workspace.Paths)
                         ?? throw new AgentException("The agent already runs for this OS user (another contextindex-agent run holds its lock).");
        using var api = workspace.CreateClient();
        var engine = new SyncEngine(workspace, api);
        workspace.Log.Mirror = context.Output;
        using var runner = new AgentRunner(workspace, engine);
        return await runner.RunAsync(context.CancellationToken);
    }

    // ---- pause and resume -----------------------------------------------------------------------------------------------------------------

    public static Task<int> PauseAsync(AgentContext context) => SetPausedAsync(context, paused: true);

    public static Task<int> ResumeAsync(AgentContext context) => SetPausedAsync(context, paused: false);

    private static Task<int> SetPausedAsync(AgentContext context, bool paused)
    {
        var workspace = context.Workspace;
        var roots = context.Argument(0) is { } directory
            ? [AgentFolders.Find(workspace, directory) ?? throw new AgentException($"{directory} is not a synced folder (see contextindex-agent list).")]
            : workspace.State.ListRoots();
        foreach (var root in roots) workspace.State.SaveRoot(root with { Paused = paused });
        var verb = paused ? "Paused" : "Resumed";
        if (context.Json) context.WriteJson(new JsonArray([.. roots.Select(r => (JsonNode)JsonValue.Create(r.LocalPath))]));
        else if (roots.Count == 0) context.Output.WriteLine("No synced folders.");
        else foreach (var root in roots) context.Output.WriteLine($"{verb} {root.LocalPath}.");
        return Task.FromResult(AgentExitCodes.Success);
    }

    // ---- logout ---------------------------------------------------------------------------------------------------------------------------

    public static async Task<int> LogoutAsync(AgentContext context)
    {
        var workspace = context.Workspace;
        var pending = PendingEnrollmentStore.ForCurrentUser(workspace.Paths);
        if (workspace.EnrolledServer is null && workspace.Tokens.Read() is null)
        {
            // A pending installer enrollment holds a code: it goes too.
            var hadPending = pending.Exists;
            pending.Delete();
            if (context.Json) context.WriteJson(new JsonObject { ["revokedOnServer"] = false, ["pendingEnrollmentDeleted"] = hadPending });
            else context.Output.WriteLine(hadPending ? "This computer is not enrolled; the pending enrollment was deleted." : "This computer is not enrolled.");
            return AgentExitCodes.Success;
        }
        if (!context.Confirm("Log this device out? It is revoked on the server, and its token and the list of synced folders are deleted here."))
        {
            context.Output.WriteLine("Nothing was changed.");
            return AgentExitCodes.Negative;
        }
        var reached = await LogoutCoreAsync(context, workspace, quiet: false);
        if (context.Json) context.WriteJson(new JsonObject { ["revokedOnServer"] = reached });
        else context.Output.WriteLine(reached
            ? "Logged out: the device is revoked and the local state is deleted. The server copies of your folders are kept."
            : "The local token and state are deleted, but the server could not be reached: revoke the device in the dashboard (Account › Client agent).");
        return reached ? AgentExitCodes.Success : AgentExitCodes.Unreachable;
    }

    /// <summary>Revokes the device (best effort) and deletes the token and the state database; true when the server confirmed.</summary>
    private static async Task<bool> LogoutCoreAsync(AgentContext context, AgentWorkspace workspace, bool quiet)
    {
        var reached = false;
        try
        {
            using var api = workspace.CreateClient();
            await api.LogoutAsync(context.CancellationToken);
            reached = true;
        }
        catch (AgentApiException ex) when (ex.Status is System.Net.HttpStatusCode.Unauthorized)
        {
            reached = true; // Already revoked.
        }
        catch (AgentException ex)
        {
            if (!quiet) workspace.Log.Warn($"Logout on the server failed: {ex.Message}");
        }
        // The running agent (background start, a terminal's run) holds the state database open and would go on with a revoked token.
        if (AgentBackground.Stop(workspace.Paths, TimeSpan.FromSeconds(15))) workspace.Log.Info("Stopped the running agent of this OS user for the logout.");
        workspace.Tokens.Delete();
        PendingEnrollmentStore.ForCurrentUser(workspace.Paths).Delete();
        workspace.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var file = workspace.Paths.StateDatabase + suffix;
            if (File.Exists(file)) File.Delete(file);
        }
        workspace.Log.Info("Logged out; token and local state deleted.");
        return reached;
    }

    // ---- configure ------------------------------------------------------------------------------------------------------------------------

    public static Task<int> ConfigureAsync(AgentContext context)
    {
        var paths = AgentPaths.ForCurrentUser(context.Environment);
        var scope = context.Get("scope") ?? (Environment.IsPrivilegedProcess ? "machine" : "user");
        if (scope is not ("user" or "machine")) throw new AgentException($"--scope must be user or machine, not '{scope}'.");
        var file = scope == "machine" ? paths.MachineConfigFile : paths.UserConfigFile;
        var set = new Dictionary<AgentSettingKey, string>();
        bool? locked = null;
        var import = context.Get("import");
        if (import is null && context.Get("import-next-to") is { } beside)
        {
            // Installers pass their own path: a settings file an administrator placed next to the package is taken, none is fine.
            var candidate = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(beside)) ?? ".", SettingsFileName);
            if (File.Exists(candidate)) import = candidate;
            else if (!context.Json) context.Output.WriteLine($"No {SettingsFileName} next to {beside}; nothing to import.");
        }
        if (import is not null)
        {
            if (!File.Exists(import)) throw new AgentException($"The file {import} does not exist.");
            var problems = new List<string>();
            var values = AgentConfiguration.ReadFile(import, problems, out var importLocked);
            if (problems.Count > 0) throw new AgentException(string.Join(" ", problems));
            foreach (var (name, value) in values) set[AgentSettingKey.All.First(k => k.Name == name)] = value;
            if (importLocked)
            {
                if (scope != "machine") throw new AgentException($"{import} is locked (\"locked\": true): import it into the machine configuration (--scope machine, elevated).");
                locked = true;
            }
        }
        void Take(string option, AgentSettingKey key, Func<string, string>? transform = null)
        {
            if (context.Get(option) is { } value) set[key] = transform?.Invoke(value) ?? value;
        }
        Take("server", AgentSettingKey.Server);
        Take("device-name", AgentSettingKey.DeviceName);
        Take("proxy", AgentSettingKey.Proxy);
        Take("extra-root-certificate", AgentSettingKey.ExtraRootCertificate, Path.GetFullPath);
        if (context.GetAll("extra-exclude") is { Count: > 0 } excludes) set[AgentSettingKey.ExtraExcludePatterns] = string.Join(';', excludes);
        var unset = new List<AgentSettingKey>();
        foreach (var name in context.GetAll("unset"))
            unset.Add(AgentSettingKey.Find(name) ?? throw new AgentException($"Unknown setting '{name}'. Settings: {string.Join(", ", AgentSettingKey.All.Select(k => k.Name))}."));
        var invalid = set.Select(s => (s.Key, Problem: s.Key.IsList ? null : AgentConfiguration.Validate(s.Key, s.Value))).Where(p => p.Problem is not null).ToList();
        if (invalid.Count > 0) throw new AgentException(string.Join(" ", invalid.Select(p => $"{p.Key.Name}: {p.Problem}.")));
        var changed = set.Count > 0 || unset.Count > 0 || locked is not null;
        if (changed) AgentConfiguration.Update(file, set, unset, locked);

        var effective = AgentConfiguration.Load(paths, null, context.Environment);
        var s = effective.Settings;
        var rows = new (AgentSettingKey Key, string? Value)[]
        {
            (AgentSettingKey.Server, s.Server), (AgentSettingKey.DeviceName, s.DeviceName), (AgentSettingKey.Proxy, s.Proxy),
            (AgentSettingKey.ExtraRootCertificate, s.ExtraRootCertificate), (AgentSettingKey.DebounceSeconds, s.DebounceSeconds.ToString(CultureInfo.InvariantCulture)),
            (AgentSettingKey.RescanMinutes, s.RescanMinutes.ToString(CultureInfo.InvariantCulture)),
            (AgentSettingKey.HeartbeatMinutes, s.HeartbeatMinutes.ToString(CultureInfo.InvariantCulture)),
            (AgentSettingKey.ExtraExcludePatterns, s.ExtraExcludePatterns.Count == 0 ? null : string.Join("; ", s.ExtraExcludePatterns)),
        };
        if (context.Json)
        {
            var settings = new JsonObject();
            foreach (var (key, value) in rows) settings[key.Name] = new JsonObject { ["value"] = value, ["source"] = effective.Sources[key.Name] };
            context.WriteJson(new JsonObject
            {
                ["changed"] = changed ? file : null, ["settings"] = settings,
                ["files"] = new JsonObject
                {
                    ["machine"] = paths.MachineConfigFile, ["user"] = paths.UserConfigFile, ["state"] = paths.StateDirectory, ["logs"] = paths.LogDirectory,
                },
                ["problems"] = new JsonArray([.. effective.Problems.Select(p => (JsonNode)JsonValue.Create(p))]),
            });
        }
        else
        {
            if (changed) context.Output.WriteLine($"Updated {file}.");
            foreach (var (key, value) in rows)
                context.Output.WriteLine($"{key.Name.PadRight(26)} {(value ?? "-").PadRight(40)} ({effective.Sources[key.Name]})");
            context.Output.WriteLine();
            context.Output.WriteLine($"Machine configuration  {paths.MachineConfigFile}");
            context.Output.WriteLine($"User configuration     {paths.UserConfigFile}");
            context.Output.WriteLine($"State and logs         {paths.StateDirectory}, {paths.LogDirectory}");
            foreach (var problem in effective.Problems) context.Error.WriteLine("warning: " + problem);
        }
        return Task.FromResult(AgentExitCodes.Success);
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    private static JsonObject Quota(ClientQuota quota) => new() { ["usedBytes"] = quota.UsedBytes, ["limitBytes"] = quota.LimitBytes };

    private static JsonObject SkippedJson(IReadOnlyDictionary<string, int> skipped)
    {
        var node = new JsonObject();
        foreach (var (reason, count) in skipped.OrderBy(s => s.Key, StringComparer.Ordinal)) node[reason] = count;
        return node;
    }

    private static string Describe(string reason) => reason switch
    {
        AgentSkipReasons.Secret => "secret-like",
        AgentSkipReasons.TooLarge => "too large",
        AgentSkipReasons.Placeholder => "cloud placeholders",
        AgentSkipReasons.Locked => "locked (retrying)",
        _ => reason,
    };

    internal static string Bytes(long bytes) => bytes switch
    {
        >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB",
        >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
        >= 1L << 10 => (bytes / (double)(1L << 10)).ToString("0.0", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString(CultureInfo.InvariantCulture) + " B",
    };

    private static string Fit(string text, int width) => (text.Length < width - 1 ? text : text[..(width - 2)] + "…").PadRight(width);

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];
}
