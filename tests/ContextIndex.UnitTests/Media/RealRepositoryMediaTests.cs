// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Media;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Changes;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;

namespace ContextIndex.UnitTests.Media;

/// <summary>
/// The dependency tracking on this repository's real UI and registry: changes applied in memory (the working tree is not touched)
/// to a real dashboard component, a shared component of the layout and a real Arabic translation.
/// </summary>
public sealed class RealRepositoryMediaTests
{
    private static readonly Lazy<(string Root, MediaConfig Config, ScreenshotRegistry Registry, ShotSet Current)> State = new(() =>
    {
        var root = FindRoot();
        var config = MediaConfig.LoadFrom(root);
        var registry = ScreenshotRegistry.Load(Path.Combine(root, config.Screenshots.Registry));
        var files = new WorkingTreeFiles(root);
        return (root, config, registry, new ShotSet(new UiModel(files, config, registry.Shots.Select(s => s.Id)), registry));
    });

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.sln"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static ImpactReport Change(string path, string from, string to)
    {
        var (root, config, registry, current) = State.Value;
        var files = new WorkingTreeFiles(root);
        var text = ((IRepoFiles)files).ReadText(path)!;
        Assert.Contains(from, text, StringComparison.Ordinal);
        var changed = new OverlayFiles(files, new Dictionary<string, string?> { [path] = text.Replace(from, to, StringComparison.Ordinal) });
        return ImpactAnalyzer.Analyze(registry, [path], () => current,
            () => new ShotSet(new UiModel(changed, config, registry.Shots.Select(s => s.Id)), registry), new FileClassifier(config));
    }

