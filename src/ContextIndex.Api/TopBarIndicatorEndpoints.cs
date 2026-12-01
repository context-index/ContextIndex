// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The figures plugins add to the top bar (extension point <c>top-bar-indicators</c>) and the caller's own settings of them, under
/// <c>/api/v1/admin/top-bar</c>: administrators only, like the resource indicator they stand next to. Settings changes are audited.
/// </summary>
public static class TopBarIndicatorEndpoints
{
    public static IEndpointRouteBuilder MapTopBarIndicators(this IEndpointRouteBuilder app)
    {
        Documentation.ApiRequestExamples.Register(typeof(TopBarSettingsRequest),
        [
            new("default", "Show the default GPU", new TopBarSettingsRequest("contextindex.gpu-top-bar/gpu-usage",
                new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["default"] })),
            new("selected", "Show two chosen GPUs", new TopBarSettingsRequest("contextindex.gpu-top-bar/gpu-usage",
                new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["selected"], ["devices"] = ["3f9a1c0b7d2e", "a0b1c2d3e4f5"] })),
            new("none", "Show no GPU", new TopBarSettingsRequest("contextindex.gpu-top-bar/gpu-usage",
                new Dictionary<string, IReadOnlyList<string>> { ["show"] = ["none"] })),
        ]);
        var admin = app.MapGroup("/api/v1/admin/top-bar").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Administration").WithProblemResponses();

        admin.MapGet("", async (HttpContext http, ITopBarIndicators topBar) => Results.Ok(await topBar.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The figures plugins add to the top bar for the caller (extension point top-bar-indicators), with the built-in figures they replace.")
            .WithDescription("Empty without a selected, licensed contribution. A contribution that refuses (no licence), fails or is too slow is left out.")
            .Produces<TopBarIndicatorsView>();
        admin.MapGet("/settings", async (HttpContext http, ITopBarIndicators topBar, [FromQuery] string key) =>
                Results.Ok(await topBar.GetSettingsAsync(await http.GetAccessScopeAsync(), key, http.RequestAborted)))
            .WithSummary("The caller's settings of a top-bar contribution: the form with its fields, options and current values.")
            .WithDescription("key is '<plugin id>/<extension id>' (GET /api/v1/admin/top-bar). 404 when the contribution is not in use.")
            .Produces<TopBarSettingsView>();
        admin.MapPut("/settings", async (HttpContext http, ITopBarIndicators topBar, TopBarSettingsRequest request) =>
                Results.Ok(await topBar.SaveSettingsAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("top-bar.settings-changed")
            .WithSummary("Change the caller's settings of a top-bar contribution (only values its form offers; fields left out keep their values).")
            .Produces<TopBarSettingsView>();
        return app;
    }
}
