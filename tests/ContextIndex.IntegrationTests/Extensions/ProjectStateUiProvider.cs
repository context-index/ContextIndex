// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Plugins;

namespace ContextIndex.IntegrationTests.Extensions;

internal sealed class ProjectStateUiProvider() : TestExtension("project-state"), IUiContributionProvider
{
    public IReadOnlyList<UiProjectState> AvailabilityProjects { get; private set; } = [];
    public UiRequest? LastAvailabilityRequest { get; private set; }
    public UiRequest? LastRenderRequest { get; private set; }
    public Action? BeforeAvailabilityRead { get; set; }

    public IReadOnlyList<UiContribution> GetContributions() =>
    [
        new("projects", UiContributionKinds.Page, "Project state"),
        new("section", UiContributionKinds.Section, "Project state section") { Slot = UiSlots.Home },
    ];

    public async Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken)
    {
        this.LastAvailabilityRequest = request;
        this.BeforeAvailabilityRead?.Invoke();
        this.AvailabilityProjects = await request.GetProjectsAsync(cancellationToken);
        return new UiAvailability(this.AvailabilityProjects.Count > 0);
    }

    public async Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken)
    {
        this.LastRenderRequest = request;
        // Rewriting descriptive request properties cannot change the viewer used for the query.
        var projects = await (request with { UserId = "admin", IsAdministrator = true, ProjectId = "private" }).GetProjectsAsync(cancellationToken);
        return new UiContent([new UiTable("Live project state", ["ID", "Name", "Enabled", "Mode", "Last index", "State", "Documents"],
            projects.Select(p => (IReadOnlyList<string>)[p.Id, p.Name, p.Enabled.ToString(), p.IndexingMode.ToString(),
                p.LastSuccessfulIndexAt?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) ?? "never", p.IndexingState.ToString(),
                p.DocumentCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable"]).ToList())]);
    }
}
