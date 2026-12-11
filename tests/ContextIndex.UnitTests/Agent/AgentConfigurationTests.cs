// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Agent;

namespace ContextIndex.UnitTests.Agent;

public sealed class AgentConfigurationTests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "ci-agent-config-" + Guid.NewGuid().ToString("N")[..12]);
    private readonly Dictionary<string, string> variables = new(StringComparer.Ordinal);

    public AgentConfigurationTests() => variables[AgentPaths.HomeVariable] = home;

    private AgentPaths Paths => AgentPaths.ForCurrentUser(variables.GetValueOrDefault);

    private void WriteConfig(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    [Fact]
    public void Each_source_overrides_the_ones_below_it()
    {
        WriteConfig(Paths.MachineConfigFile, """{ "server": "https://machine.example", "deviceName": "machine", "proxy": "http://machine:3128", "debounceSeconds": 30 }""");
        WriteConfig(Paths.UserConfigFile, """{ "deviceName": "user", "proxy": "http://user:3128", "tls": { "extraRootCertificate": "/user/ca.pem" } }""");
        variables["CONTEXTINDEX_AGENT_PROXY"] = "http://environment:3128";
        variables["CONTEXTINDEX_AGENT_EXTRA_ROOT_CERTIFICATE"] = "/environment/ca.pem";
        var options = new Dictionary<string, string> { [AgentSettingKey.ExtraRootCertificate.Name] = "/option/ca.pem" };

        var effective = AgentConfiguration.Load(Paths, options, variables.GetValueOrDefault);

        Assert.Empty(effective.Problems);
        Assert.Equal("https://machine.example", effective.Settings.Server);
        Assert.Equal("user", effective.Settings.DeviceName);
        Assert.Equal("http://environment:3128", effective.Settings.Proxy);
        Assert.Equal("/option/ca.pem", effective.Settings.ExtraRootCertificate);
        Assert.Equal(30, effective.Settings.DebounceSeconds);
        Assert.Equal(360, effective.Settings.RescanMinutes);
        Assert.Equal(AgentSettingSources.Machine, effective.Sources["server"]);
        Assert.Equal(AgentSettingSources.User, effective.Sources["deviceName"]);
        Assert.Equal(AgentSettingSources.Environment, effective.Sources["proxy"]);
        Assert.Equal(AgentSettingSources.Option, effective.Sources["tls.extraRootCertificate"]);
        Assert.Equal(AgentSettingSources.Default, effective.Sources["rescanMinutes"]);
    }

    [Fact]
    public void A_locked_machine_configuration_wins_over_everything_and_lists_are_combined()
    {
        WriteConfig(Paths.MachineConfigFile, """{ "locked": true, "proxy": "http://policy:3128", "extraExcludePatterns": ["secret/"] }""");
        WriteConfig(Paths.UserConfigFile, """{ "proxy": "http://user:3128", "extraExcludePatterns": ["*.log"] }""");
        variables["CONTEXTINDEX_AGENT_EXTRA_EXCLUDE"] = "tmp/;*.bak";
        var options = new Dictionary<string, string> { [AgentSettingKey.Proxy.Name] = "http://option:3128" };

        var effective = AgentConfiguration.Load(Paths, options, variables.GetValueOrDefault);

        Assert.Equal("http://policy:3128", effective.Settings.Proxy);
        Assert.Equal(AgentSettingSources.Policy, effective.Sources["proxy"]);
        Assert.Equal(["*.log", "tmp/", "*.bak", "secret/"], effective.Settings.ExtraExcludePatterns);
        // The locked file counts as policy only, also for lists.
        Assert.Equal("user+environment+policy", effective.Sources["extraExcludePatterns"]);
    }

    [Fact]
    public void Invalid_values_and_files_are_reported_and_ignored()
    {
        WriteConfig(Paths.MachineConfigFile, "{ not json");
        WriteConfig(Paths.UserConfigFile, """{ "server": "ftp://x", "debounceSeconds": 0, "unknown": 1, "proxy": "http://user:pw@proxy:8080" }""");
        var effective = AgentConfiguration.Load(Paths, null, variables.GetValueOrDefault);
        Assert.Null(effective.Settings.Server);
        Assert.Null(effective.Settings.Proxy);
        Assert.Equal(10, effective.Settings.DebounceSeconds);
        Assert.Equal(5, effective.Problems.Count);
    }

    [Fact]
    public void Update_sets_and_removes_settings_and_keeps_the_rest()
    {
        WriteConfig(Paths.UserConfigFile, """{ "deviceName": "laptop", "custom": { "kept": true } }""");
        AgentConfiguration.Update(Paths.UserConfigFile,
            new Dictionary<AgentSettingKey, string>
            {
                [AgentSettingKey.Server] = "https://ci.example", [AgentSettingKey.ExtraRootCertificate] = "/ca.pem",
                [AgentSettingKey.ExtraExcludePatterns] = "a/;b/", [AgentSettingKey.HeartbeatMinutes] = "5",
            },
            [AgentSettingKey.DeviceName]);
        var json = JsonNode.Parse(File.ReadAllText(Paths.UserConfigFile))!;
        Assert.Equal("https://ci.example", (string?)json["server"]);
        Assert.Equal("/ca.pem", (string?)json["tls"]!["extraRootCertificate"]);
        Assert.Equal(2, json["extraExcludePatterns"]!.AsArray().Count);
        Assert.Equal(5, (int)json["heartbeatMinutes"]!);
        Assert.Null(json["deviceName"]);
        Assert.True((bool)json["custom"]!["kept"]!);
        var effective = AgentConfiguration.Load(Paths, null, variables.GetValueOrDefault);
        Assert.Equal(5, effective.Settings.HeartbeatMinutes);
    }

    [Fact]
    public void The_paths_follow_the_conventions_of_each_operating_system()
    {
        var home = AgentPaths.ForCurrentUser(name => name == AgentPaths.HomeVariable ? "/portable" : null);
        Assert.EndsWith(Path.Combine("portable", "agent.json"), home.UserConfigFile, StringComparison.Ordinal);
        Assert.EndsWith(Path.Combine("portable", "machine", "agent.json"), home.MachineConfigFile, StringComparison.Ordinal);
        if (OperatingSystem.IsWindows())
        {
            var paths = AgentPaths.ForCurrentUser(name => name switch
            {
                "ProgramData" => @"C:\ProgramData", "APPDATA" => @"C:\Users\jane\AppData\Roaming", "LOCALAPPDATA" => @"C:\Users\jane\AppData\Local", _ => null,
            });
            Assert.Equal(@"C:\ProgramData\ContextIndex Agent\agent.json", paths.MachineConfigFile);
            Assert.Equal(@"C:\Users\jane\AppData\Roaming\ContextIndex Agent\agent.json", paths.UserConfigFile);
            Assert.Equal(@"C:\Users\jane\AppData\Local\ContextIndex Agent\state.db", paths.StateDatabase);
            Assert.Equal(@"C:\Users\jane\AppData\Local\ContextIndex Agent\logs", paths.LogDirectory);
        }
        else if (OperatingSystem.IsMacOS())
        {
            var paths = AgentPaths.ForCurrentUser(name => name == "HOME" ? "/Users/jane" : null);
            Assert.Equal("/Library/Application Support/ContextIndex Agent/agent.json", paths.MachineConfigFile);
            Assert.Equal("/Users/jane/Library/Application Support/ContextIndex Agent/agent.json", paths.UserConfigFile);
            Assert.Equal("/Users/jane/Library/Logs/ContextIndex Agent", paths.LogDirectory);
        }
        else
        {
            var paths = AgentPaths.ForCurrentUser(name => name switch { "HOME" => "/home/jane", "XDG_STATE_HOME" => "/state", _ => null });
            Assert.Equal("/etc/contextindex-agent/agent.json", paths.MachineConfigFile);
            Assert.Equal("/home/jane/.config/contextindex-agent/agent.json", paths.UserConfigFile);
            Assert.Equal("/state/contextindex-agent/state.db", paths.StateDatabase);
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(home, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
