// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.Json;
using ContextIndex.Agent.State;
using ContextIndex.Agent.Tray;

namespace ContextIndex.Agent.Cli.Tray;

internal enum TrayAction { None, Connect, Pause, Resume, Dashboard, Hide }

/// <summary>One line of the tray menu: an empty text is a separator, <see cref="TrayAction.None"/> a status line.</summary>
internal sealed record TrayItem(string Text, TrayAction Action = TrayAction.None)
{
    public static readonly TrayItem Separator = new("");
}

/// <summary>The texts of the tray menu in the user's display language (<c>tray-strings.json</c>: English and the eight translations).</summary>
internal sealed class TrayStrings
{
    private readonly Dictionary<string, string> texts;
    private readonly Dictionary<string, string> english;

    public TrayStrings(CultureInfo culture)
    {
        var all = All();
        english = all["en"];
        var language = culture.TwoLetterISOLanguageName;
        texts = all.TryGetValue(language, out var found) ? found : english;
        RightToLeft = language == "ar";
    }

    public bool RightToLeft { get; }

    public string this[string key] => texts.GetValueOrDefault(key) ?? english[key];

    public string Format(string key, object value) => string.Format(CultureInfo.CurrentCulture, this[key], value);

    public static Dictionary<string, Dictionary<string, string>> All()
    {
        using var stream = typeof(TrayStrings).Assembly.GetManifestResourceStream("tray-strings.json")
                           ?? throw new InvalidOperationException("The embedded tray texts are missing.");
        using var document = JsonDocument.Parse(stream);
        // Read by hand: the trimmed executable has no reflection-based serialization.
        return document.RootElement.EnumerateObject().ToDictionary(l => l.Name, l => l.Value.EnumerateObject().ToDictionary(t => t.Name, t => t.Value.GetString()!));
    }
}

/// <summary>
/// What the tray shows and does, the same on every operating system: the status of this OS user's agent read from its state database, and
/// the actions connect (the browser approval), pause, resume, open the dashboard and hide. It never talks to the running agent: it reads
/// and writes the same state database, as <c>contextindex-agent status</c> and <c>pause</c> do.
/// </summary>
internal sealed class TrayMenu(AgentContext context, TrayStrings strings) : ITrayIconMenu
{
    private IReadOnlyList<TrayItem> last = [];
    private IReadOnlyList<TrayItem> shown = [];
    private Task? connecting;
    private string? userCode;
    private string? connectError;

    public const string Title = "ContextIndex Agent";

    string ITrayIconMenu.Title => Title;

    IReadOnlyList<TrayLine> ITrayIconMenu.Lines() => [.. (shown = Items()).Select(i => new TrayLine(i.Text, i.Action != TrayAction.None))];

    void ITrayIconMenu.Choose(int index) => Invoke(shown[index].Action);

    public bool Hidden { get; private set; }

    public bool RightToLeft => strings.RightToLeft;

    public IReadOnlyList<TrayItem> Items()
    {
        try
        {
            return last = Read();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            return last; // The agent writes or a logout deletes the state right now: the next refresh reads it again.
        }
    }

    public void Invoke(TrayAction action)
    {
        try
        {
            var paths = Paths();
            switch (action)
            {
                case TrayAction.Connect: Connect(paths); break;
                case TrayAction.Pause: SetPaused(paths, true); break;
                case TrayAction.Resume: SetPaused(paths, false); break;
                case TrayAction.Dashboard when Server(paths) is { } server:
                    AgentCommands.OpenBrowser(server.TrimEnd('/') + "/account/agent");
                    break;
                case TrayAction.Hide: Hidden = true; break;
            }
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or AgentException)
        {
            new AgentLog(Paths().LogDirectory).Warn($"Tray: {ex.Message}");
        }
    }

    /// <summary>The running browser approval, so that the tests can wait for it.</summary>
    internal Task Connecting => connecting ?? Task.CompletedTask;

    private AgentPaths Paths() => AgentPaths.ForCurrentUser(context.Environment);