    [Fact]
    public void Every_capture_method_of_a_step_is_planned_in_that_step()
    {
        // DocsScenario runs each capture method under `if (Runs("<step>"))`; a method the step rules miss falls through to another step
        // (ContainerSetupAsync once landed in "models"), and `media regenerate` then plans a run that never captures the screenshot.
        var (root, config, registry, _) = State.Value;
        var guards = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, "tools/showcase/Docs/DocsScenario.cs")),
            @"if \(Runs\(""(?<step>[a-z]+)""\)\) await (?<method>\w+)\(");
        Assert.NotEmpty(guards);
        foreach (System.Text.RegularExpressions.Match guard in guards)
        {
            var (step, method) = (guard.Groups["step"].Value, guard.Groups["method"].Value);
            // The method may live in another part of the partial class (DocsWorkspace.cs): the step rule of its own file applies.
            foreach (var shot in registry.Shots.Where(s => s.Capture.Method == method))
            {
                Assert.Equal(step, CaptureCatalog.StepOf(config, shot.Capture.File, method));
                Assert.True(shot.Step == step, $"{shot.Id} ({method}) is in step {shot.Step}, expected {step}");
            }
        }
    }

    [Fact]
    public void The_documentation_quotes_of_the_real_site_match_the_product_and_the_English_page()
    {
        var (root, config, _, _) = State.Value;
        var files = new WorkingTreeFiles(root);
        var strings = new ResourceStrings(files, config, LanguageCatalog.Discover(files, config));
        var quotes = DocsQuotes.Scan(files, config.Translations, strings.Languages);
        Assert.NotEmpty(quotes);
        // A keyed quote that differs from its resource text in its page's language.
        Assert.Empty(DocsQuotes.Check(quotes, strings));
        // An unkeyed quote of a translated page that drifted from the key the English page gives its position.
        Assert.Empty(DocsQuotes.Align(quotes, strings).Drifted);
    }

    [Fact]
    public void The_registry_covers_every_captured_screenshot_of_the_real_generator()
    {
        var (_, _, registry, current) = State.Value;
        Assert.True(registry.Shots.Count >= 250, $"{registry.Shots.Count} screenshots registered");
        Assert.All(registry.Shots, s => Assert.True(current.Model.Captures.Calls.ContainsKey(s.Id), s.Id + " is not captured"));
        Assert.Equal(["en", "de", "ar", "tr", "fr", "es", "it", "pt", "el"], current.Model.Languages.Select(l => l.Code));
        Assert.Equal(["TopBar"], current.Deps["interface/topbar"].Primary.Select(u => u.Name));
        Assert.Equal("MainLayout", current.Deps["overview/page"].Layout);
        Assert.Contains(current.Deps["overview/page"].Components, u => u.Name == "TopBar");
        Assert.DoesNotContain(current.Deps["setup/token"].Components, u => u.Name == "TopBar");
    }

    [Fact]
    public void Every_real_screenshot_has_a_dark_variant_in_every_language_except_the_ones_without_a_dark_theme()
    {
        var (_, _, registry, current) = State.Value;
        var languages = current.Model.Languages.Select(l => l.Code).ToList();
        // The light-only screenshots are real captures of the generator.
        Assert.All(ScreenshotThemes.LightOnly, id => Assert.True(current.Model.Captures.Calls.ContainsKey(id), id + " is not captured"));
        Assert.Equal(["light", "dark"], registry.Themes);
        foreach (var shot in registry.Shots)
        {
            var themes = ScreenshotThemes.LightOnly.Contains(shot.Id) ? new[] { "light" } : ["light", "dark"];
            var expected = (shot.Languages ?? languages).SelectMany(l => themes.Select(t => l + "." + t)).Order(StringComparer.Ordinal);
            Assert.True(expected.SequenceEqual(shot.Variants.Keys.Order(StringComparer.Ordinal)),
                $"{shot.Id}: variants {string.Join(", ", shot.Variants.Keys.Order(StringComparer.Ordinal))}");
        }
    }

    [Fact]
    public void A_change_to_the_real_dashboard_affects_only_the_screenshots_that_show_it()
    {
        var (_, _, registry, current) = State.Value;
        var report = Change("src/ContextIndex.Web/Components/Pages/Home.razor", "<PageHeader Title=\"@L[\"NavOverview\"]\"", "<PageHeader Class=\"ci-dashboard-header\" Title=\"@L[\"NavOverview\"]\"");
        var shots = report.Variants.Select(v => v.Id).Distinct().ToList();
        Assert.Contains("overview/page", shots);
        Assert.All(shots, id => Assert.Contains(current.Deps[id].Components, u => u.Name == "Home"));
        Assert.DoesNotContain("setup/token", shots);
        Assert.True(shots.Count < registry.Shots.Count / 5, $"{shots.Count} screenshots affected");
        Assert.All(report.Variants, v => Assert.Equal(["code"], v.Parts));
    }

    [Fact]
    public void A_change_to_the_real_top_bar_propagates_to_every_page_view_with_the_main_layout()
    {
        var (_, _, _, current) = State.Value;
        var report = Change("src/ContextIndex.Web/Components/UI/TopBar.razor", "<header class=\"ci-topbar\">", "<header class=\"ci-topbar\" data-x>");
        var shots = report.Variants.Select(v => v.Id).ToHashSet();
        var pagesWithLayout = current.Deps.Values.Where(d => d.Kind == "page" && d.Layout == "MainLayout").Select(d => d.Id).ToList();
        Assert.NotEmpty(pagesWithLayout);
        Assert.All(pagesWithLayout, id => Assert.Contains(id, shots));
        Assert.Contains("interface/topbar", shots);
        Assert.DoesNotContain("setup/page", shots);
    }

    [Fact]
    public void A_real_arabic_translation_change_affects_only_arabic_variants()
    {
        var report = Change("src/ContextIndex.Web/Resources/SharedResource.ar.resx",
            "<data name=\"NavOverview\" xml:space=\"preserve\"><value>نظرة عامة</value></data>",
            "<data name=\"NavOverview\" xml:space=\"preserve\"><value>لوحة المعلومات</value></data>");
        Assert.NotEmpty(report.Variants);
        Assert.All(report.Variants, v => Assert.Equal("ar", v.Language));
        // Every screenshot has a light and a dark variant (the dark theme is the Dark Mode plugin's): a translation reaches both.
        Assert.Contains(report.Variants, v => v.Id == "overview/page" && v.Theme == "light");
        Assert.Contains(report.Variants, v => v.Id == "overview/page" && v.Theme == "dark");
        Assert.DoesNotContain(report.Variants, v => v.Theme == "dark" && ScreenshotThemes.LightOnly.Contains(v.Id));
        Assert.All(report.Variants, v => Assert.Equal(["text"], v.Parts));
    }
}
