// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Changes;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>Component-to-screenshot mapping and the change detection of every kind of UI source (tools/media).</summary>
public sealed class ScreenshotDependencyTests
{
    private readonly MemoryFiles repo = Repository();

    [Fact]
    public void Languages_are_discovered_from_the_application()
    {
        var languages = LanguageCatalog.Discover(repo, Config());
        Assert.Equal(["en", "de", "ar"], languages.Select(l => l.Code));
        Assert.Equal(["ltr", "ltr", "rtl"], languages.Select(l => l.Direction));
        // Without UiLanguages.cs: the resource files' suffixes.
        var fallback = LanguageCatalog.Discover(repo.With(Web + "UiLanguages.cs", null), Config());
        Assert.Equal(["ar", "de", "en"], fallback.Select(l => l.Code).Order());
        Assert.True(fallback.Single(l => l.Code == "ar").RightToLeft);
    }

    [Fact]
    public void Capture_targets_map_to_their_components()
    {
        var registry = Registry(repo);
        Assert.Equal(["overview/activity", "overview/page", "overview/stats", "settings/page"], registry.Shots.Select(s => s.Id));
        var stats = registry.Find("overview/stats")!;
        Assert.Equal("detail", stats.Kind);
        Assert.Equal("testid", stats.SelectorKind);
        Assert.Equal("/", stats.Route);
        Assert.Equal(["StatsCard"], stats.Components.Primary);
        Assert.Contains("Button", stats.Components.All);
        Assert.DoesNotContain("TopBar", stats.Components.All);
        Assert.Equal(["title"], stats.Marks);
        Assert.Equal("The statistics card of the dashboard.", stats.Description);
        var page = registry.Find("overview/page")!;
        Assert.Equal("page", page.Kind);
        Assert.Equal(["Home"], page.Components.Primary);
        Assert.Equal("MainLayout", page.Components.Layout);
        Assert.Superset(new HashSet<string> { "Home", "StatsCard", "ActivityList", "Button", "TopBar", "MainLayout" }, page.Components.All.ToHashSet());
        // Every variant is registered: three languages × two themes, with the storage path.
        Assert.Equal(6, stats.Variants.Count);
        Assert.Equal("img/docs/overview/stats.ar.dark.webp", stats.Variants["ar.dark"].File);
        Assert.Equal("rtl", stats.Variants["ar.dark"].Direction);
    }

    [Fact]
    public void Resource_keys_are_tracked_per_screenshot()
    {
        var registry = Registry(repo);
        var set = new ShotSet(Model(repo, registry), registry);
        Assert.Equal(["Save", "StatsTitle"], set.Deps["overview/stats"].Keys);
        Assert.Equal(["ActivityTitle", "OpenMenu", "Overview", "Save", "StatsTitle"], set.Deps["overview/page"].Keys);
    }

    [Fact]
    public void A_dashboard_component_change_affects_only_the_screenshots_that_show_it()
    {
        var registry = Registry(repo);
        var after = Edit(repo, Components + "Shared/StatsCard.razor", "<h2>", "<h2 class=\"ci-stats-title\">");
        var report = Impact(registry, repo, after, Components + "Shared/StatsCard.razor");
        Assert.Equal(All("overview/page").Concat(All("overview/stats")).Order(StringComparer.Ordinal), Keys(report));
        Assert.All(report.Variants, v => Assert.Equal(["code"], v.Parts));
        Assert.All(report.Variants, v => Assert.Equal("recapture", v.Action));
        Assert.All(report.Variants, v => Assert.Contains(Components + "Shared/StatsCard.razor", v.Files));
    }

