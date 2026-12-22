// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Core.Plugins;

namespace ContextIndex.UnitTests.Versioning;

/// <summary>
/// The generic extension points of plugin API 1.3 in the manifest: every point is a known capability of revision 1.3, older revisions refuse
/// it, the contracts map to their points and the revision constants agree.
/// </summary>
public sealed class ExtensionPointManifestTests
{
    private static PluginManifest Manifest(string capabilities, int minor) =>
        PluginManifestReader.Parse(Encoding.UTF8.GetBytes($$"""
            {
              "schemaVersion": 1, "id": "acme.premium", "name": "Premium", "version": "1.0.0", "publisher": { "name": "Acme" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": {{minor}}, "host": { "minVersion": "0.1.0" }, "capabilities": [{{capabilities}}]
            }
            """), out _)!;

    [Fact]
    public void Every_extension_point_is_a_capability_of_plugin_api_1_3()
    {
        Assert.Equal(PluginApiRevisions.Current, PluginSdk.ApiMinorVersion);
        Assert.Equal(3, PluginApiRevisions.ExtensionPoints);
        // 1.4 stays reserved for repository connectors (no capability has it); 1.5 is attachments; 1.6 is one revision for the search reranker,
        // the data store, the declared permissions, the UI contributions and the token analytics; 1.7 adds relation target projects, the
        // conditional data delete and the live project state of UI callbacks; 1.8 adds the key lookup in linked projects and the project links
        // for analyzers and UI callbacks; 1.9 adds the Git mode ClientSync (no new capability); 1.10, the current revision, adds chat attachments.
        Assert.Equal(5, PluginApiRevisions.Attachments);
        Assert.Equal(6, PluginApiRevisions.SearchReranker);
        Assert.Equal(PluginApiRevisions.SearchReranker, PluginApiRevisions.DataStore);
        Assert.Equal(PluginApiRevisions.SearchReranker, PluginApiRevisions.Permissions);
        Assert.Equal(10, PluginApiRevisions.Current);
        Assert.Equal(PluginApiRevisions.Current, PluginApiRevisions.ChatAttachments);
        Assert.Equal(9, PluginApiRevisions.ClientSyncGitMode);
        Assert.Equal(7, PluginApiRevisions.ExplicitRelationTargetProject);
        Assert.Equal(7, PluginApiRevisions.ConditionalDataDelete);
        Assert.Equal(7, PluginApiRevisions.UiLiveProjectState);
        Assert.Equal(8, PluginApiRevisions.LinkedProjectKeyLookup);
        Assert.Equal(8, PluginApiRevisions.ProjectLinks);
        Assert.True(PluginApiRevisions.SearchReranker < PluginApiRevisions.Current);
        Assert.DoesNotContain(PluginCapabilities.Known, c => PluginCapabilities.RevisionOf(c) == PluginApiRevisions.ClientSyncGitMode);
        Assert.True(PluginApiRevisions.Attachments < PluginApiRevisions.Permissions);
        Assert.Equal(PluginApiRevisions.SearchReranker, PluginApiRevisions.UiContributions);
        Assert.Equal(PluginApiRevisions.SearchReranker, PluginApiRevisions.TokenAnalytics);
        Assert.True(PluginApiRevisions.RepositoryConnectors < PluginApiRevisions.Attachments);
        Assert.DoesNotContain(PluginCapabilities.Known, c => PluginCapabilities.RevisionOf(c) == PluginApiRevisions.RepositoryConnectors);
        foreach (var capability in new[] { PluginCapabilities.BinaryAnalyzer, PluginCapabilities.AttachmentText })
        {
            Assert.Equal(PluginApiRevisions.Attachments, PluginCapabilities.RevisionOf(capability));
            Assert.False(PluginCapabilities.RequiresRestart(capability));
            Assert.Empty(PluginManifestReader.Validate(Manifest($"\"content-analyzer\", \"{capability}\"", 5)));
            Assert.Contains(PluginManifestReader.Validate(Manifest($"\"content-analyzer\", \"{capability}\"", 4)), e => e.Contains("needs plugin API 1.5", StringComparison.Ordinal));
        }
        // 11 of the first release of plugin API 1.3, plus npu-acceleration (NPU plugins) and top-bar-indicators (GPU usage in
        // the top bar); search-reranker, ui-contributions and notification-types came with 1.6, chat-attachments with 1.10.
        Assert.Equal(17, PluginExtensionPoints.All.Count);
        var attachments = PluginExtensionPoints.Find(PluginExtensionPoints.ChatAttachments)!;
        Assert.Equal(ExtensionCardinality.Multiple, attachments.Cardinality);
        Assert.True(attachments.AllowsFeature(["chat-images"]));
        Assert.True(attachments.AllowsFeature(["chat-files"]));
        Assert.False(attachments.AllowsFeature(["branding"]));
        Assert.Empty(PluginManifestReader.Validate(Manifest("\"chat-attachments\"", 10)));
        Assert.Contains(PluginManifestReader.Validate(Manifest("\"chat-attachments\"", 9)), e => e.Contains("needs plugin API 1.10", StringComparison.Ordinal));
        Assert.Equal(PluginExtensionPoints.All.Count, PluginExtensionPoints.All.Select(p => p.Name).Distinct().Count());
        var reranker = PluginExtensionPoints.Find(PluginExtensionPoints.SearchReranker)!;
        Assert.Equal(PluginApiRevisions.SearchReranker, PluginCapabilities.RevisionOf(reranker.Name));
        Assert.True(reranker.ProjectScoped);
        Assert.Equal(ExtensionCardinality.Single, reranker.Cardinality);
        Assert.Empty(PluginManifestReader.Validate(Manifest($"\"{reranker.Name}\"", 6)));
        Assert.Contains(PluginManifestReader.Validate(Manifest($"\"{reranker.Name}\"", 5)), e => e.Contains("needs plugin API 1.6", StringComparison.Ordinal));
        Assert.Equal(PluginApiRevisions.UiContributions, PluginCapabilities.RevisionOf(PluginExtensionPoints.UiContributions));
        // notification-types is a point of plugin API 1.6 as well; any usable licence allows it.
        Assert.Equal(PluginApiRevisions.NotificationTypes, PluginCapabilities.RevisionOf(PluginExtensionPoints.NotificationTypes));
        Assert.True(PluginExtensionPoints.Find(PluginExtensionPoints.NotificationTypes)!.AllowsFeature(["anything"]));
        Assert.Empty(PluginManifestReader.Validate(Manifest("\"notification-types\"", 6)));
        Assert.Contains(PluginManifestReader.Validate(Manifest("\"notification-types\"", 5)), e => e.Contains("needs plugin API 1.6", StringComparison.Ordinal));
        foreach (var point in PluginExtensionPoints.All.Where(p => p.Revision == PluginApiRevisions.ExtensionPoints))
        {
            Assert.True(PluginCapabilities.IsKnown(point.Name), point.Name);
            Assert.Equal(PluginApiRevisions.ExtensionPoints, PluginCapabilities.RevisionOf(point.Name));
            Assert.False(PluginCapabilities.RequiresRestart(point.Name));
            Assert.True(typeof(IPluginExtension).IsAssignableFrom(point.Contract), point.Name);
            Assert.False(string.IsNullOrWhiteSpace(point.LicenseFeature));
            Assert.Empty(PluginManifestReader.Validate(Manifest($"\"{point.Name}\"", 3)));
            Assert.Contains(PluginManifestReader.Validate(Manifest($"\"{point.Name}\"", 2)), e => e.Contains("needs plugin API 1.3", StringComparison.Ordinal));
        }
        // ui-contributions is a point of plugin API 1.6: a manifest needs pluginApiMinorVersion 6, and any usable licence allows it (the host asks the plugin).
        var ui = PluginExtensionPoints.Find(PluginExtensionPoints.UiContributions)!;
        Assert.Equal(PluginApiRevisions.UiContributions, PluginCapabilities.RevisionOf(ui.Name));
        Assert.Equal(typeof(IUiContributionProvider), ui.Contract);
        Assert.True(ui.AnyLicenseFeature);
        Assert.True(ui.AllowsFeature(["dark-mode"]));
        Assert.False(PluginExtensionPoints.Find(PluginExtensionPoints.TopBarIndicators)!.AllowsFeature(["dark-mode"]));
        // Several plugins contribute to the vector-search point: a licence of one of them lists its own feature only.
        var vectorSearch = PluginExtensionPoints.Find(PluginExtensionPoints.VectorSearch)!;
        Assert.True(vectorSearch.AllowsFeature(["qdrant-vector-search"]));
        Assert.True(vectorSearch.AllowsFeature(["gpu-vector-search"]));
        Assert.False(vectorSearch.AllowsFeature(["dark-mode"]));
        Assert.False(vectorSearch.AnyLicenseFeature);
        Assert.Empty(PluginManifestReader.Validate(Manifest("\"ui-contributions\"", 6)));
        Assert.Contains(PluginManifestReader.Validate(Manifest("\"ui-contributions\"", 5)), e => e.Contains("needs plugin API 1.6", StringComparison.Ordinal));
        Assert.Equal(["page", "section", "card", "top-bar", "settings", "theme"], UiContributionKinds.All);
        Assert.All(UiContributionKinds.All, k => Assert.Equal(1, UiContributionKinds.Versions[k]));
        Assert.Equal(PluginApiRevisions.ModelPlacement, PluginCapabilities.RevisionOf(PluginCapabilities.ModelPlacement));
        Assert.Equal(0, PluginCapabilities.RevisionOf(PluginCapabilities.ContentAnalyzer));
        Assert.Contains(PluginManifestReader.Validate(Manifest("\"no-such-point\"", 3)), e => e.Contains("mcp-tools", StringComparison.Ordinal));
        Assert.Contains("needs plugin API 1.3", PluginManifestReader.CheckCompatibility(Manifest("\"mcp-tools\"", 3), Core.Versioning.SemanticVersion.Parse("1.0.0"),
            false, 1, 2), StringComparison.Ordinal);
    }

