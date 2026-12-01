// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Media;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Changes;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;

namespace ContextIndex.UnitTests.Media;

/// <summary>
/// A small repository with the same layout as ContextIndex: three UI languages (English, German, Arabic right-to-left), a dashboard page
/// with a statistics card and an activity list, a settings page, a shared button, the main layout with a top bar, design tokens per
/// theme, a right-to-left style sheet, two font faces, a page script, the capture code of four screenshots and a video project.
/// </summary>
internal static class MediaFixture
{
    public const string Web = "src/ContextIndex.Web/";
    public const string Components = Web + "Components/";
    public const string Resx = Web + "Resources/SharedResource";
    public const string Capture = "tools/showcase/Docs/DocsWorkspace.cs";

    public static MemoryFiles Repository() => new(new Dictionary<string, string>
    {
        [Web + "UiLanguages.cs"] = """
            public static class UiLanguages
            {
                public static IReadOnlyList<UiLanguage> All { get; } =
                [
                    new("en", "English", "us.svg", false),
                    new("de", "Deutsch", "ch.svg", false),
                    new("ar", "العربية", "sy.svg", true),
                ];
            }
            """,
        [Resx + ".resx"] = Resx3("Overview", "Statistics", "Activity", "Settings", "Open menu", "Save"),
        [Resx + ".de.resx"] = Resx3("Übersicht", "Statistik", "Aktivität", "Einstellungen", "Menü öffnen", "Speichern"),
        [Resx + ".ar.resx"] = Resx3("نظرة عامة", "إحصاءات", "النشاط", "الإعدادات", "فتح القائمة", "حفظ"),
        [Components + "App.razor"] = """
            <html><head>
            <link href="@Assets["css/tokens.css"]" rel="stylesheet" />
            <link href="@Assets["css/fonts.css"]" rel="stylesheet" />
            <link href="@Assets["css/base.css"]" rel="stylesheet" />
            <link href="@Assets["css/rtl.css"]" rel="stylesheet" />
            </head><body><Routes /><script type="module" src="@Assets["js/ci.js"]"></script></body></html>
            """,
        [Components + "Routes.razor"] = """<Router AppAssembly="typeof(Program).Assembly"><RouteView DefaultLayout="typeof(MainLayout)" /></Router>""",
        [Components + "Layout/MainLayout.razor"] = """
            @inherits LayoutComponentBase
            <div class="ci-shell"><TopBar /><main>@Body</main></div>
            """,
        [Components + "UI/TopBar.razor"] = """
            @inject IStringLocalizer<SharedResource> L
            <header class="ci-topbar"><Button Icon="@Icons.Menu" AriaLabel="@L["OpenMenu"]" /></header>
            """,
        [Components + "UI/Button.razor"] = """<button class="ci-btn">@ChildContent</button>""",
        [Components + "UI/Button.razor.css"] = """
            .ci-btn { border-radius: var(--ci-radius); }
            [data-theme="dark"] .ci-btn { color: white; }
            """,
        [Components + "UI/Icons.cs"] = """
            namespace ContextIndex.Web.Components.UI;
            public static class Icons
            {
                public const string Menu = "M3 6h18";
                public const string Chart = "M4 20V10";
                public const string Search = "M11 4a7 7 0 1 0 0 14";
                public const string Gear = "M12 8a4 4 0 1 0 0 8";
                public const string Close = "M6 6l12 12";
            }
            """,
        [Components + "Pages/Home.razor"] = """
            @page "/"
            @inject IStringLocalizer<SharedResource> L
            <h1>@L["Overview"]</h1>
            <StatsCard />
            <ActivityList />
            """,
        [Components + "Shared/StatsCard.razor"] = """
            @inject IStringLocalizer<SharedResource> L
            <section class="ci-stats" data-testid="dashboard-stats" data-ci-stats-toggle>
                <h2><Icon Path="@Icons.Chart" />@L["StatsTitle"]</h2>
                <Button>@L["Save"]</Button>
            </section>
            """,
        [Components + "Shared/ActivityList.razor"] = """
            @inject IStringLocalizer<SharedResource> L
            <section class="ci-activity" data-testid="activity"><Icon Path="@Icons.Search" />@L["ActivityTitle"]</section>
            """,
        [Components + "Pages/Settings.razor"] = """
            @page "/settings"
            @inject IStringLocalizer<SharedResource> L
            <div class="ci-settings"><h1>@L["SettingsTitle"]</h1><Button>@L["Save"]</Button></div>
            """,
        [Web + "wwwroot/css/tokens.css"] = """
            :root,
            [data-theme="dark"] {
                color-scheme: dark;
                --ci-bg: #000000;
                --ci-accent: #00ff00;
                --ci-shine: rgba(255, 255, 255, 0.1);
                --ci-radius: 8px;
            }
            [data-theme="light"] {
                color-scheme: light;
                --ci-bg: #ffffff;
                --ci-accent: #007700;
            }
            """,
        [Web + "wwwroot/css/fonts.css"] = """
            @font-face { font-family: "Inter"; src: url("../fonts/latin.woff2") format("woff2"); unicode-range: U+0000-00FF; }
            @font-face { font-family: "Noto Sans Arabic"; src: url("../fonts/arabic.woff2") format("woff2"); unicode-range: U+0600-06FF; }
            """,
        [Web + "wwwroot/css/base.css"] = """
            body { background: var(--ci-bg); font-family: "Inter", "Noto Sans Arabic"; }
            .ci-stats { color: var(--ci-accent); }
            .ci-activity { border: 1px solid; }
            .ci-settings { padding: 4px; }
            .ci-unused-widget { margin: 0; }
            @media (max-width: 760px) { .ci-stats { display: none; } }
            """,
        [Web + "wwwroot/css/rtl.css"] = """
            [dir="rtl"] .ci-stats { text-align: right; }
            """,
        [Web + "wwwroot/fonts/latin.woff2"] = "latin font v1",
        [Web + "wwwroot/fonts/arabic.woff2"] = "arabic font v1",
        [Web + "wwwroot/js/ci.js"] = """
            // The statistics toggle.
            document.addEventListener("click", (event) => {
                if (event.target.closest("[data-ci-stats-toggle]")) event.preventDefault();
            });

            const theme = {
                get() { return document.documentElement.dataset.theme; },
            };

            window.ci = { theme };
            """,
        [Capture] = """
            namespace ContextIndex.Showcase.Docs;
            public sealed partial class DocsScenario
            {
                private async Task CaptureDashboardAsync(IPage page, DocsVariant variant)
                {
                    await GotoAsync(page, "/");
                    // The statistics card of the dashboard.
                    await shots.DetailAsync(page, variant, "overview/stats", "[data-testid=dashboard-stats]", new Regions
                    {
                        { "title", ".ci-stats h2" },
                    });
                    await shots.DetailAsync(page, variant, "overview/activity", "[data-testid=activity]");
                    await shots.PageAsync(page, variant, "overview/page", "/");
                    await GotoAsync(page, "/settings");
                    await shots.PageAsync(page, variant, "settings/page", "/settings");
                }
            }
            """,
        ["tools/showcase/templates/docs/shot.html"] = "<html>frame v1</html>",
        ["tools/media/remotion/package.json"] = """{ "name": "videos" }""",
        ["tools/media/remotion/src/index.ts"] = "import {Root} from './Root';",
        ["tools/media/remotion/src/Root.tsx"] = "import {A} from './compositions/a';\nimport {B} from './compositions/b';",
        ["tools/media/remotion/src/compositions/a/index.tsx"] = "import {Scene} from './Scene';\nimport {theme} from '../../shared/theme';",
        ["tools/media/remotion/src/compositions/a/Scene.tsx"] = "export const Scene = () => staticFile('shots/overview.webp');",
        ["tools/media/remotion/src/compositions/b/index.tsx"] = "import {theme} from '../../shared/theme';",
        ["tools/media/remotion/src/shared/theme.ts"] = "export const theme = {bg: '#000'};",
    });