    [Fact]
    public void A_shared_component_change_propagates_to_every_registered_dependent()
    {
        var registry = Registry(repo);
        var after = Edit(repo, Components + "UI/Button.razor", "ci-btn", "ci-btn ci-btn-new");
        var report = Impact(registry, repo, after, Components + "UI/Button.razor");
        // Every screenshot that renders a button (the activity list has none).
        Assert.Equal(new[] { "overview/page", "overview/stats", "settings/page" }.SelectMany(All).Order(StringComparer.Ordinal), Keys(report));
        // The top bar is shared by the page views only.
        var topBar = Impact(registry, repo, Edit(repo, Components + "UI/TopBar.razor", "ci-topbar", "ci-topbar ci-topbar-x"), Components + "UI/TopBar.razor");
        Assert.Equal(All("overview/page").Concat(All("settings/page")).Order(StringComparer.Ordinal), Keys(topBar));
    }

    [Fact]
    public void A_translation_change_affects_only_that_language()
    {
        var registry = Registry(repo);
        var after = Edit(repo, Resx + ".ar.resx", "إحصاءات", "الإحصاءات");
        var report = Impact(registry, repo, after, Resx + ".ar.resx");
        Assert.Equal(["overview/page ar.dark", "overview/page ar.light", "overview/stats ar.dark", "overview/stats ar.light"], Keys(report));
        Assert.All(report.Variants, v => Assert.Equal(["text"], v.Parts));
        // A key no screenshot shows: nothing.
        var unused = Edit(repo, Resx + ".de.resx", "<root>", "<root>\n  <data name=\"Unused\" xml:space=\"preserve\"><value>x</value></data>");
        Assert.Empty(Impact(registry, repo, unused, Resx + ".de.resx").Variants);
    }

    [Fact]
    public void A_neutral_string_change_reaches_the_languages_that_fall_back_to_it()
    {
        var registry = Registry(repo);
        // German has no value of its own for the key: it shows the English one.
        var withoutGerman = Edit(repo, Resx + ".de.resx", "<data name=\"ActivityTitle\" xml:space=\"preserve\"><value>Aktivität</value></data>", "");
        var registry2 = Registry(withoutGerman);
        var after = Edit(withoutGerman, Resx + ".resx", "<value>Activity</value>", "<value>Recent activity</value>");
        var report = Impact(registry2, withoutGerman, after, Resx + ".resx");
        Assert.Equal(new[] { "overview/activity", "overview/page" }.SelectMany(id => new[] { "de", "en" }.SelectMany(l => new[] { $"{id} {l}.dark", $"{id} {l}.light" })).Order(StringComparer.Ordinal), Keys(report));
        _ = registry;
    }

    [Fact]
    public void A_theme_token_change_affects_only_that_theme_and_only_where_the_token_is_used()
    {
        var registry = Registry(repo);
        // --ci-accent is used by .ci-stats; the dark value changes, light overrides it.
        var dark = Impact(registry, repo, Edit(repo, Web + "wwwroot/css/tokens.css", "--ci-accent: #00ff00", "--ci-accent: #00ee00"), Web + "wwwroot/css/tokens.css");
        Assert.Equal(new[] { "overview/page", "overview/stats" }.SelectMany(id => new[] { "ar", "de", "en" }.Select(l => $"{id} {l}.dark")).Order(StringComparer.Ordinal), Keys(dark));
        Assert.All(dark.Variants, v => Assert.Equal(["style"], v.Parts));
        // --ci-bg of the light theme: the body rule, every screenshot, light only.
        var light = Impact(registry, repo, Edit(repo, Web + "wwwroot/css/tokens.css", "--ci-bg: #ffffff", "--ci-bg: #fafafa"), Web + "wwwroot/css/tokens.css");
        Assert.Equal(registry.Shots.SelectMany(s => new[] { "ar", "de", "en" }.Select(l => $"{s.Id} {l}.light")).Order(StringComparer.Ordinal), Keys(light));
        // A token nothing uses: nothing.
        Assert.Empty(Impact(registry, repo, Edit(repo, Web + "wwwroot/css/tokens.css", "rgba(255, 255, 255, 0.1)", "rgba(255, 255, 255, 0.2)"), Web + "wwwroot/css/tokens.css").Variants);
        // A theme rule in a component's scoped style sheet: that component's screenshots, dark only.
        var scoped = Impact(registry, repo, Edit(repo, Components + "UI/Button.razor.css", "color: white", "color: #eee"), Components + "UI/Button.razor.css");
        Assert.All(scoped.Variants, v => Assert.Equal("dark", v.Theme));
        Assert.Equal(9, scoped.Variants.Count);
    }

