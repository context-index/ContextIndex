// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Agent;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// The Group Policy template of the agent (ticket P2-02, <c>contrib/policies</c>): every policy writes a setting the agent reads from
/// <see cref="AgentRegistrySettings.PolicyKey"/> with the setting's own name and range, and every language file defines every text and
/// presentation the template uses (in the nine languages of the product).
/// </summary>
public sealed partial class AgentPolicyTemplateTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions";
    private static readonly string[] Languages = ["en-US", "de-DE", "fr-FR", "es-ES", "it-IT", "pt-PT", "tr-TR", "el-GR", "ar-SA"];

    [Fact]
    public void Every_policy_writes_a_setting_of_the_agent_below_its_policy_key_with_the_agents_range()
    {
        var admx = XDocument.Load(Path.Combine(PoliciesDirectory(), "ContextIndexAgent.admx"));
        var policies = admx.Descendants(Ns + "policy").ToList();
        Assert.NotEmpty(policies);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var policy in policies)
        {
            Assert.Equal("Machine", (string?)policy.Attribute("class"));
            Assert.Equal(AgentRegistrySettings.PolicyKey, (string?)policy.Attribute("key"), ignoreCase: true);
            foreach (var element in policy.Element(Ns + "elements")!.Elements())
            {
                AgentSettingKey key;
                if (element.Name == Ns + "list")
                {
                    var listKey = (string)element.Attribute("key")!;
                    key = Assert.Single(AgentSettingKey.All, k => k.IsList && string.Equals(listKey, AgentRegistrySettings.PolicyKey + @"\" + k.Name, StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    var valueName = (string)element.Attribute("valueName")!;
                    key = Assert.Single(AgentSettingKey.All, k => k.Name == valueName);
                    Assert.False(key.IsList);
                }
                Assert.True(written.Add(key.Name), $"{key.Name} is written by two policies");
                if (element.Name == Ns + "decimal")
                {
                    var min = (int)element.Attribute("minValue")!;
                    var max = (int)element.Attribute("maxValue")!;
                    Assert.Null(AgentConfiguration.Validate(key, min.ToString(CultureInfo.InvariantCulture)));
                    Assert.Null(AgentConfiguration.Validate(key, max.ToString(CultureInfo.InvariantCulture)));
                    Assert.NotNull(AgentConfiguration.Validate(key, (min - 1).ToString(CultureInfo.InvariantCulture)));
                    Assert.NotNull(AgentConfiguration.Validate(key, (max + 1).ToString(CultureInfo.InvariantCulture)));
                }
            }
        }
        // Every setting an administrator sets for the whole computer (the device name is per computer: the installer's DEVICE_NAME).
        Assert.Equal(AgentSettingKey.All.Where(k => k != AgentSettingKey.DeviceName).Select(k => k.Name).Order(), written.Order());
    }

    [Fact]
    public void Every_language_defines_every_text_and_presentation_of_the_template()
    {
        var directory = PoliciesDirectory();
        var admxText = File.ReadAllText(Path.Combine(directory, "ContextIndexAgent.admx"));
        var strings = StringReference().Matches(admxText).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var presentations = PresentationReference().Matches(admxText).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var admx = XDocument.Parse(admxText);
        var elementIds = admx.Descendants(Ns + "elements").Elements().Select(e => (string)e.Attribute("id")!).ToHashSet(StringComparer.Ordinal);
        var defaults = new AgentSettings();

        Assert.Equal(Languages.Order(), Directory.GetDirectories(directory).Select(Path.GetFileName).Order()!);
        foreach (var language in Languages)
        {
            var adml = XDocument.Load(Path.Combine(directory, language, "ContextIndexAgent.adml"));
            var defined = adml.Descendants(Ns + "string").ToDictionary(s => (string)s.Attribute("id")!, s => s.Value);
            Assert.Equal(strings.Order(), defined.Keys.Order());
            Assert.All(defined, d => Assert.False(string.IsNullOrWhiteSpace(d.Value), $"{language}: {d.Key} is empty"));
            var shown = adml.Descendants(Ns + "presentation").ToList();
            Assert.Equal(presentations.Order(), shown.Select(p => (string)p.Attribute("id")!).Order());
            Assert.Equal(elementIds.Order(), shown.SelectMany(p => p.Elements()).Select(e => (string)e.Attribute("refId")!).Order());
            foreach (var box in adml.Descendants(Ns + "decimalTextBox"))
            {
                var expected = (string)box.Attribute("refId")! switch
                {
                    "DebounceSeconds" => defaults.DebounceSeconds,
                    "RescanMinutes" => defaults.RescanMinutes,
                    _ => defaults.HeartbeatMinutes,
                };
                Assert.Equal(expected, (int)box.Attribute("defaultValue")!);
            }
            if (language != "en-US")
                Assert.NotEqual(XDocument.Load(Path.Combine(directory, "en-US", "ContextIndexAgent.adml")).Descendants(Ns + "string").First(s => (string)s.Attribute("id")! == "Server_Help").Value,
                    defined["Server_Help"]);
        }
    }

    [GeneratedRegex(@"\$\(string\.([A-Za-z0-9_]+)\)")]
    private static partial Regex StringReference();

    [GeneratedRegex(@"\$\(presentation\.([A-Za-z0-9_]+)\)")]
    private static partial Regex PresentationReference();

    private static string PoliciesDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) directory = directory.Parent;
        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "contrib", "policies");
    }
}
