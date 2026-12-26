// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The administration sections of the vector spaces and the project compositions (extension points vector-space-builder, vector-search and
/// project-partitioning): the real extension point host, vector space and composition services on a SQLite database, with test plugins
/// contributed to the plugin runtime. Without a plugin the sections explain what is needed and keep the actions that need it disabled; with
/// one, every action reaches the service, changes the state and is audited.
/// </summary>
public sealed class ExtensionPointSectionsUiTests : IAsyncDisposable
{
    private const string Plugin = "acme.premium";
    private readonly BunitContext context = TestHost.Create();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-extension-sections-" + Guid.NewGuid().ToString("N"));
    private readonly MemoryAudit audit = new();
    private readonly PluginRuntime runtime;

    public ExtensionPointSectionsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Directory.CreateDirectory(directory);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "management.db"), Pooling = false }.ToString();
        using (var db = CreateDb(connectionString))
        {
            db.Database.Migrate();
            db.Projects.Add(new Project { Id = "shop-orders", Name = "Shop orders", EmbeddingProfileId = "small" });
            db.Projects.Add(new Project { Id = "shop-billing", Name = "Shop billing" });
            db.SaveChanges();
        }
        runtime = new PluginRuntime(new PluginOptions(), Path.Combine(directory, "plugins"), Path.Combine(directory, "native"), NullLogger.Instance);
        var services = context.Services;
        services.AddLogging();
        services.AddScoped(_ => CreateDb(connectionString));
        services.AddScoped<IProjectsDb>(sp => sp.GetRequiredService<ContextIndexDbContext>());
        services.AddSingleton<IAuditLog>(audit);
        services.AddSingleton(Nothing<IKnowledgeIndexWriter>.Create());
        services.AddSingleton(Nothing<IDomainEventPublisher>.Create());
        services.AddScoped<ProjectService>();
        services.AddSingleton<IEmbeddingProfileStore>(new Profiles());
        services.AddSingleton(runtime);
        services.AddSingleton<ExtensionStateStore>();
        services.AddSingleton<ExtensionPointHost>();
        services.AddSingleton<IExtensionPointResolver>(sp => sp.GetRequiredService<ExtensionPointHost>());
        services.AddSingleton<VectorSpaceService>();
        services.AddSingleton<ProjectCompositionService>();
        services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync()
    {
        context.Services.GetService<VectorSpaceService>()?.StopAll();
        await context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ContextIndexDbContext CreateDb(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ContextIndexDbContext>();
        new SqliteProviderModule().ConfigureDbContext(options, connectionString);
        options.UseOpenIddict();
        options.ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, ProviderAwareModelCacheKeyFactory>();
        return new ContextIndexDbContext(options.Options);
    }

    /// <summary>Contributes test extensions as if an approved plugin without a licence check were active.</summary>
    private void Contribute(params (string Point, IPluginExtension Extension)[] extensions)
    {
        var contributions = extensions.Select(e => new PluginExtensionContribution(e.Point, PluginExtensionPoints.ContributionKey(Plugin, e.Extension.Id), Plugin,
            "Acme premium", "1.0.0", e.Extension, null)).ToList();
        typeof(PluginRuntime).GetField("extensionContributions", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(runtime, contributions);
    }

    private Task SelectAsync(string point, string extensionId, string? projectId = null) =>
        context.Services.GetRequiredService<ExtensionPointHost>().SelectAsync(AccessScope.LocalAdministrator("test"), point,
            new ExtensionSelectionRequest([PluginExtensionPoints.ContributionKey(Plugin, extensionId)], projectId), Xunit.TestContext.Current.CancellationToken);

    private async Task ConfirmAsync(IRenderedComponent<ConfirmHost> host, string button)
    {
        host.WaitForAssertion(() => Assert.NotEmpty(All(host, "dialog button")));
        await host.InvokeAsync(() => All(host, "dialog button").Single(b => b.TextContent.Trim() == button).Click());
    }

    private VectorSpaceDocument Versions() =>
        context.Services.GetRequiredService<ExtensionStateStore>().GetAsync<VectorSpaceDocument>(VectorSpaceService.Document, CancellationToken.None).GetAwaiter().GetResult();

    [Fact]
    public void Without_plugins_both_sections_explain_what_they_need_and_keep_their_actions_disabled()
    {
        var spaces = context.Render<PluginVectorSpacesSection>();
        spaces.WaitForAssertion(() => Assert.NotEmpty(All(spaces, "[data-testid=vector-spaces-empty]")));
        Assert.Contains("needs a vector space builder plugin", One(spaces, "[data-testid=vector-spaces-no-builder]").TextContent, StringComparison.Ordinal);
        Assert.True(One(spaces, "[data-ui-id='projects.id.vector-spaces.build']").HasAttribute("disabled"));
        Assert.True(One(spaces, "[data-ui-id='projects.id.vector-spaces.rollback']").HasAttribute("disabled"));
        // No vector search plugin: the selection shows only the built-in backend ("same as all projects").
        Assert.Single(All(spaces, "[data-ui-id='projects.id.vector-spaces.search-backend'] option"));
        Assert.NotEmpty(All(spaces, "[data-testid=vector-spaces-empty]"));
        // Projects are offered by name, the first one selected.
        Assert.Equal(["shop-billing", "shop-orders"], All(spaces, "#vector-space-project option").Select(o => o.GetAttribute("value")));

        var compositions = context.Render<PluginCompositionsSection>();
        compositions.WaitForAssertion(() => Assert.NotEmpty(All(compositions, "[data-testid=compositions-no-plugin]")));
        Assert.True(One(compositions, "[data-ui-id='projects.id.compositions.new']").HasAttribute("disabled"));
        Assert.Empty(All(compositions, "[data-ui-id='projects.id.compositions.proposal']"));
        Assert.NotEmpty(All(compositions, "[data-testid=compositions-empty]"));
    }

    [Fact]
    public async Task With_a_builder_a_version_is_built_cancelled_and_removed_and_each_step_is_audited()
    {
        var builder = new WaitingBuilder();
        Contribute((PluginExtensionPoints.VectorSpaceBuilder, builder));
        await SelectAsync(PluginExtensionPoints.VectorSpaceBuilder, builder.Id);
        var confirm = context.Render<ConfirmHost>();
        var cut = context.Render<PluginVectorSpacesSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "#vector-space-project")));
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=vector-spaces-no-builder]")));

        // shop-orders uses "small"; build a vector space with "large".
        await cut.InvokeAsync(() => One(cut, "#vector-space-project").Change("shop-orders"));
        await cut.InvokeAsync(() => One(cut, "#vector-space-profile").Change("large"));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.vector-spaces.build']").Click());
        await builder.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), Xunit.TestContext.Current.CancellationToken);
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "[data-ui-id='projects.id.vector-spaces.version']").Count));
        // The space in use became version 1 (active); version 2 is being built.
        Assert.Equal(["Building", "Active"], All(cut, "[data-testid=vector-space-state]").Select(s => s.TextContent.Trim()));
        Assert.Contains(audit.Events, e => e.Action == "vector-space.version-created" && e.Details!.Contains("profile large", StringComparison.Ordinal));

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.vector-spaces.version.cancel'][data-ui-key='2']").Click());
        await ConfirmAsync(confirm, "Cancel build");
        cut.WaitForAssertion(() => Assert.Equal(["Failed", "Active"], All(cut, "[data-testid=vector-space-state]").Select(s => s.TextContent.Trim())));
        Assert.Contains(audit.Events, e => e.Action == "vector-space.build-cancelled");

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.vector-spaces.version.remove'][data-ui-key='2']").Click());
        await ConfirmAsync(confirm, "Remove");
        cut.WaitForAssertion(() => Assert.Single(All(cut, "[data-ui-id='projects.id.vector-spaces.version']")));
        Assert.Contains(audit.Events, e => e.Action == "vector-space.version-removed");
        Assert.DoesNotContain(Versions().Versions, v => v.Version == 2);
    }

    [Fact]
    public async Task A_ready_version_is_activated_and_rolled_back_and_the_project_follows_it()
    {
        var builder = new WaitingBuilder();
        Contribute((PluginExtensionPoints.VectorSpaceBuilder, builder));
        await SelectAsync(PluginExtensionPoints.VectorSpaceBuilder, builder.Id);
        var now = DateTimeOffset.UtcNow;
        await context.Services.GetRequiredService<ExtensionStateStore>().UpdateAsync<VectorSpaceDocument>(VectorSpaceService.Document, "test", document =>
        {
            document.Versions.Add(new VectorSpaceVersionInfo("v1", "shop-orders", 1, "small", "onnx:small@default", VectorSpaceStates.Active, now, now, now, null, null, null, null));
            document.Versions.Add(new VectorSpaceVersionInfo("v2", "shop-orders", 2, "large", "onnx:large@default", VectorSpaceStates.Ready, now, now, null, null, 40, 40, null));
            return document;
        }, CancellationToken.None);
        var confirm = context.Render<ConfirmHost>();
        var cut = context.Render<PluginVectorSpacesSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "#vector-space-project")));
        await cut.InvokeAsync(() => One(cut, "#vector-space-project").Change("shop-orders"));
        cut.WaitForAssertion(() => Assert.Equal(["Ready", "Active"], All(cut, "[data-testid=vector-space-state]").Select(s => s.TextContent.Trim())));
        Assert.Contains("40 of 40 (100%)", cut.Markup, StringComparison.Ordinal);

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.vector-spaces.version.activate'][data-ui-key='2']").Click());
        await ConfirmAsync(confirm, "Activate");
        cut.WaitForAssertion(() => Assert.Equal(["Active", "Retired"], All(cut, "[data-testid=vector-space-state]").Select(s => s.TextContent.Trim())));
        Assert.Equal("large", ProfileOf("shop-orders"));
        var activated = Assert.Single(audit.Events, e => e.Action == "vector-space.version-activated");
        Assert.Contains("small", activated.Details, StringComparison.Ordinal);
        Assert.Contains("large", activated.Details, StringComparison.Ordinal);

        cut.WaitForAssertion(() => Assert.False(One(cut, "[data-ui-id='projects.id.vector-spaces.rollback']").HasAttribute("disabled")));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.vector-spaces.rollback']").Click());
        await ConfirmAsync(confirm, "Roll back");
        cut.WaitForAssertion(() => Assert.Equal(["Retired", "Active"], All(cut, "[data-testid=vector-space-state]").Select(s => s.TextContent.Trim())));
        Assert.Equal("small", ProfileOf("shop-orders"));
        Assert.Contains(audit.Events, e => e.Action == "vector-space.rolled-back");
    }

    [Fact]
    public async Task A_vector_search_backend_is_chosen_for_one_project_and_reset_to_the_selection_of_all_projects()
    {
        var backend = new NoBackend();
        Contribute((PluginExtensionPoints.VectorSearch, backend));
        var cut = context.Render<PluginVectorSpacesSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "#vector-search-backend")));
        Assert.Equal("Same as all projects (Built in)", One(cut, "#vector-search-backend option").TextContent.Trim());

        await cut.InvokeAsync(() => One(cut, "#vector-search-backend").Change(PluginExtensionPoints.ContributionKey(Plugin, backend.Id)));
        cut.WaitForAssertion(() => Assert.Contains(audit.Events, e => e.Action == "extension-point.selection-changed" && e.Target == "vector-search (project shop-billing)"));
        var host = context.Services.GetRequiredService<ExtensionPointHost>();
        Assert.Equal([PluginExtensionPoints.ContributionKey(Plugin, backend.Id)],
            (await host.DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None)).Single(p => p.Name == PluginExtensionPoints.VectorSearch)
                .ProjectSelections["shop-billing"]);
        // The page shows the project's own choice.
        cut.WaitForAssertion(() => Assert.Equal(PluginExtensionPoints.ContributionKey(Plugin, backend.Id), One(cut, "#vector-search-backend").GetAttribute("value")));

        await cut.InvokeAsync(() => One(cut, "#vector-search-backend").Change(""));
        cut.WaitForAssertion(() => Assert.Equal(2, audit.Events.Count(e => e.Action == "extension-point.selection-changed")));
        var point = (await host.DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None)).Single(p => p.Name == PluginExtensionPoints.VectorSearch);
        Assert.False(point.ProjectSelections.ContainsKey("shop-billing"));
    }

    [Fact]
    public async Task With_a_partitioner_a_composition_is_created_edited_deleted_and_proposals_are_shown()
    {
        var partitioner = new Partitioner();
        Contribute((PluginExtensionPoints.ProjectPartitioning, partitioner));
        await SelectAsync(PluginExtensionPoints.ProjectPartitioning, partitioner.Id);
        var confirm = context.Render<ConfirmHost>();
        var cut = context.Render<PluginCompositionsSection>();
        cut.WaitForAssertion(() => Assert.False(One(cut, "[data-ui-id='projects.id.compositions.new']").HasAttribute("disabled")));

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.new']").Click());
        await cut.InvokeAsync(() => One(cut, "#composition-id").Input("shop"));
        await cut.InvokeAsync(() => One(cut, "#composition-name").Input("Shop"));
        // An empty member list is refused by the service and shown at the field.
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.editor.save']").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "#composition-members-error")));
        foreach (var member in All(cut, "input[data-testid=composition-member]").ToList())
            await cut.InvokeAsync(() => member.Change(true));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.editor.save']").Click());
        cut.WaitForAssertion(() => Assert.Single(All(cut, "[data-ui-id='projects.id.compositions.composition']")));
        Assert.Equal("shop", One(cut, "[data-ui-id='projects.id.compositions.composition']").GetAttribute("data-ui-key"));
        Assert.Contains("shop-billing", cut.Markup, StringComparison.Ordinal);
        var saved = Assert.Single(audit.Events, e => e.Action == "project-composition.saved");
        Assert.Contains("shop-billing, shop-orders", saved.Details, StringComparison.Ordinal);

        // Edit: the id stays, one member is removed.
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.composition.edit']").Click());
        Assert.True(One(cut, "#composition-id").HasAttribute("readonly"));
        await cut.InvokeAsync(() => All(cut, "input[data-testid=composition-member]")[0].Change(false));
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.editor.save']").Click());
        cut.WaitForAssertion(() => Assert.Equal(2, audit.Events.Count(e => e.Action == "project-composition.saved")));
        Assert.Contains("→", audit.Events.Last(e => e.Action == "project-composition.saved").Details, StringComparison.Ordinal);

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.proposal.propose']").Click());
        cut.WaitForAssertion(() => Assert.Single(All(cut, "[data-testid=composition-proposal]")));
        Assert.Contains("shop-billing-api", One(cut, "[data-testid=composition-proposal]").TextContent, StringComparison.Ordinal);

        await cut.InvokeAsync(() => One(cut, "[data-ui-id='projects.id.compositions.composition.delete']").Click());
        await ConfirmAsync(confirm, "Delete");
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-testid=compositions-empty]")));
        Assert.Contains(audit.Events, e => e.Action == "project-composition.deleted" && e.Target == "composition shop");
    }

    [Fact]
    public async Task The_extension_point_select_stores_the_choice_and_tells_the_page()
    {
        var builder = new WaitingBuilder();
        Contribute((PluginExtensionPoints.VectorSpaceBuilder, builder));
        var changes = 0;
        var cut = context.Render<PluginExtensionPointsSection>(p => p.Add(c => c.OnChanged, () => changes++));
        var select = $"[data-ui-id='admin.plugins.features.choices'][data-ui-key='{PluginExtensionPoints.VectorSpaceBuilder}'] input[type=radio]:last-of-type";
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, select)));

        await cut.InvokeAsync(() => All(cut, select).Last().Change(true));
        cut.WaitForAssertion(() => Assert.Equal(1, changes));
        var point = (await context.Services.GetRequiredService<ExtensionPointHost>().DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None))
            .Single(p => p.Name == PluginExtensionPoints.VectorSpaceBuilder);
        Assert.Equal([PluginExtensionPoints.ContributionKey(Plugin, builder.Id)], point.Effective);
        Assert.Contains(audit.Events, e => e.Action == "extension-point.selection-changed" && e.Target == PluginExtensionPoints.VectorSpaceBuilder);
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='admin.plugins.features.undo']").Click());
        cut.WaitForAssertion(() => Assert.Equal(2, changes), TestHost.Wait);
        var restored = await context.Services.GetRequiredService<ExtensionPointHost>().DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None);
        Assert.Empty(restored.Single(p => p.Name == PluginExtensionPoints.VectorSpaceBuilder).Selected);
    }

    [Fact]
    public async Task Mcp_switch_requires_confirmation_and_undo_preserves_another_administrators_choice()
    {
        var provider = new WaitingBuilder();
        Contribute((PluginExtensionPoints.McpTools, provider));
        var confirm = context.Render<ConfirmHost>();
        var cut = context.Render<PluginExtensionPointsSection>();
        var toggle = cut.WaitForElement("[data-ui-id='admin.plugins.features.toggle']", TestHost.Wait);
        toggle.Change(true);
        await ConfirmAsync(confirm, "Cancel");
        Assert.Empty(audit.Events);
        toggle.Change(true);
        await ConfirmAsync(confirm, "Enable");
        cut.WaitForAssertion(() => Assert.Single(audit.Events), TestHost.Wait);
        var host = context.Services.GetRequiredService<ExtensionPointHost>();
        var scope = AccessScope.LocalAdministrator("test");
        var ct = Xunit.TestContext.Current.CancellationToken;
        await host.AddToSelectionAsync(scope, PluginExtensionPoints.McpTools, "my-blog/tools", ExtensionSelectionSources.Features, ct);
        await cut.InvokeAsync(() => One(cut, "[data-ui-id='admin.plugins.features.undo']").Click());
        cut.WaitForAssertion(() => Assert.Equal(3, audit.Events.Count), TestHost.Wait);
        var point = (await host.DescribeAsync(scope, ct)).Single(p => p.Name == PluginExtensionPoints.McpTools);
        Assert.Equal(["my-blog/tools"], point.Selected);
    }

    /// <summary>The approval dialog after the approval, for a plugin that is switched off and has these contributions (point, key).</summary>
    private IRenderedComponent<PluginApprovePanel> Approved(Action closed, params (string Point, string Key)[] contributions)
    {
        var plugin = new PluginInfo(Plugin, "", 0, "", PluginStatuses.Active, null, Plugin, null, null, null, null, null, null, [], [], false, true, false, false, false)
        {
            Lifecycle = new PluginLifecycle("switched-off", "switch-on",
                contributions.Select(c => new PluginLifecycleContribution(c.Point, c.Key, c.Key, false, false, [])).ToList(), null),
        };
        var cut = context.Render<PluginApprovePanel>(p => p.Add(c => c.Candidate, plugin).Add(c => c.OnClose, closed));
        typeof(PluginApprovePanel).GetField("completed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(cut.Instance, plugin);
        cut.Render();
        return cut;
    }

    [Fact]
    public async Task Switch_on_in_the_approval_dialog_switches_the_contribution_on_and_stays_in_the_dialog()
    {
        Contribute((PluginExtensionPoints.McpTools, new WaitingBuilder()));
        var key = PluginExtensionPoints.ContributionKey(Plugin, "builder");
        var confirm = context.Render<ConfirmHost>();
        var closed = 0;
        var cut = Approved(() => closed++, (PluginExtensionPoints.McpTools, key));
        var address = context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri;

        One(cut, "[data-ui-id='admin.plugins.approve-dialog.done.next-action']").Click();
        await ConfirmAsync(confirm, "Enable");

        cut.WaitForAssertion(() => Assert.Single(audit.Events), TestHost.Wait);
        var point = (await context.Services.GetRequiredService<ExtensionPointHost>().DescribeAsync(AccessScope.LocalAdministrator("test"),
            Xunit.TestContext.Current.CancellationToken)).Single(p => p.Name == PluginExtensionPoints.McpTools);
        Assert.Equal([key], point.Selected);
        Assert.Equal(0, closed);
        Assert.Equal(address, context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    [Fact]
    public void Switch_on_with_several_contributions_closes_the_approval_dialog_and_opens_the_plugin_page()
    {
        var closed = 0;
        var cut = Approved(() => closed++, (PluginExtensionPoints.McpTools, Plugin + "/a"), (PluginExtensionPoints.SearchReranker, Plugin + "/b"));

        One(cut, "[data-ui-id='admin.plugins.approve-dialog.done.next-action']").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, closed), TestHost.Wait);
        Assert.EndsWith("/admin/plugins/" + Plugin, context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public void A_features_row_keeps_the_price_badge_inline_in_the_row_not_as_a_bar_under_it()
    {
        Contribute((PluginExtensionPoints.McpTools, new WaitingBuilder()));
        var cut = context.Render<PluginExtensionPointsSection>();
        var row = cut.WaitForElement("[data-testid=extension-feature-row]", TestHost.Wait);
        var badge = row.QuerySelector("[data-testid=extension-feature-price]")!;
        Assert.Contains("ci-badge", badge.ClassName);
        Assert.Contains("ci-feature-row", badge.ParentElement!.ClassName);
        Assert.NotNull(row.QuerySelector("[data-ui-id='admin.plugins.features.toggle']"));
    }

    [Fact]
    public void Every_extension_point_is_listed_on_one_page_with_its_title_and_its_built_in_behaviour()
    {
        var cut = context.Render<PluginExtensionPointsSection>();
        var rows = "[data-ui-id='admin.plugins.features.point']";
        cut.WaitForAssertion(() => Assert.Equal(PluginExtensionPoints.All.Count, All(cut, rows).Count));
        // All 16 points in the order of the documentation, with no pager: a deep link always finds its row.
        Assert.Equal(PluginExtensionPoints.All.Select(p => p.Name).Order(), All(cut, rows).Select(r => r.GetAttribute("data-ui-key")).Order());
        Assert.Empty(All(cut, ".ci-table-pager"));
        foreach (var row in All(cut, rows))
        {
            var name = row.GetAttribute("data-ui-key")!;
            var title = row.QuerySelector("[data-testid=extension-point-title]")!.TextContent.Trim();
            Assert.False(title.StartsWith("ExtensionPoint", StringComparison.Ordinal), $"{name} has no title resource");
            Assert.StartsWith("Built in: ", row.QuerySelector("[data-testid=extension-point-default]")!.TextContent.Trim(), StringComparison.Ordinal);
            // The technical key is no longer the sub-line (it stays in the row's anchor and data-ui-key).
            Assert.Equal(PluginStoreLinks.PointId(name), row.Id);
        }
        Assert.Equal("NPU acceleration", Title(cut, PluginExtensionPoints.NpuAcceleration));
        Assert.Equal("Top-bar indicators", Title(cut, PluginExtensionPoints.TopBarIndicators));
        Assert.Equal("Notification types", Title(cut, PluginExtensionPoints.NotificationTypes));
        // The row the Dark Mode dialog links to (it was on the second page of ten rows before).
        var theme = cut.Find("#" + PluginStoreLinks.PointId(PluginExtensionPoints.UiContributions));
        Assert.Equal(PluginExtensionPoints.UiContributions, theme.GetAttribute("data-ui-key"));
        Assert.Contains("light theme", theme.QuerySelector("[data-testid=extension-point-default]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_single_choice_select_is_named_after_its_extension_point()
    {
        var builder = new WaitingBuilder();
        var reranker = new Reranker();
        Contribute((PluginExtensionPoints.VectorSpaceBuilder, builder), (PluginExtensionPoints.SearchReranker, reranker));
        var cut = context.Render<PluginExtensionPointsSection>();
        cut.WaitForAssertion(() => Assert.Equal(2, All(cut, "fieldset.ci-radio-cards").Count));
        var names = All(cut, "fieldset.ci-radio-cards legend").Select(e => e.TextContent.Trim()).ToList();
        Assert.Contains("Embedding model switch without downtime", names);
        Assert.Contains("Search reranker", names);
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData("ar", "تسريع NPU", "مدمج: ")]
    [InlineData("de", "NPU-Beschleunigung", "Eingebaut: ")]
    public void The_extension_point_titles_and_built_in_texts_are_translated(string language, string npu, string builtIn)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<PluginExtensionPointsSection>();
        cut.WaitForAssertion(() => Assert.Equal(PluginExtensionPoints.All.Count, All(cut, "[data-ui-id='admin.plugins.features.point']").Count));
        Assert.Equal(npu, Title(cut, PluginExtensionPoints.NpuAcceleration));
        Assert.All(All(cut, "[data-testid=extension-point-default]"), d => Assert.StartsWith(builtIn, d.TextContent.Trim(), StringComparison.Ordinal));
        Assert.DoesNotContain("Built in:", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_extension_point_has_a_title_and_a_built_in_text_in_all_nine_languages()
    {
        var resources = new System.Resources.ResourceManager("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
        foreach (var language in new[] { "en", "ar", "de", "el", "es", "fr", "it", "pt", "tr" })
        {
            var set = resources.GetResourceSet(language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language), true, tryParents: false);
            Assert.NotNull(set);
            foreach (var point in PluginExtensionPoints.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(set.GetString("ExtensionPoint_" + point.Name)), $"{language}: ExtensionPoint_{point.Name}");
                Assert.False(string.IsNullOrWhiteSpace(set.GetString("ExtensionPointDefault_" + point.Name)), $"{language}: ExtensionPointDefault_{point.Name}");
            }
        }
    }

    private static string Title(IRenderedComponent<PluginExtensionPointsSection> cut, string point) =>
        cut.Find($"[data-ui-id='admin.plugins.features.point'][data-ui-key='{point}'] [data-testid=extension-point-title]").TextContent.Trim();

    [Fact]
    public void Without_a_reranker_plugin_search_reranking_explains_it_and_keeps_the_choice_disabled()
    {
        var settings = new SystemSettings();
        var cut = context.Render<ContextIndex.Web.Components.Shared.SearchRerankingSection>(p => p.Add(c => c.Settings, settings));
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-ui-id='admin.settings.search-reranking.no-plugins']")));
        Assert.Equal("No active plugin provides a search reranker. Search results keep the fused order.",
            One(cut, "[data-ui-id='admin.settings.search-reranking.no-plugins']").TextContent.Trim());
        Assert.True(One(cut, "#settings-search-reranker").HasAttribute("disabled"));
        Assert.Equal("None (fused order)", One(cut, "#settings-search-reranker option").TextContent.Trim());
        // Top-k and the time limit are part of the settings the page saves (defaults 50 and 1500 ms).
        Assert.Equal("50", One(cut, "#settings-search-rerank-top-k").GetAttribute("value"));
        Assert.Equal("1500", One(cut, "#settings-search-rerank-timeout").GetAttribute("value"));
        Assert.Empty(All(cut, "[data-ui-id='admin.settings.search-reranking.project-override']"));
        foreach (var id in new[] { "admin.settings.search-reranking", "admin.settings.search-reranking.reranker", "admin.settings.search-reranking.top-k",
                     "admin.settings.search-reranking.time-limit", "admin.settings.search-reranking.explanation" })
            Assert.NotEmpty(All(cut, $"[data-ui-id='{id}']"));
    }

    [Fact]
    public async Task A_reranker_is_chosen_for_all_projects_and_for_one_project_and_each_choice_is_audited()
    {
        var reranker = new Reranker();
        Contribute((PluginExtensionPoints.SearchReranker, reranker));
        var key = PluginExtensionPoints.ContributionKey(Plugin, reranker.Id);
        var settings = new SystemSettings();
        var cut = context.Render<ContextIndex.Web.Components.Shared.SearchRerankingSection>(p => p.Add(c => c.Settings, settings));
        cut.WaitForAssertion(() => Assert.False(One(cut, "#settings-search-reranker").HasAttribute("disabled")));
        Assert.Empty(All(cut, "[data-ui-id='admin.settings.search-reranking.no-plugins']"));
        Assert.Equal(["", key], All(cut, "#settings-search-reranker option").Select(o => o.GetAttribute("value")));

        await cut.InvokeAsync(() => One(cut, "#settings-search-reranker").Change(key));
        cut.WaitForAssertion(() => Assert.Contains(audit.Events, e => e.Action == "extension-point.selection-changed" && e.Target == PluginExtensionPoints.SearchReranker));
        var host = context.Services.GetRequiredService<ExtensionPointHost>();
        Assert.Equal(key, host.Resolve<ISearchReranker>(PluginExtensionPoints.SearchReranker, "shop-orders")?.Key);
        // The per-project choice names what all projects use; the projects are offered by name.
        cut.WaitForAssertion(() => Assert.Equal("Same as all projects (Test reranker)", One(cut, "#settings-search-rerank-project-reranker option").TextContent.Trim()));
        Assert.Equal(["shop-billing", "shop-orders"], All(cut, "#settings-search-rerank-project option").Select(o => o.GetAttribute("value")));

        // shop-billing gets its own choice, then follows the choice of all projects again.
        await cut.InvokeAsync(() => One(cut, "#settings-search-rerank-project-reranker").Change(key));
        cut.WaitForAssertion(() => Assert.Contains(audit.Events, e => e.Action == "extension-point.selection-changed"
            && e.Target == PluginExtensionPoints.SearchReranker + " (project shop-billing)"));
        var point = (await host.DescribeAsync(AccessScope.LocalAdministrator("test"), CancellationToken.None)).Single(p => p.Name == PluginExtensionPoints.SearchReranker);
        Assert.Equal([key], point.ProjectSelections["shop-billing"]);
        await cut.InvokeAsync(() => One(cut, "#settings-search-rerank-project-reranker").Change(""));
        cut.WaitForAssertion(() => Assert.Equal(3, audit.Events.Count(e => e.Action == "extension-point.selection-changed")));

        // Back to none for all projects.
        await cut.InvokeAsync(() => One(cut, "#settings-search-reranker").Change(""));
        cut.WaitForAssertion(() => Assert.Equal(4, audit.Events.Count(e => e.Action == "extension-point.selection-changed")));
        Assert.Null(host.Resolve<ISearchReranker>(PluginExtensionPoints.SearchReranker, "shop-orders"));
    }

    [Fact]
    public void Search_reranking_renders_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = context.Render<ContextIndex.Web.Components.Shared.SearchRerankingSection>(p => p.Add(c => c.Settings, new SystemSettings()));
        cut.WaitForAssertion(() => Assert.NotEmpty(All(cut, "[data-ui-id='admin.settings.search-reranking.no-plugins']")));
        Assert.Contains("إعادة ترتيب نتائج البحث", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("لا شيء (الترتيب المدمج)", One(cut, "#settings-search-reranker option").TextContent.Trim());
        Assert.DoesNotContain("No active plugin", cut.Markup, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string> Badges => new()
    {
        { "en", "applied", "Reranked" },
        { "en", "fallback", "Fused order" },
        { "ar", "applied", "أُعيد ترتيبها" },
        { "ar", "fallback", "الترتيب المدمج" },
        { "de", "applied", "Neu geordnet" },
    };

    [Theory]
    [MemberData(nameof(Badges))]
    public void The_search_badge_says_whether_a_reranker_ordered_the_results(string language, string status, string label)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var info = new ContextIndex.Modules.Knowledge.SearchRerankInfo
        {
            Status = status, Reranker = "acme.premium/reranker", Name = "Test reranker", Candidates = 50, DurationMs = 42,
            Reason = status == SearchRerankStatuses.Fallback ? SearchRerankReasons.Timeout : null,
        };
        var cut = context.Render<ContextIndex.Web.Components.Shared.SearchRerankBadge>(p => p.Add(c => c.Reranking, info));
        var badge = One(cut, "[data-ui-id='search.results.reranking']");
        Assert.Equal(status, badge.GetAttribute("data-ui-key"));
        Assert.Equal(label, badge.TextContent.Trim());
        var title = badge.GetAttribute("title") ?? "";
        Assert.Contains("Test reranker", title, StringComparison.Ordinal);
        if (status == SearchRerankStatuses.Applied) Assert.Contains("42", title, StringComparison.Ordinal);
        if (language == "en" && status == SearchRerankStatuses.Fallback) Assert.Contains("it did not answer in time", title, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_reranker_or_when_it_was_not_needed_the_search_shows_no_badge()
    {
        Assert.Empty(context.Render<ContextIndex.Web.Components.Shared.SearchRerankBadge>(p => p.Add(c => c.Reranking, null)).Markup.Trim());
        var skipped = new ContextIndex.Modules.Knowledge.SearchRerankInfo { Status = SearchRerankStatuses.Skipped, Reason = SearchRerankReasons.BeyondTopK };
        Assert.Empty(context.Render<ContextIndex.Web.Components.Shared.SearchRerankBadge>(p => p.Add(c => c.Reranking, skipped)).Markup.Trim());
    }

    private string? ProfileOf(string projectId)
    {
        using var scope = context.Services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        return scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Projects.AsNoTracking().Single(p => p.Id == projectId).EmbeddingProfileId;
    }

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class MemoryAudit : IAuditLog
    {
        private readonly ConcurrentQueue<AuditEvent> events = new();
        public IReadOnlyList<AuditEvent> Events => events.ToList();

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            events.Enqueue(auditEvent);
            return Task.CompletedTask;
        }
    }

    /// <summary>Two enabled embedding profiles with different models.</summary>
    private sealed class Profiles : IEmbeddingProfileStore
    {
        private readonly List<EmbeddingProfile> profiles =
        [
            new() { Id = "small", DisplayName = "Small", Model = "small", Dimensions = 4, IsDefault = true },
            new() { Id = "large", DisplayName = "Large", Model = "large", Dimensions = 8 },
        ];

        public Task<IReadOnlyList<EmbeddingProfile>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<EmbeddingProfile>>(profiles);
        public Task<EmbeddingProfile?> GetAsync(string id, CancellationToken cancellationToken = default) => Task.FromResult(profiles.FirstOrDefault(p => p.Id == id));
        public Task<EmbeddingProfile?> GetDefaultAsync(CancellationToken cancellationToken = default) => Task.FromResult<EmbeddingProfile?>(profiles[0]);
        public Task SaveAsync(EmbeddingProfile profile, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(string id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>A builder that keeps building until it is cancelled.</summary>
    private sealed class WaitingBuilder : IVectorSpaceBuilder
    {
        public string Id => "builder";
        public string DisplayName => "Test builder";
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task BuildAsync(VectorSpaceBuildRequest request, IVectorSpaceBuildHost host, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    private sealed class NoBackend : IVectorSearchBackend
    {
        public string Id => "ann";
        public string DisplayName => "GPU search";
        public VectorBackendReadiness GetReadiness(VectorSearchTarget target) => default;
        public Task PrepareAsync(VectorSearchTarget target, IVectorSource vectors, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<VectorSearchHit>> SearchAsync(VectorSearchQuery query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<VectorSearchHit>>([]);
    }

    private sealed class Reranker : ISearchReranker
    {
        public string Id => "reranker";
        public string DisplayName => "Test reranker";
        public Task<SearchRerankResult> RerankAsync(SearchRerankRequest request, ISearchRerankResources resources, CancellationToken cancellationToken) =>
            Task.FromResult(new SearchRerankResult([]));
    }

    private sealed class Partitioner : IProjectPartitioner
    {
        public string Id => "partitions";
        public string DisplayName => "Test partitions";

        public Task<IReadOnlyList<ProjectPartitionProposal>> ProposeAsync(ProjectPartitionRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProjectPartitionProposal>>([new(request.ProjectId + "-api", "API", "src", ["src/api"], "team-api")]);
    }

    /// <summary>An implementation that does nothing (the services the sections never call).</summary>
    public class Nothing<T> : DispatchProxy where T : class
    {
        public static T Create() => DispatchProxy.Create<T, Nothing<T>>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var type = targetMethod!.ReturnType;
            if (type == typeof(Task)) return Task.CompletedTask;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(type.GetGenericArguments()[0]).Invoke(null, [null]);
            return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
        }
    }
}