    [Fact]
    public void Right_to_left_rules_and_fonts_affect_only_the_languages_that_use_them()
    {
        var registry = Registry(repo);
        var rtl = Impact(registry, repo, Edit(repo, Web + "wwwroot/css/rtl.css", "text-align: right", "text-align: end"), Web + "wwwroot/css/rtl.css");
        Assert.Equal(["overview/page ar.dark", "overview/page ar.light", "overview/stats ar.dark", "overview/stats ar.light"], Keys(rtl));
        var font = Impact(registry, repo, repo.With(Web + "wwwroot/fonts/arabic.woff2", "arabic font v2"), Web + "wwwroot/fonts/arabic.woff2");
        Assert.All(font.Variants, v => Assert.Equal("ar", v.Language));
        Assert.Equal(registry.Shots.Count * 2, font.Variants.Count);
    }

    [Fact]
    public void Responsive_rules_outside_the_capture_viewport_and_unused_classes_change_nothing()
    {
        var registry = Registry(repo);
        Assert.Empty(Impact(registry, repo, Edit(repo, Web + "wwwroot/css/base.css", "display: none", "display: block"), Web + "wwwroot/css/base.css").Variants);
        var unused = Impact(registry, repo, Edit(repo, Web + "wwwroot/css/base.css", "margin: 0", "margin: 2px"), Web + "wwwroot/css/base.css");
        Assert.Empty(unused.Variants);
        Assert.Equal([Web + "wwwroot/css/base.css"], unused.UnusedUiFiles);
    }

    [Fact]
    public void Icons_are_tracked_member_by_member()
    {
        var registry = Registry(repo);
        var chart = Impact(registry, repo, Edit(repo, Components + "UI/Icons.cs", "M4 20V10", "M4 20V8"), Components + "UI/Icons.cs");
        Assert.Equal(All("overview/page").Concat(All("overview/stats")).Order(StringComparer.Ordinal), Keys(chart));
        var gear = Impact(registry, repo, Edit(repo, Components + "UI/Icons.cs", "M12 8a4", "M12 9a4"), Components + "UI/Icons.cs");
        Assert.Empty(gear.Variants);
    }

    [Fact]
    public void Script_blocks_reach_the_screenshots_that_render_their_hooks()
    {
        var registry = Registry(repo);
        var report = Impact(registry, repo, Edit(repo, Web + "wwwroot/js/ci.js", "event.preventDefault();", "event.stopPropagation();"), Web + "wwwroot/js/ci.js");
        Assert.Equal(All("overview/page").Concat(All("overview/stats")).Order(StringComparer.Ordinal), Keys(report));
    }

    [Fact]
    public void Capture_code_maps_to_the_screenshot_of_the_changed_call_and_composition_only_recomposes()
    {
        var registry = Registry(repo);
        var call = Impact(registry, repo, Edit(repo, Capture, "{ \"title\", \".ci-stats h2\" },", "{ \"title\", \".ci-stats h2\" }, { \"save\", \".ci-btn\" },"), Capture);
        Assert.Equal(All("overview/stats").Order(StringComparer.Ordinal), Keys(call));
        Assert.All(call.Variants, v => Assert.Equal(["capture"], v.Parts));
        var compose = Impact(registry, repo, repo.With("tools/showcase/templates/docs/shot.html", "<html>frame v2</html>"), "tools/showcase/templates/docs/shot.html");
        Assert.Equal(registry.Shots.Sum(s => s.Variants.Count), compose.Variants.Count);
        Assert.All(compose.Variants, v => Assert.Equal("recompose", v.Action));
    }