    private static string Resx3(string overview, string stats, string activity, string settings, string menu, string save) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <data name="Overview" xml:space="preserve"><value>{overview}</value></data>
          <data name="StatsTitle" xml:space="preserve"><value>{stats}</value></data>
          <data name="ActivityTitle" xml:space="preserve"><value>{activity}</value></data>
          <data name="SettingsTitle" xml:space="preserve"><value>{settings}</value></data>
          <data name="OpenMenu" xml:space="preserve"><value>{menu}</value></data>
          <data name="Save" xml:space="preserve"><value>{save}</value></data>
        </root>
        """;

    /// <summary>
    /// The tool's configuration for the synthetic repository: every screenshot in the light and the dark theme, so the theme-specific
    /// change detection is exercised (the real configuration takes core screenshots in the light theme only, see
    /// <see cref="MediaRegistryTests"/> for the area themes).
    /// </summary>
    public static MediaConfig Config() => new() { Screenshots = new ScreenshotStorageConfig { Themes = ["light", "dark"] } };

    public static ScreenshotRegistry Registry(IRepoFiles files)
    {
        var registry = new ScreenshotRegistry();
        new RegistryBuilder(Config(), ".").Scan(registry, Model(files), []);
        return registry;
    }

    public static UiModel Model(IRepoFiles files, ScreenshotRegistry? registry = null) =>
        new(files, Config(), registry?.Shots.Select(s => s.Id));

    /// <summary>Marks every variant as generated from <paramref name="files"/> (checksum and fingerprint of that state).</summary>
    public static void Generate(ScreenshotRegistry registry, IRepoFiles files)
    {
        var set = new ShotSet(Model(files, registry), registry);
        foreach (var shot in registry.Shots)
            foreach (var (key, variant) in shot.Variants)
            {
                var (language, theme) = RegistryBuilder.Split(key);
                variant.Sha256 = Hashing.Sha256(shot.Id + key);
                variant.Fingerprint = set.Fingerprint(shot.Id, language, theme).ToString();
                variant.Status = Statuses.Valid;
            }
    }

    public static ImpactReport Impact(ScreenshotRegistry registry, MemoryFiles before, MemoryFiles after, params string[] changed) =>
        ImpactAnalyzer.Analyze(registry, changed, () => new ShotSet(Model(before, registry), registry), () => new ShotSet(Model(after, registry), registry),
            new FileClassifier(Config()));

    /// <summary>The affected variants as "id lang.theme", sorted.</summary>
    public static List<string> Keys(ImpactReport report) =>
        report.Variants.Select(v => $"{v.Id} {v.Key}").Order(StringComparer.Ordinal).ToList();

    public static IEnumerable<string> All(string id) =>
        from l in new[] { "ar", "de", "en" } from t in new[] { "dark", "light" } select $"{id} {l}.{t}";

    public static MemoryFiles Edit(MemoryFiles files, string path, string from, string to)
    {
        var text = files.Get(path) ?? throw new InvalidOperationException(path);
        if (!text.Contains(from, StringComparison.Ordinal)) throw new InvalidOperationException($"{from} not in {path}");
        return files.With(path, text.Replace(from, to, StringComparison.Ordinal));
    }
}
