// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>Source-policy texts (UI resources vs. API messages), the folder editor's live validation and the migration panel.</summary>
public sealed class SourcePolicyUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public SourcePolicyUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IStringLocalizer<SharedResource> Localizer => context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();

    /// <summary>One violation per reason, with every placeholder populated.</summary>
    public static TheoryData<SourcePathViolationReason> Reasons() => new(Enum.GetValues<SourcePathViolationReason>());

    private static SourcePathViolation Sample(SourcePathViolationReason reason) => new()
    {
        Reason = reason, Path = @"E:\elsewhere\docs", ResolvedPath = reason == SourcePathViolationReason.RemoteHostNotAllowed ? "evil.example.com" : @"F:\target",
        AllowedRoots = reason == SourcePathViolationReason.RemoteHostNotAllowed ? ["git.example.org"] : [@"C:\docs", @"\\fileserver\handbook"],
        DeniedPath = @"C:\ProgramData\ContextIndex", SuggestedEntry = @"E:\elsewhere\docs",
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    public void English_ui_text_equals_the_api_message_and_german_is_translated(SourcePathViolationReason reason)
    {
        var violation = Sample(reason);
        Assert.Equal(violation.Message, SourcePolicyText.Describe(Localizer, violation));

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var german = SourcePolicyText.Describe(Localizer, violation);
        Assert.NotEqual(violation.Message, german);
        // The German text carries the same actionable details (configuration entry, allowed roots, paths).
        foreach (var detail in new[] { violation.SuggestedEnvironmentVariable!, violation.RootList, violation.ResolvedPath!, violation.DeniedPath! })
        {
            if (violation.Message.Contains(detail, StringComparison.Ordinal)) Assert.Contains(detail, german, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Empty_root_list_reads_none_in_english_and_keine_in_german()
    {
        var violation = Sample(SourcePathViolationReason.OutsideAllowedRoots) with { AllowedRoots = [] };
        Assert.Contains("Allowed roots: none.", SourcePolicyText.Describe(Localizer, violation), StringComparison.Ordinal);
        Assert.Equal(violation.Message, SourcePolicyText.Describe(Localizer, violation));
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        Assert.Contains("Erlaubte Stammordner: keine.", SourcePolicyText.Describe(Localizer, violation), StringComparison.Ordinal);
    }

    [Fact]
    public void Folder_editor_notifies_the_page_after_each_edit()
    {
        var changes = 0;
        var folder = new SourceFolder { Name = "docs", Path = @"C:\docs" };
        var cut = context.Render<FolderEditor>(p => p.Add(c => c.Folder, folder).Add(c => c.Changed, () => changes++));
        cut.FindAll("input[maxlength='63']").Single().Input("manuals");
        // The input event is handled by the renderer asynchronously; wait for its effects instead of asserting at once.
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("manuals", folder.Name);
            Assert.True(changes >= 1, "The page was not notified, so its Save button would stay disabled.");
        });
    }

    [Fact]
    public async Task Folder_editor_validates_the_location_live_and_shows_the_policy_message()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = [Path.GetTempPath()] });
        var checkedPaths = new List<string>();
        var outside = OperatingSystem.IsWindows() ? @"Z:\not-a-root\docs" : "/not-a-root/docs";
        var folder = new SourceFolder { Name = "docs", Path = outside };
        var cut = context.Render<FolderEditor>(p => p.Add(c => c.Folder, folder).Add(c => c.ValidateLocation, (f, _) =>
        {
            checkedPaths.Add(f.Path);
            return Task.FromResult(policy.CheckExisting(f.Path));
        }));

        // Registered folders are checked when the editor opens.
        cut.WaitForAssertion(() => Assert.Contains("is not inside an allowed source root", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("ContextIndex__AllowedSourceRoots__1=", cut.Markup, StringComparison.Ordinal);
        Assert.Equal([outside], checkedPaths);

        // Typing is validated after a short delay; an accepted path shows the confirmation.
        var input = cut.FindAll("input").Single(i => i.GetAttribute("value") == outside);
        await cut.InvokeAsync(() => input.Input(Path.GetTempPath()));
        cut.WaitForAssertion(() => Assert.Contains("Accepted by the source policy of this server.", cut.Markup, StringComparison.Ordinal), TestHost.Wait);
        Assert.DoesNotContain("is not inside an allowed source root", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Folder_editor_does_not_validate_read_only_locations()
    {
        var calls = 0;
        var cut = context.Render<FolderEditor>(p => p.Add(c => c.Folder, new SourceFolder { Name = "docs", Path = @"Z:\x" }).Add(c => c.LocationReadOnly, true)
            .Add(c => c.ValidateLocation, (_, _) => { calls++; return Task.FromResult<SourcePathViolation?>(null); }));
        Assert.Contains("Only administrators can change where and what is read", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Panel_lists_violations_with_the_configuration_snippets()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central });
        var project = new Project { Id = "shop", Name = "Shop" };
        var folder = new SourceFolder { Id = Guid.NewGuid(), Name = "docs", Path = Path.GetTempPath() };
        var report = SourcePolicyReport.Build(policy, [(project, folder)]);

        var cut = context.Render<SourcePolicyPanel>(p => p.Add(c => c.Report, report));
        Assert.Contains("None configured: a central server indexes no local folder", cut.Markup, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("[data-testid=source-policy-violation]"));
        Assert.Contains("1 registered folder violates the source policy", One(cut, "[data-testid=source-policy-violations]").TextContent, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__AllowedSourceRoots__0=", One(cut, "[data-testid=source-policy-snippet-env]").TextContent, StringComparison.Ordinal);
        Assert.Contains("\"AllowedSourceRoots\"", One(cut, "[data-testid=source-policy-snippet-json]").TextContent, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
