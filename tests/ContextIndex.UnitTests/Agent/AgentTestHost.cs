// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Security;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// One OS user's agent in a temporary directory (<c>CONTEXTINDEX_AGENT_HOME</c>) talking to a <see cref="FakeAgentServer"/>; runs commands
/// in-process and captures their output. Construct it synchronously in the test method, so the HTTP hook flows into the test's awaits.
/// </summary>
internal sealed class AgentTestHost : IDisposable
{
    public AgentTestHost(FakeAgentServer? server = null)
    {
        Server = server ?? new FakeAgentServer();
        Home = Path.Combine(Path.GetTempPath(), "ci-agent-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Home);
        Folder = Path.Combine(Home, "work", "shop");
        Directory.CreateDirectory(Folder);
        Variables[AgentPaths.HomeVariable] = Path.Combine(Home, "agent");
        AgentHttp.HandlerFactory = () => Server;
        ContextIndex.Agent.Sync.SyncEngine.DefaultDelay = (_, _) => Task.CompletedTask;
    }

    public FakeAgentServer Server { get; }

    /// <summary>The temporary root (deleted at the end).</summary>
    public string Home { get; }

    /// <summary>A folder to sync.</summary>
    public string Folder { get; }

    public Dictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);

    public AgentPaths Paths => AgentPaths.ForCurrentUser(Environment);

    public string? Environment(string name) => Variables.GetValueOrDefault(name);

    public void Write(string relative, string content)
    {
        var path = Path.Combine(Folder, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public async Task<(int Exit, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await AgentApplication.RunAsync(args, output, error, new StringReader(""), inputRedirected: true, environment: Environment,
            cancellationToken: TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Runs a command as if typed in a terminal, with <paramref name="input"/> as what the user types.</summary>
    public async Task<(int Exit, string Output, string Error)> RunInTerminalAsync(string input, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await AgentApplication.RunAsync(args, output, error, new StringReader(input), inputRedirected: false, environment: Environment,
            cancellationToken: TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Enrolls and adds <see cref="Folder"/>; fails the test when either does not succeed.</summary>
    public async Task EnrollAndAddAsync()
    {
        var enroll = await RunAsync("enroll", "https://agent.test", "--code", FakeAgentServer.ValidCode, "--name", "TEST-PC");
        Assert.True(enroll.Exit == 0, enroll.Error);
        var add = await RunAsync("add", Folder);
        Assert.True(add.Exit == 0, add.Error);
    }

    /// <summary>A workspace for direct library use (the same files as the commands use).</summary>
    public AgentWorkspace Workspace()
    {
        var paths = Paths;
        return new AgentWorkspace(paths, AgentConfiguration.Load(paths, null, Environment), DeviceTokenStore.ForCurrentUser(paths), AgentLog.None);
    }

    /// <summary>The single source on the server.</summary>
    public FakeAgentServer.Source Source => Server.Sources.Values.Single();

    public void Dispose()
    {
        AgentHttp.HandlerFactory = null;
        ContextIndex.Agent.Sync.SyncEngine.DefaultDelay = null;
        try { Directory.Delete(Home, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
