// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>A UI provider that reads the links of the project it is shown for (plugin API 1.8).</summary>
internal sealed class ProjectLinksUiProvider() : TestExtension("project-links"), IUiContributionProvider
{
    public IReadOnlyList<PluginProjectLink> AvailabilityLinks { get; private set; } = [];
    public UiRequest? LastAvailabilityRequest { get; private set; }
    public UiRequest? LastRenderRequest { get; private set; }

    public IReadOnlyList<UiContribution> GetContributions() =>
    [
        new("links", UiContributionKinds.Page, "Project links"),
        new("section", UiContributionKinds.Section, "Links of the project") { Slot = UiSlots.Project },
    ];

    public async Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken)
    {
        this.LastAvailabilityRequest = request;
        this.AvailabilityLinks = await request.GetProjectLinksAsync(cancellationToken);
        return UiAvailability.All;
    }

    public async Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken)
    {
        this.LastRenderRequest = request;
        // Rewriting descriptive request properties cannot select the links of another project.
        var links = await (request with { ProjectId = "pl-other" }).GetProjectLinksAsync(cancellationToken);
        return new UiContent([new UiTable("Links", ["Project", "Kind", "Direction"],
            links.Select(l => (IReadOnlyList<string>)[l.ProjectId, l.Kind.ToString(), l.Direction.ToString()]).ToList())]);
    }
}