    [Fact]
    public void A_contribution_is_filed_under_every_point_whose_contract_it_implements()
    {
        Assert.Equal([PluginExtensionPoints.McpTools, PluginExtensionPoints.SavingsReport], PluginExtensionPoints.Of(new Both()).Select(p => p.Name));
        Assert.Empty(PluginExtensionPoints.Of(new Neither()));
        Assert.True(PluginExtensionPoints.IsValidExtensionId("write-tools"));
        Assert.True(PluginExtensionPoints.IsValidExtensionId("gpu/ann.v2"));
        Assert.False(PluginExtensionPoints.IsValidExtensionId("Write Tools"));
        Assert.Equal("acme.premium/write-tools", PluginExtensionPoints.ContributionKey("acme.premium", "write-tools"));
        Assert.True(McpToolDefinition.IsValidName("create_project"));
        Assert.False(McpToolDefinition.IsValidName("Create-Project"));
    }

    private sealed class Neither : IPluginExtension
    {
        public string Id => "neither";
        public string DisplayName => "Neither";
    }

    private sealed class Both : IMcpToolProvider, ISavingsReportProvider
    {
        public string Id => "both";
        public string DisplayName => "Both";
        public IReadOnlyList<McpToolDefinition> Tools => [];
        public Task<McpToolOutcome> InvokeAsync(McpToolCall call, CancellationToken cancellationToken) => Task.FromResult(McpToolOutcome.Failure("no"));
        public Task OnFactsAsync(IReadOnlyList<SavingsFact> facts, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
