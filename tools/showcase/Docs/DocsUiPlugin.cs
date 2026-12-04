// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A documentation stand-in for a plugin of the extension point <c>ui-contributions</c> (plugin API 1.6), named as an example: "Example
/// insights" with a page and its sidebar entry, a card and a section on the overview, a card on the operations dashboard that fails on purpose
/// (the error card), a top-bar item, a settings section on the Profile page and a theme in the theme switch. Its figures are fixed example
/// values. It is offered to the host only while <see cref="Enabled"/> is set (the captures of <c>plugin-ui/*</c>), so every other screenshot
/// shows ContextIndex without plugins. Everything around it (the selection, the checks, the rendering, the hide list, the theme style sheet)
/// is the product's real code.
/// </summary>
public sealed class DocsUiPlugin : IUiContributionProvider, INotificationTypeProvider
{
    public const string PluginId = "example.insights";
    public const string PluginName = "Example insights";
    public const string PageId = "insights";
    public const string ThemeId = "high-contrast";

    /// <summary>Whether the host sees the stand-in (set around the captures only).</summary>
    public static volatile bool Enabled;

    public string Id => "ui";
    public string DisplayName => PluginName;

    /// <summary>
    /// Wraps the host's resolver: while <see cref="Enabled"/>, the stand-in is a selected, licensed contribution of <c>ui-contributions</c>;
    /// where <see cref="DocsDarkModePlugin.OfferedTo"/> says so (the dark variants' browsers, the captures of the Dark Mode page), the Dark Mode
    /// stand-in is one too. Idempotent (a host registers it once).
    /// </summary>
    public static void Register(IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(Registered))) return;
        services.AddSingleton<Registered>();
        services.AddSingleton<IExtensionPointResolver>(sp => new Resolver(sp.GetRequiredService<ExtensionPointHost>(), sp.GetRequiredService<ExtensionStateStore>(),
            sp.GetService<IHttpContextAccessor>(), new DocsUiPlugin(), new DocsDarkModePlugin()));
    }

    /// <summary>Marks a host whose resolver is wrapped already.</summary>
    private sealed class Registered;

    private sealed class Resolver(IExtensionPointResolver inner, ExtensionStateStore store, IHttpContextAccessor? http, DocsUiPlugin plugin,
        DocsDarkModePlugin darkMode) : IExtensionPointResolver
    {
        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => inner.Resolve<T>(point, projectId);

        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension
        {
            var all = inner.ResolveAll<T>(point);
            if (point is not (PluginExtensionPoints.UiContributions or PluginExtensionPoints.NotificationTypes)) return all;
            if (Enabled && plugin is T extension)
                all = [.. all, new ActiveExtension<T>(PluginExtensionPoints.ContributionKey(PluginId, plugin.Id), PluginId, PluginName, "1.0.0", extension)];
            var selectedForDialog = DocsUiContributions.DarkModeInstalledNotSelected && store.GetCached<ExtensionSelections>(ExtensionPointHost.SelectionsDocument)
                .Global.TryGetValue(point, out var keys) && keys.Contains(PluginExtensionPoints.ContributionKey(DocsDarkModePlugin.PluginId, darkMode.Id));
            if (point == PluginExtensionPoints.UiContributions && (selectedForDialog || DocsDarkModePlugin.OfferedTo(http?.HttpContext)) && darkMode is T dark)
                all = [.. all, new ActiveExtension<T>(PluginExtensionPoints.ContributionKey(DocsDarkModePlugin.PluginId, darkMode.Id), DocsDarkModePlugin.PluginId,
                    DocsDarkModePlugin.PluginName, "1.0.0", dark)];
            return all;
        }

        public void ReportFallback(string point, string key, string reason) => inner.ReportFallback(point, key, reason);
    }

    public IReadOnlyList<UiContribution> GetContributions() =>
    [
        new(PageId, UiContributionKinds.Page, "Token insights")
        {
            Description = "Example values: how many tokens the indexed context saved this week compared with reading whole files.",
            Icon = "chart",
        },
        new("token-savings", UiContributionKinds.Card, "Token savings") { Slot = UiSlots.Home, Icon = "sparkle", Order = 1 },
        new("usage", UiContributionKinds.Section, "Context use by agent") { Slot = UiSlots.Home, Order = 2 },
        new("broken", UiContributionKinds.Card, "Savings forecast") { Slot = UiSlots.Operations, Icon = "chart", Audience = UiAudiences.Administrators },
        new("savings-figure", UiContributionKinds.TopBar, "Token savings") { Icon = "sparkle", Opens = PageId },
        new("preferences", UiContributionKinds.Settings, "Token insights") { SettingsScope = UiSettingsScopes.User },
        new(ThemeId, UiContributionKinds.Theme, "High contrast")
        {
            Theme = new UiTheme("dark", new Dictionary<string, string>
            {
                ["--ci-bg"] = "#000000", ["--ci-surface"] = "#0a0a0a", ["--ci-sidebar"] = "#000000", ["--ci-text"] = "#ffffff",
                ["--ci-text-strong"] = "#ffffff", ["--ci-text-muted"] = "#e0e0e0", ["--ci-border"] = "#9a9a9a", ["--ci-border-strong"] = "#ffffff",
                ["--ci-accent"] = "#ffd60a", ["--ci-accent-hover"] = "#ffe45c", ["--ci-accent-text"] = "#ffd60a", ["--ci-on-accent"] = "#000000",
                ["--ci-border-focus"] = "#ffd60a",
            }),
        },
    ];

    public Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiAvailability.All);

    public Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken) => request.ContributionId switch
    {
        "broken" => throw new InvalidOperationException("The example forecast fails on purpose (the error card of the documentation)."),
        "savings-figure" => Task.FromResult(UiContent.Empty with { Figure = new UiFigure("Saved", "1.2 M", "Tokens saved this week (example values)", UiTones.Success) }),
        "token-savings" => Task.FromResult(new UiContent(
        [
            new UiStats([new UiStat("This week", "1.2 M", "tokens saved", UiTones.Success), new UiStat("Per answer", "−68 %", "context sent")]) { Key = "figures" },
            new UiLink("Open Token insights", $"/plugins/{PluginId}/{PageId}") { Key = "open" },
        ])),
        "usage" => Task.FromResult(new UiContent(
        [
            new UiBars([new UiBar("Coding agent", 62, "742 k"), new UiBar("Review agent", 24, "288 k"), new UiBar("Chat", 14, "170 k")]) { Key = "agents" },
        ])),
        _ => Task.FromResult(new UiContent(
        [
            new UiStats(
            [
                new UiStat("Tokens saved", "1.2 M", "this week", UiTones.Success), new UiStat("Answers", "3,481"),
                new UiStat("Context per answer", "2.1 k", "tokens"), new UiStat("Whole files instead", "6.6 k", "tokens", UiTones.Warning),
            ]) { Key = "figures" },
            new UiCallout(UiTones.Info, "These are example values of the documentation; a real plugin computes them from the savings facts.") { Title = "Example" },
            new UiHeading("Per project") { Key = "projects-heading" },
            new UiTable("Tokens saved per project", ["Project", "Answers", "Tokens saved"],
                [["advanced-calculator", "2,104", "781 k"], ["my-blog", "1,377", "419 k"]]) { Key = "projects" },
            new UiButtons([new UiButton("refresh", "Refresh") { Primary = true }, new UiButton("export-csv", "Export CSV")]) { Key = "actions" },
        ])),
    };

    public Task<UiActionResult> InvokeActionAsync(UiRequest request, string actionId, CancellationToken cancellationToken) => Task.FromResult(actionId == "export-csv"
        // A generated file: the host checks it and hands the user a short-lived download link (plugin API 1.6).
        ? new UiActionResult("Your export is ready.")
        {
            Download = UiDownload.FromBytes("token-insights-example.csv", "text/csv",
                System.Text.Encoding.UTF8.GetBytes("project,answers,tokens_saved\r\nadvanced-calculator,2104,781000\r\nmy-blog,1377,419000\r\n")),
        }
        : new UiActionResult("Refreshed."));

    public IReadOnlyList<PluginNotificationType> GetNotificationTypes() =>
    [
        new("weekly-savings", "Weekly token savings", "A summary of the tokens the index saved last week (example values).")
        {
            Group = PluginNotificationGroups.Plugins, AdministratorsOnly = false, DefaultChannels = [PluginNotificationChannels.InApp],
        },
    ];

    public Task<TopBarSettingsForm> GetSettingsAsync(UiRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new TopBarSettingsForm("Token insights", "How the example plugin counts the savings.",
        [
            new TopBarSettingField("period", "Period", TopBarSettingKinds.Choice, [new("7d", "Last 7 days"), new("30d", "Last 30 days")], ["7d"]),
            new TopBarSettingField("show", "Show in the top bar", TopBarSettingKinds.Choice, [new("saved", "Tokens saved"), new("none", "Nothing")], ["saved"]),
            new TopBarSettingField("budget", "Daily budget", TopBarSettingKinds.Number, [], ["250000"], "A warning appears above this value.")
            {
                Min = 1000, Max = 10_000_000, Step = 1000, Unit = "tokens",
            },
            new TopBarSettingField("report-title", "Report title", TopBarSettingKinds.Text, [], ["Token insights"]) { MaxLength = 60 },
        ]));
}
