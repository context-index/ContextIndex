// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Xml.Linq;
using ContextIndex.Agent;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The macOS managed preferences (MDM profiles) of the client agent and the sample profile in <c>contrib/mdm</c>.</summary>
public sealed class AgentManagedPreferencesTests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "ci-agent-mdm-" + Guid.NewGuid().ToString("N")[..12]);
    private readonly Dictionary<string, string> variables = new(StringComparer.Ordinal);

    public AgentManagedPreferencesTests() => variables[AgentPaths.HomeVariable] = home;

    private AgentPaths Paths => AgentPaths.ForCurrentUser(variables.GetValueOrDefault);

    public void Dispose()
    {
        if (Directory.Exists(home)) Directory.Delete(home, recursive: true);
    }

    [Fact]
    public void The_device_file_comes_first_and_the_user_file_overrides_it()
    {
        Assert.Equal(["/Library/Managed Preferences/com.contextindex.agent.plist", "/Library/Managed Preferences/jane/com.contextindex.agent.plist"],
            AgentManagedPreferences.Files("jane").Select(f => f.Replace('\\', '/')));
        Assert.Single(AgentManagedPreferences.Files("../etc"));
        Assert.Single(AgentManagedPreferences.Files(null));
    }

    [Fact]
    public void Settings_use_the_agent_json_names_and_skip_the_profile_keys()
    {
        var problems = new List<string>();
        var values = AgentManagedPreferences.Parse("""
            { "PayloadUUID": "x", "PayloadType": "com.contextindex.agent", "server": "https://mdm.example", "locked": false,
              "tls": { "extraRootCertificate": "/Library/ca.pem" }, "extraExcludePatterns": ["*.log", "tmp/"], "unknownKey": 1 }
            """, "profile", problems);

        Assert.Equal("https://mdm.example", values["server"]);
        Assert.Equal("/Library/ca.pem", values["tls.extraRootCertificate"]);
        Assert.Equal("*.log;tmp/", values["extraExcludePatterns"]);
        Assert.DoesNotContain(values.Keys, k => k.StartsWith("Payload", StringComparison.Ordinal) || k == "locked");
        Assert.Equal(["profile: unknown setting 'unknownKey'."], problems);
    }

    [Fact]
    public void Managed_preferences_win_over_every_other_source_like_a_locked_machine_configuration()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Paths.MachineConfigFile)!);
        File.WriteAllText(Paths.MachineConfigFile, """{ "server": "https://machine.example", "extraExcludePatterns": ["machine/"] }""");
        File.WriteAllText(Paths.UserConfigFile, """{ "proxy": "http://user:3128" }""");
        variables["CONTEXTINDEX_AGENT_SERVER"] = "https://environment.example";
        var managed = new Dictionary<string, string> { ["server"] = "https://mdm.example", ["extraExcludePatterns"] = "mdm/" };
        var options = new Dictionary<string, string> { [AgentSettingKey.Server.Name] = "https://option.example" };

        var effective = AgentConfiguration.Load(Paths, options, variables.GetValueOrDefault, managedPreferences: managed);

        Assert.Empty(effective.Problems);
        Assert.Equal("https://mdm.example", effective.Settings.Server);
        Assert.Equal(AgentSettingSources.Policy, effective.Sources["server"]);
        Assert.Equal("http://user:3128", effective.Settings.Proxy);
        Assert.Equal(["machine/", "mdm/"], effective.Settings.ExtraExcludePatterns);
    }

    [Fact]
    public void A_file_that_cannot_be_converted_is_reported_and_ignored()
    {
        var problems = new List<string>();
        var values = AgentManagedPreferences.Parse("not json", "/Library/Managed Preferences/com.contextindex.agent.plist", problems);
        Assert.Empty(values);
        Assert.Single(problems);
        Assert.Empty(AgentManagedPreferences.Read("jane", problems, _ => throw new InvalidOperationException("never called for missing files")));
    }

    [Fact]
    public void Paths_below_the_agent_home_never_read_the_managed_preferences()
    {
        Assert.False(AgentManagedPreferences.AppliesTo(Paths));
    }

    /// <summary>The sample profile is a valid property list whose settings payload is the agent's domain with known settings only.</summary>
    [Fact]
    public void The_sample_profile_sets_known_settings_of_the_agent_domain()
    {
        var file = Path.Combine(RepositoryRoot(), "contrib", "mdm", "com.contextindex.agent.mobileconfig");
        using var reader = System.Xml.XmlReader.Create(file, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        var plist = XDocument.Load(reader).Root!;
        Assert.Equal("plist", plist.Name.LocalName);
        var profile = Dict(plist.Element("dict")!);
        Assert.Equal("Configuration", profile["PayloadType"].Value);
        var payloads = profile["PayloadContent"].Elements("dict").Select(Dict).ToList();
        var settings = Assert.Single(payloads, p => p["PayloadType"].Value == AgentManagedPreferences.Domain);
        var uuids = payloads.Select(p => p["PayloadUUID"].Value).Append(profile["PayloadUUID"].Value).ToList();
        Assert.All(uuids, u => Assert.True(Guid.TryParse(u, out _), u));
        Assert.Equal(uuids.Count, uuids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var names = settings.Keys.Where(k => !k.StartsWith("Payload", StringComparison.Ordinal)).ToList();
        Assert.Contains("server", names);
        Assert.All(names, n => Assert.True(AgentSettingKey.All.Any(k => k.Name == n || k.Name.StartsWith(n + ".", StringComparison.Ordinal)), n));
    }

    private static Dictionary<string, XElement> Dict(XElement dict)
    {
        var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
        var items = dict.Elements().ToList();
        for (var i = 0; i + 1 < items.Count; i += 2)
        {
            Assert.Equal("key", items[i].Name.LocalName);
            result[items[i].Value] = items[i + 1];
        }
        return result;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