    [Fact]
    public void Backend_documentation_and_video_changes_trigger_no_screenshot_work()
    {
        var registry = Registry(repo);
        var computed = 0;
        ShotSet Count() { computed++; return new ShotSet(Model(repo, registry), registry); }
        var classifier = new FileClassifier(Config());
        var report = ImpactAnalyzer.Analyze(registry,
            ["src/ContextIndex.Modules.Indexing/Pipeline/Chunker.cs", "docs/ARCHITECTURE.md", "tests/ContextIndex.UnitTests/Foo.cs", "tools/media/remotion/src/compositions/a/Scene.tsx"],
            Count, Count, classifier);
        Assert.Empty(report.Variants);
        Assert.Equal(0, computed);
        Assert.Equal(["backend", "none", "none", "video"], report.ChangedFiles.Select(c => c.Kind));
        // No change at all: nothing.
        var nothing = ImpactAnalyzer.Analyze(registry, [], Count, Count, classifier);
        Assert.Empty(nothing.Variants);
        Assert.Equal(0, computed);
    }

    [Fact]
    public void An_unmappable_change_takes_the_conservative_scope_with_its_reason()
    {
        var registry = Registry(repo);
        var after = repo.With(Web + "Program.cs", "app.UseSomething();");
        var report = Impact(registry, repo, after, Web + "Program.cs");
        Assert.Equal(registry.Shots.Sum(s => s.Variants.Count), report.Variants.Count);
        Assert.All(report.Variants, v => Assert.StartsWith("conservative: src/ContextIndex.Web/Program.cs", v.Reason));
        Assert.Single(report.Conservative);
    }

    [Fact]
    public void Fingerprints_are_reproducible_and_ignore_line_endings()
    {
        var registry = Registry(repo);
        var a = new ShotSet(Model(repo, registry), registry).Fingerprint("overview/page", "de", "dark");
        var b = new ShotSet(Model(Repository(), registry), registry).Fingerprint("overview/page", "de", "dark");
        Assert.Equal(a, b);
        // The fixture's own line endings depend on the checkout: normalise, then convert to CRLF.
        var lf = repo.Get(Components + "Pages/Home.razor")!.Replace("\r\n", "\n", StringComparison.Ordinal);
        var crlf = repo.With(Components + "Pages/Home.razor", lf.Replace("\n", "\r\n", StringComparison.Ordinal));
        Assert.Equal(a, new ShotSet(Model(repo.With(Components + "Pages/Home.razor", lf), registry), registry).Fingerprint("overview/page", "de", "dark"));
        Assert.Equal(a, new ShotSet(Model(crlf, registry), registry).Fingerprint("overview/page", "de", "dark"));
        Assert.NotEqual(a.Text, new ShotSet(Model(repo, registry), registry).Fingerprint("overview/page", "en", "dark").Text);
    }

    [Fact]
    public void Css_rules_carry_theme_direction_and_viewport()
    {
        var sheet = new CssSheet("x.css", """
            /* comment { not a rule } */
            [data-theme="light"] .ci-a, [data-theme="light"] .ci-b { color: red; }
            [dir="rtl"] :is(.ci-c, .ci-d) { margin: 0; }
            .ci-e:not(.ci-f) { --ci-local: 1px; padding: var(--ci-space); }
            @media (prefers-color-scheme: dark) { .ci-g { color: var(--ci-fg); } }
            @media (max-width: 760px) { .ci-h { display: none; } }
            @keyframes spin { to { transform: rotate(1turn); } }
            """);
        var rules = sheet.Rules;
        Assert.Equal(Scope.Light, rules[0].Selectors[0].Theme);
        Assert.Equal(["ci-a"], rules[0].Selectors[0].Classes);
        Assert.Equal(Scope.Rtl, rules[1].Selectors[0].Direction);
        Assert.Single(rules[1].Selectors[0].AnyOf);
        Assert.Equal(["ci-e"], rules[2].Selectors[0].Classes);
        Assert.Contains("--ci-local", rules[2].Defines);
        Assert.Contains("--ci-space", rules[2].Uses);
        Assert.Equal(Scope.Dark, rules[3].MediaTheme);
        Assert.False(rules[4].AppliesToViewport(1200, 2000));
        Assert.True(rules[5].IsKeyframes);
        Assert.Equal("spin", rules[5].KeyframesName);
    }
}
