// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Agent.Tray;

namespace ContextIndex.Cli.Tray;

/// <summary>The menu of the host's tray icon: the server's state, start, stop, the dashboard, the setup token and hide.</summary>
public sealed class HostTrayMenu(IHostControl host, HostTrayStrings strings) : ITrayIconMenu
{
    private enum Choice
    {
        None,
        Start,
        Stop,
        Dashboard,
        Token,
        Hide,
    }

    private List<Choice> choices = [];

    public string Title => strings.Format("title", strings[StateKey(host.Snapshot.State)]);

    public bool RightToLeft => strings.RightToLeft;

    public bool Hidden { get; private set; }

    public IReadOnlyList<TrayLine> Lines()
    {
        var snapshot = host.Snapshot;
        var lines = new List<TrayLine>();
        var list = new List<Choice>();
        void Add(string text, Choice choice = Choice.None)
        {
            lines.Add(new TrayLine(text, choice != Choice.None));
            list.Add(choice);
        }

        Add(strings[StateKey(snapshot.State)]);
        if (snapshot.Health is { } health && snapshot.State is HostState.Running or HostState.External)
            Add(strings.Format("health", strings[health switch { "healthy" => "healthHealthy", "degraded" => "healthDegraded", _ => "healthUnhealthy" }]));
        Add(strings.Format("address", new Uri(snapshot.Url).Authority));
        Add("");
        if (snapshot.State is HostState.Running or HostState.Starting) Add(strings["stop"], Choice.Stop);
        else if (snapshot.State is HostState.Stopped or HostState.Failed) Add(strings["start"], Choice.Start);
        if (snapshot.State is HostState.Running or HostState.External) Add(strings["dashboard"], Choice.Dashboard);
        if (snapshot.SetupToken is not null) Add(strings["showToken"], Choice.Token);
        Add("");
        Add(strings["hide"], Choice.Hide);
        choices = list;
        return lines;
    }

    public void Choose(int index)
    {
        switch (index >= 0 && index < choices.Count ? choices[index] : Choice.None)
        {
            case Choice.Start: host.Start(); break;
            case Choice.Stop: host.Stop(); break;
            case Choice.Dashboard: host.OpenDashboard(); break;
            case Choice.Token: host.ShowSetupToken(); break;
            case Choice.Hide: Hidden = true; break;
        }
    }

    private static string StateKey(HostState state) => "status" + state;
}
