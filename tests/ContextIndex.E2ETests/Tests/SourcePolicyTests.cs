// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server with <c>ContextIndex:AllowedSourceRoots</c> configured, two projects inside the root (one of them managed by a
/// maintainer) and one project registered before the policy applied (its folder lies outside every root, as after an upgrade).
/// </summary>
public sealed class SourceRootsServerFixture : ServerFixture
{
    public const string MaintainerUser = "maintainer";
    public const string MaintainerPassword = "Maintainer-Password-123";

    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-e2e-roots-" + Guid.NewGuid().ToString("N")[..10]);

    public SourceRootsServerFixture()
    {
        Directory.CreateDirectory(AllowedRoot);
        Directory.CreateDirectory(Outside);
        Directory.CreateDirectory(SecondFolder);
    }

    public string AllowedRoot => Path.Combine(root, "allowed");
    public string Outside => Path.Combine(root, "outside");
    public string SecondFolder => Path.Combine(AllowedRoot, "second");

    protected override AppServerOptions Options => new()
    {
        DataDirectory = Path.Combine(root, "data"),
        Settings = new Dictionary<string, string?> { ["ContextIndex:AllowedSourceRoots:0"] = AllowedRoot },
    };

    protected override async Task SeedAsync(AppServer app)
    {
        var maintainerId = await app.CreateUserAsync(MaintainerUser, MaintainerPassword, Roles.Maintainer);
        var docs = Path.Combine(AllowedRoot, "docs");
        Directory.CreateDirectory(docs);
        await File.WriteAllTextAsync(Path.Combine(docs, "readme.md"), "# Policy docs\n");
        await app.CreateProjectAsync("policy", "Policy project", ("docs", docs, SourceKind.Documentation));
        var maintained = Path.Combine(AllowedRoot, "maintained");
        Directory.CreateDirectory(maintained);
        await app.CreateProjectAsync("maintained", "Maintained project", ("docs", maintained, SourceKind.Documentation));
        await app.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<UserService>().GrantAsync(AppServer.AdminScope, "maintained", PrincipalType.User, maintainerId, AccessLevel.Manage, CancellationToken.None);
            // Registered before the policy applied: written directly, as an upgrade leaves it.
            var db = sp.GetRequiredService<IProjectsDb>();
            db.Projects.Add(new Project
            {
                Id = "legacy-share", Name = "Legacy share", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "handbook", Path = Outside, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            });
            await db.SaveChangesAsync();
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        // The server does not own a data directory passed in the options.
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Source-policy validation in the folder editor and the migration guidance for administrators.</summary>
public sealed class SourcePolicyTests(SourceRootsServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SourceRootsServerFixture>(fixture, playwright), IClassFixture<SourceRootsServerFixture>
{
    private ILocator PathField(ILocator editor) => editor.GetByTestId("path-input");

    [Fact]
    public async Task Folder_editor_validates_the_path_against_the_source_policy_while_typing()
    {
        await GotoAsync("/projects/policy?tab=sources");
        var effective = Page.GetByTestId("effective-source-roots");
        await Expect(effective).ToContainTextAsync("Allowed source roots: " + Fixture.AllowedRoot);
        await Expect(effective).ToContainTextAsync(Server.DataDirectory);
        // The registered folder is inside the root.
        var registered = Page.GetByTestId("folder-editor").Filter(new() { Has = Page.Locator(".ci-folder-name", new() { HasText = "docs" }) });
        await Expect(PathField(registered)).ToContainTextAsync("Accepted by the source policy of this server.");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
        // The new folder's editor (by its heading); it renders after the click's round trip.
        var editor = Page.GetByTestId("folder-editor").Filter(new() { Has = Page.Locator(".ci-folder-name", new() { HasText = "folder2" }) });
        await Expect(editor).ToHaveCountAsync(1);
        var path = editor.GetByLabel("Absolute path", new() { Exact = true });
        var field = PathField(editor);

        // Outside the allowed roots: which roots are allowed and the exact configuration entry, before saving.
        await path.FillAsync(Fixture.Outside);
        await Expect(field).ToContainTextAsync($"The folder is not inside an allowed source root of this server. Allowed roots: {Fixture.AllowedRoot}.");
        await Expect(field).ToContainTextAsync($"ContextIndex__AllowedSourceRoots__1={Fixture.Outside}");

        // The data directory, relative and missing paths have their own explanations.
        await path.FillAsync(Path.Combine(Server.DataDirectory, "keys"));
        await Expect(field).ToContainTextAsync($"The folder overlaps the ContextIndex data directory ({Server.DataDirectory})");
        await path.FillAsync("relative/docs");
        await Expect(field).ToContainTextAsync("The path must be absolute (as seen by the server).");
        await path.FillAsync(Path.Combine(Fixture.AllowedRoot, "missing"));
        await Expect(field).ToContainTextAsync("The folder does not exist or is not accessible to the server.");
        await path.FillAsync(Fixture.SecondFolder);
        await Expect(field).ToContainTextAsync("Accepted by the source policy of this server.");
        await Expect(field).ToHaveAttributeAsync("data-state", "ok");

        // Saving an outside path is refused by the server with the same message (nothing was saved while typing).
        await path.FillAsync(Fixture.Outside);
        await path.PressAsync("Tab");
        await Expect(field).ToContainTextAsync("Allowed roots: " + Fixture.AllowedRoot);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync($"ContextIndex__AllowedSourceRoots__1={Fixture.Outside}");
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "policy"));
        Assert.Single(stored!.Folders);

        await path.FillAsync(Fixture.SecondFolder);
        await Expect(field).ToContainTextAsync("Accepted by the source policy of this server.");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Project saved.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrator_sees_the_migration_warning_with_the_configuration_snippet()
    {
        await GotoAsync("/");
        var warning = Page.GetByTestId("dashboard-source-policy");
        await Expect(warning.GetByTestId("source-policy-violations")).ToContainTextAsync("1 registered folder violates the source policy and is not indexed");
        var row = warning.GetByTestId("source-policy-violation");
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Legacy share");
        await Expect(row).ToContainTextAsync("handbook");
        await Expect(row).ToContainTextAsync(Fixture.Outside);
        await Expect(row).ToContainTextAsync("The folder is not inside an allowed source root of this server.");
        await Expect(row).ToContainTextAsync("no run yet");
        var env = warning.GetByTestId("source-policy-snippet-env");
        await Expect(env).ToContainTextAsync($"ContextIndex__AllowedSourceRoots__0={Fixture.AllowedRoot}");
        await Expect(env).ToContainTextAsync($"ContextIndex__AllowedSourceRoots__1={Fixture.Outside}");
        await Expect(warning.GetByTestId("source-policy-snippet-json")).ToContainTextAsync("\"AllowedSourceRoots\"");

        // Indexing skips the folder and reports it; the diagnostics page shows the effective policy and the same guidance.
        var run = await Server.IndexAndWaitAsync("legacy-share");
        Assert.NotEqual(IndexRunStatus.Succeeded, run.Status);
        await warning.GetByRole(AriaRole.Link, new() { Name = "Diagnostics" }).Or(warning.GetByRole(AriaRole.Button, new() { Name = "Diagnostics" })).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/admin/diagnostics"));
        await WaitForInteractiveAsync();
        var policy = Page.Locator("#source-policy");
        var effective = policy.GetByTestId("source-policy-effective");
        await Expect(effective).ToContainTextAsync(Fixture.AllowedRoot);
        await Expect(effective).ToContainTextAsync(Server.DataDirectory);
        await Expect(effective).ToContainTextAsync("Local");
        var diagnosticsRow = policy.GetByTestId("source-policy-violation");
        await Expect(diagnosticsRow).ToContainTextAsync(Fixture.Outside);
        await Expect(diagnosticsRow).Not.ToContainTextAsync("no run yet");
        await Expect(policy.GetByTestId("source-policy-snippet-env")).ToContainTextAsync($"ContextIndex__AllowedSourceRoots__1={Fixture.Outside}");
        // The indexing error (without server paths) is listed among the recent errors.
        await Expect(Page.GetByText("Folder 'handbook' is not indexed: the folder is not inside an allowed source root").First).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Maintainer_sees_folder_locations_read_only_without_policy_details()
    {
        await SwitchUserAsync(SourceRootsServerFixture.MaintainerUser, SourceRootsServerFixture.MaintainerPassword);
        await GotoAsync("/projects/maintained?tab=sources");
        var editor = Page.GetByTestId("folder-editor").First;
        await Expect(editor.GetByLabel("Folder name")).ToHaveValueAsync("docs");
        await Expect(editor.GetByLabel("Absolute path", new() { Exact = true })).ToHaveAttributeAsync("readonly", "");
        await Expect(editor.GetByText("Only administrators can change where and what is read")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("effective-source-roots")).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Accepted by the source policy of this server.")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Add folder" })).ToHaveCountAsync(0);

        // Maintainers can still rename the folder (the page notices the edit and enables Save).
        await editor.GetByLabel("Folder name").FillAsync("manuals");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Project saved.");

        await GotoAsync("/");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Overview", Level = 1 })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("dashboard-source-policy")).ToHaveCountAsync(0);
        var api = await Page.APIRequest.GetAsync("/api/v1/admin/source-policy");
        Assert.Equal(403, api.Status);
        await AssertHealthyAsync();
    }
}