    private static string? Server(AgentPaths paths)
    {
        if (!File.Exists(paths.StateDatabase) || !File.Exists(paths.TokenFile)) return null;
        using var state = AgentStateDb.Open(paths.StateDatabase);
        return state.GetMeta(AgentMeta.Server);
    }

    private string? ConfiguredServer(AgentPaths paths) =>
        AgentConfiguration.Load(paths, new Dictionary<string, string>(), context.Environment).Settings.Server;

    private static void SetPaused(AgentPaths paths, bool paused)
    {
        if (!File.Exists(paths.StateDatabase)) return;
        using var state = AgentStateDb.Open(paths.StateDatabase);
        foreach (var root in state.ListRoots()) state.SaveRoot(root with { Paused = paused });
    }

    // The same browser approval as `enroll --browser`, in this process: the menu shows the code that the user compares in the browser.
    private void Connect(AgentPaths paths)
    {
        if (connecting is { IsCompleted: false } || ConfiguredServer(paths) is not { } server) return;
        userCode = connectError = null;
        connecting = Task.Run(async () =>
        {
            AgentCommands.ConnectCodeShown = code => userCode = code;
            using var error = new StringWriter();
            var exit = await AgentApplication.RunAsync(["enroll", server, "--browser"], TextWriter.Null, error, TextReader.Null, inputRedirected: true,
                context.Environment, context.CancellationToken);
            if (exit != AgentExitCodes.Success) connectError = error.ToString().ReplaceLineEndings("\n").Split('\n')[0].Replace("error: ", "", StringComparison.Ordinal);
            userCode = null;
        });
    }

    private List<TrayItem> Read()
    {
        var paths = Paths();
        var items = new List<TrayItem>();
        using var state = File.Exists(paths.StateDatabase) ? AgentStateDb.Open(paths.StateDatabase) : null;
        if (state?.GetMeta(AgentMeta.Server) is not { } server || !File.Exists(paths.TokenFile))
        {
            items.Add(new(strings["notConnected"]));
            if (userCode is { } code) items.Add(new(strings.Format("approveCode", code)));
            else if (ConfiguredServer(paths) is not null) items.Add(new(strings["connect"], TrayAction.Connect));
            else items.Add(new(strings["runEnroll"]));
            if (connectError is { } error) items.Add(new(strings.Format("connectFailed", error)));
        }
        else
        {
            // The meter agent.tray.shown: the next handshake reports it, once per device.
            if (state.GetMeta(AgentMeta.TrayShown) is null) state.SetMeta(AgentMeta.TrayShown, "pending");
            items.Add(new(strings.Format("server", new Uri(server).Authority)));
            if (state.GetMeta(AgentMeta.AccountName) is { } account) items.Add(new(strings.Format("account", account)));
            if (!AgentBackground.IsRunning(paths)) items.Add(new(strings["notRunning"]));
            if (DateTimeOffset.TryParse(state.GetMeta(AgentMeta.OfflineSince), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var offline))
                items.Add(new(strings.Format("offlineSince", Time(offline))));
            var roots = state.ListRoots();
            if (roots.Count == 0) items.Add(new(strings["noFolders"]));
            else
            {
                items.Add(new(strings.Format("folders", roots.Count)));
                if (roots.All(r => r.Paused)) items.Add(new(strings["paused"]));
                var pending = roots.Sum(r => state.Counts(r.RootId).Pending);
                if (pending > 0) items.Add(new(strings.Format("pending", pending)));
                var problems = roots.Count(r => r.State is AgentRootStates.Error or AgentRootStates.TakenOver or AgentRootStates.Missing);
                if (problems > 0) items.Add(new(strings.Format("problems", problems)));
                items.Add(new(strings.Format("lastSync", roots.Max(r => r.LastSyncAt) is { } at ? Time(at) : strings["never"])));
            }
            items.Add(TrayItem.Separator);
            if (roots.Count > 0)
                items.Add(roots.All(r => r.Paused) ? new(strings["resume"], TrayAction.Resume) : new(strings["pause"], TrayAction.Pause));
            items.Add(new(strings["dashboard"], TrayAction.Dashboard));
        }
        items.Add(TrayItem.Separator);
        items.Add(new(strings["hide"], TrayAction.Hide));
        return items;
    }

    private static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}
