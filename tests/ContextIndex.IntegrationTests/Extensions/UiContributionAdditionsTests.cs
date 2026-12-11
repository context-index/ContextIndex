// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Mcp;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The plugin API 1.6 additions to the ui-contributions point: files of actions handed out through
/// short-lived download links bound to the user (checked type, name and size; audited with name, size and SHA-256), number and text fields
/// in the settings forms (validated on the server), the request's culture passed to GetContributions, and the plugin's stored settings
/// passed to its MCP tools.
/// </summary>
public sealed class UiContributionAdditionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Provider = "test.plugin/files";

    private static readonly AccessScope Alice = new()
    {
        IsAuthenticated = true, UserId = "alice-id", DisplayName = "alice", ReadableProjects = new HashSet<string> { "my-blog" },
    };

    private static readonly AccessScope Bob = new()
    {
        IsAuthenticated = true, UserId = "bob-id", DisplayName = "bob", ReadableProjects = new HashSet<string> { "my-blog" },
    };

    /// <summary>A plugin page with export buttons and a settings section with every field kind.</summary>
    private sealed class FilesUi() : TestExtension("files"), IUiContributionProvider
    {
        public List<UiContributionsRequest> ListRequests { get; } = [];
        public bool Legacy { get; set; }

        public IReadOnlyList<UiContribution> GetContributions() =>
        [
            new("exports", UiContributionKinds.Page, "Exports"),
            new("limits", UiContributionKinds.Settings, "Limits"),
            new("defaults", UiContributionKinds.Settings, "Defaults") { SettingsScope = UiSettingsScopes.Global },
        ];

        public IReadOnlyList<UiContribution> GetContributions(UiContributionsRequest request)
        {
            if (Legacy) return GetContributions();
            lock (ListRequests) ListRequests.Add(request);
            return GetContributions().Select(c => c.Id == "exports" && request.Culture == "de" ? c with { Title = "Exporte" } : c).ToList();
        }

        public Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiAvailability.All);

        public Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(new UiContent(
        [
            new UiButtons(
            [
                new UiButton("csv", "CSV"), new UiButton("stream", "Stream"), new UiButton("html", "HTML"), new UiButton("huge", "Huge"),
                new UiButton("nothing", "Nothing"), new UiButton("failed", "Failed"),
            ]),
        ]));

        public Task<UiActionResult> InvokeActionAsync(UiRequest request, string actionId, CancellationToken cancellationToken) => Task.FromResult(actionId switch
        {
            "csv" => new UiActionResult("Exported.") { Download = UiDownload.FromBytes("../../etc/token usage: <11>.CSV", "text/csv; charset=utf-8", Encoding.UTF8.GetBytes("a,b\r\n1,2\r\n")) },
            "stream" => new UiActionResult() { Download = UiDownload.FromStream("report", "application/pdf", new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7 test"))) },
            "html" => new UiActionResult() { Download = UiDownload.FromBytes("page.html", "text/html", Encoding.UTF8.GetBytes("<script>alert(1)</script>")) },
            "huge" => new UiActionResult() { Download = UiDownload.FromStream("big.json", "application/json", new MemoryStream(new byte[UiDownloads.MaxBytes + 1])) },
            "nothing" => new UiActionResult() { Download = new UiDownload("empty.csv", "text/csv") },
            _ => new UiActionResult("Could not export.") { Failed = true, Download = UiDownload.FromBytes("x.csv", "text/csv", [1]) },
        });

        public Task<TopBarSettingsForm> GetSettingsAsync(UiRequest request, CancellationToken cancellationToken)
        {
            var stored = request.Settings.GetValueOrDefault(request.ContributionId!);
            return Task.FromResult(new TopBarSettingsForm("Limits", null,
            [
                new TopBarSettingField("budget", "Daily budget", TopBarSettingKinds.Number, [], stored?.GetValueOrDefault("budget") ?? ["250000"])
                {
                    Min = 1000, Max = 1_000_000, Step = 1000, Unit = "tokens", Required = true,
                },
                new TopBarSettingField("share", "Share", TopBarSettingKinds.Number, [], stored?.GetValueOrDefault("share") ?? []) { Min = 0, Max = 1, Step = 0.05 },
                new TopBarSettingField("currency", "Currency", TopBarSettingKinds.Text, [], stored?.GetValueOrDefault("currency") ?? ["CHF"])
                {
                    MaxLength = 3, Pattern = "[A-Z]{3}", Help = "Three capital letters (ISO 4217).",
                },
                new TopBarSettingField("title", "Report title", TopBarSettingKinds.Text, [], stored?.GetValueOrDefault("title") ?? []) { MaxLength = 20 },
                // Left out: a min above the max, an invalid pattern.
                new TopBarSettingField("broken-range", "Broken", TopBarSettingKinds.Number, [], []) { Min = 10, Max = 1 },
                new TopBarSettingField("broken-pattern", "Broken", TopBarSettingKinds.Text, [], []) { Pattern = "([a-z" },
            ]));
        }
    }

    private static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver, UiContributionService Service, FilesUi Plugin, ContextIndex.IntegrationTests.Chat.ManualTimeProvider Clock)> CreateAsync(
        Action<IServiceCollection>? configure = null)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(configureServices: s =>
        {
            s.AddSingleton<IExtensionPointResolver>(resolver);
            configure?.Invoke(s);
        });
        var plugin = new FilesUi();
        resolver.Add(PluginExtensionPoints.UiContributions, plugin);
        var clock = new ContextIndex.IntegrationTests.Chat.ManualTimeProvider(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var service = new UiContributionService(resolver, env.Services.GetRequiredService<ExtensionStateStore>(), env.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<UiContributionService>.Instance, time: clock);
        return (env, resolver, service, plugin, clock);
    }

    private static async Task<List<AuditEvent>> AuditAsync(TestEnvironment env, string action) =>
        await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    [Fact]
    public async Task A_generated_file_is_offered_through_a_short_lived_link_of_its_user_and_audited_with_name_size_and_hash()
    {
        var (env, _, service, _, clock) = await CreateAsync();
        await using var _env = env;
        var outcome = await service.InvokeAsync(Alice, new UiActionRequest(Provider + "/exports", "csv"), Ct);
        Assert.True(outcome.Succeeded);
        Assert.Equal("Exported.", outcome.Message);
        var link = Assert.IsType<UiDownloadLink>(outcome.Download);
        // No folders, no characters a file system refuses, the extension of the media type; parameters of the media type are dropped.
        Assert.Equal(("token usage 11.csv", "text/csv", 10L), (link.FileName, link.MediaType, link.SizeBytes));
        var content = Encoding.UTF8.GetBytes("a,b\r\n1,2\r\n");
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(content)), link.Sha256);
        Assert.StartsWith(UiContributionService.DownloadPath, link.Url, StringComparison.Ordinal);
        Assert.Equal(clock.GetUtcNow() + UiDownloads.Lifetime, link.ExpiresAt);
        var token = link.Url[UiContributionService.DownloadPath.Length..];
        Assert.True(token.Length >= 40);

        // The link is bound to the user who pressed the button.
        await Assert.ThrowsAsync<NotFoundException>(() => service.OpenDownloadAsync(Bob, token, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.OpenDownloadAsync(AccessScope.Anonymous, token, Ct));
        var file = await service.OpenDownloadAsync(Alice, token, Ct);
        Assert.Equal(content, file.Content);
        Assert.Equal((Provider + "/exports", link.FileName, link.Sha256), (file.Key, file.FileName, file.Sha256));

        var action = Assert.Single(await AuditAsync(env, "ui-contribution.action"));
        Assert.Contains("file: token usage 11.csv (text/csv, 10 bytes, sha256 " + link.Sha256 + ")", action.Details, StringComparison.Ordinal);
        var downloaded = Assert.Single(await AuditAsync(env, "ui-contribution.file-downloaded"));
        Assert.Equal((Provider + "/exports", "alice-id", true), (downloaded.Target, downloaded.ActorId, downloaded.Success));
        Assert.Contains("plugin: test.plugin", downloaded.Details, StringComparison.Ordinal);
        Assert.Contains("size: 10 bytes", downloaded.Details, StringComparison.Ordinal);
        Assert.Contains("sha256: " + link.Sha256, downloaded.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("a,b", downloaded.Details, StringComparison.Ordinal);

        // After its lifetime the link is gone.
        clock.Advance(UiDownloads.Lifetime + TimeSpan.FromSeconds(1));
        var expired = await Assert.ThrowsAsync<NotFoundException>(() => service.OpenDownloadAsync(Alice, token, Ct));
        Assert.Equal(ContextIndex.Core.Text.ServiceMessages.PluginDownloadExpired, expired.Message);
        await Assert.ThrowsAsync<NotFoundException>(() => service.OpenDownloadAsync(Alice, "not-a-token", Ct));
    }

    [Fact]
    public async Task Streams_are_read_once_and_unsafe_empty_too_large_or_failed_files_are_never_offered()
    {
        var (env, _, service, _, _) = await CreateAsync();
        await using var _env = env;
        var pdf = await service.InvokeAsync(Alice, new UiActionRequest(Provider + "/exports", "stream"), Ct);
        Assert.Equal(("report.pdf", "application/pdf", 13L), (pdf.Download!.FileName, pdf.Download.MediaType, pdf.Download.SizeBytes));

        // HTML (a browser would run it), an empty file and a file above the limit fail the action; nothing is offered.
        foreach (var (action, message) in new[]
                 {
                     ("html", "type that is not offered for download (text/html)"), ("nothing", "without content"), ("huge", "larger than 10 MB"),
                 })
        {
            var outcome = await service.InvokeAsync(Alice, new UiActionRequest(Provider + "/exports", action), Ct);
            Assert.False(outcome.Succeeded, action);
            Assert.Null(outcome.Download);
            Assert.Contains(message, outcome.Message, StringComparison.Ordinal);
        }
        // A failed action offers no file either.
        var failed = await service.InvokeAsync(Alice, new UiActionRequest(Provider + "/exports", "failed"), Ct);
        Assert.Equal((false, "Could not export.", (UiDownloadLink?)null), (failed.Succeeded, failed.Message, failed.Download));
        var audit = await AuditAsync(env, "ui-contribution.action");
        Assert.Equal(5, audit.Count);
        Assert.Equal(1, audit.Count(a => a.Success));
    }

    [Fact]
    public void File_names_are_safe_on_every_system_and_keep_the_extension_of_their_type()
    {
        string[] csv = [".csv"];
        Assert.Equal("usage.csv", UiContributionService.SafeFileName("C:\\exports\\usage.csv", csv));
        Assert.Equal("download.csv", UiContributionService.SafeFileName("...", csv));
        Assert.Equal("report.txt.csv", UiContributionService.SafeFileName("report.txt", csv));
        Assert.Equal("a b.csv", UiContributionService.SafeFileName("a\u0000\u0007 b|.CSV", csv));
        var longName = UiContributionService.SafeFileName(new string('x', 300) + ".csv", csv);
        Assert.Equal(UiDownloads.MaxFileName, longName.Length);
        Assert.EndsWith(".csv", longName, StringComparison.Ordinal);
        Assert.DoesNotContain(UiDownloads.MediaTypes.Keys, t => t.Contains("html", StringComparison.Ordinal) || t.Contains("svg", StringComparison.Ordinal)
            || t.Contains("javascript", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Number_and_text_fields_are_checked_validated_on_the_server_stored_and_audited()
    {
        var (env, _, service, _, _) = await CreateAsync();
        await using var _env = env;
        var form = (await service.GetSettingsAsync(Alice, Provider + "/limits", Ct)).Form;
        Assert.Equal(["budget", "share", "currency", "title"], form.Fields.Select(f => f.Key));
        var budget = form.Fields[0];
        Assert.Equal((TopBarSettingKinds.Number, 1000d, 1_000_000d, 1000d, "tokens", true), (budget.Kind, budget.Min, budget.Max, budget.Step, budget.Unit, budget.Required));
        Assert.Equal(["250000"], budget.Values);
        Assert.Equal((3, "[A-Z]{3}"), (form.Fields[2].MaxLength, form.Fields[2].Pattern));
        Assert.Equal(20, form.Fields[3].MaxLength);

        async Task<string> ErrorOf(string key, params string[] values)
        {
            var error = await Assert.ThrowsAsync<ValidationException>(() => service.SaveSettingsAsync(Alice,
                new TopBarSettingsRequest(Provider + "/limits", new Dictionary<string, IReadOnlyList<string>> { [key] = values }), Ct));
            return Assert.Single(error.Errors[key]);
        }
        Assert.Equal("The value must be at least 1000.", await ErrorOf("budget", "999"));
        Assert.Equal("The value must be at most 1000000.", await ErrorOf("budget", "1000001"));
        Assert.Equal("The value must be in steps of 1000 (from 1000).", await ErrorOf("budget", "1500"));
        Assert.Equal("Enter a number.", await ErrorOf("budget", "lots"));
        Assert.Equal("Enter a number.", await ErrorOf("budget", "NaN"));
        Assert.Equal("A value is required.", await ErrorOf("budget", ""));
        Assert.Equal("Enter one value at most.", await ErrorOf("budget", "2000", "3000"));
        Assert.Equal("The value must be in steps of 0.05 (from 0).", await ErrorOf("share", "0.33"));
        Assert.Equal("Enter at most 3 characters.", await ErrorOf("currency", "EURO"));
        Assert.Equal("The value does not have the expected format.", await ErrorOf("currency", "eur"));
        Assert.Equal("Enter at most 20 characters.", await ErrorOf("title", new string('x', 21)));

        var saved = await service.SaveSettingsAsync(Alice, new TopBarSettingsRequest(Provider + "/limits", new Dictionary<string, IReadOnlyList<string>>
        {
            ["budget"] = [" 12000 "], ["share"] = ["0.35"], ["currency"] = ["EUR"], ["title"] = ["  Weekly\u0007 report "],
        }), Ct);
        Assert.Equal(["12000"], saved.Form.Fields[0].Values);
        Assert.Equal(["0.35"], saved.Form.Fields[1].Values);
        Assert.Equal(["EUR"], saved.Form.Fields[2].Values);
        Assert.Equal(["Weekly report"], saved.Form.Fields[3].Values);
        // An optional field can be cleared again.
        saved = await service.SaveSettingsAsync(Alice, new TopBarSettingsRequest(Provider + "/limits",
            new Dictionary<string, IReadOnlyList<string>> { ["share"] = [] }), Ct);
        Assert.Empty(saved.Form.Fields[1].Values);
        Assert.Equal(["12000"], saved.Form.Fields[0].Values);

        var audit = await AuditAsync(env, "ui-contribution.settings-changed");
        Assert.Equal(2, audit.Count);
        Assert.Contains("250000 tokens", audit[0].Details, StringComparison.Ordinal);
        Assert.Contains("12000 tokens", audit[0].Details, StringComparison.Ordinal);
        Assert.Contains("CHF", audit[0].Details, StringComparison.Ordinal);
        Assert.Contains("(not set)", audit[1].Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_request_culture_is_passed_to_GetContributions_and_a_provider_without_the_overload_still_works()
    {
        var (env, _, service, plugin, _) = await CreateAsync();
        await using var _env = env;
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            var pages = await service.VisibleAsync(Alice, UiContributionKinds.Page, null, null, Ct);
            Assert.Equal("Exporte", Assert.Single(pages).Title);
            var request = plugin.ListRequests.Last();
            Assert.Equal(("de", false, "alice-id", false), (request.Culture, request.RightToLeft, request.UserId, request.IsAdministrator));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
            await service.VisibleAsync(TestEnvironment.Admin, UiContributionKinds.Page, null, null, Ct);
            Assert.Equal(("ar", true, true), (plugin.ListRequests.Last().Culture, plugin.ListRequests.Last().RightToLeft, plugin.ListRequests.Last().IsAdministrator));

            // A provider of the first 1.6 builds only has GetContributions(): the default overload calls it.
            plugin.Legacy = true;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            Assert.Equal("Exports", Assert.Single(await service.VisibleAsync(Alice, UiContributionKinds.Page, null, null, Ct)).Title);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>An MCP tool of the same plugin that records the settings it gets.</summary>
    private sealed class SettingsTool() : TestExtension("tools"), IMcpToolProvider
    {
        public List<McpToolCall> Calls { get; } = [];

        public IReadOnlyList<McpToolDefinition> Tools { get; } = [new("files_budget", "The budget.", """{"type":"object"}""", McpToolEffect.Read)];

        public Task<McpToolOutcome> InvokeAsync(McpToolCall call, CancellationToken cancellationToken)
        {
            lock (Calls) Calls.Add(call);
            return Task.FromResult(McpToolOutcome.Success(call.Settings.GetValueOrDefault("limits")?.GetValueOrDefault("budget")?.FirstOrDefault() ?? "default"));
        }
    }

    private sealed class FixedAccess(AccessScope scope) : IMcpAccessContext
    {
        public AccessScope Scope { get; set; } = scope;
        public Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken) => Task.FromResult(Scope);
    }

    [Fact]
    public async Task The_plugins_mcp_tools_read_its_stored_settings_global_and_per_user_from_the_host()
    {
        var access = new FixedAccess(Alice with { Channel = "mcp" });
        var (env, resolver, service, _, _) = await CreateAsync(s => s.AddSingleton<IMcpAccessContext>(access));
        await using var _env = env;
        var tool = new SettingsTool();
        resolver.Add(PluginExtensionPoints.McpTools, tool);
        var alice = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "alice-id")], "test"));
        await using var mcp = env.Services.CreateAsyncScope();

        // Nothing stored yet: the tool sees no values (the form's defaults apply).
        var first = await PluginMcpTools.CallAsync(mcp.ServiceProvider, alice, "http", "files_budget", null, Ct);
        Assert.Equal("default", Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(Assert.Single(first.Content)).Text);
        Assert.Empty(tool.Calls.Single().Settings);

        await service.SaveSettingsAsync(Alice, new TopBarSettingsRequest(Provider + "/limits", new Dictionary<string, IReadOnlyList<string>> { ["budget"] = ["42000"] }), Ct);
        await service.SaveSettingsAsync(TestEnvironment.Admin, new TopBarSettingsRequest(Provider + "/defaults",
            new Dictionary<string, IReadOnlyList<string>> { ["currency"] = ["EUR"] }), Ct);
        env.Services.GetRequiredService<ExtensionStateStore>().Invalidate();
        var direct = await UiContributionService.PluginSettingsAsync(env.Services.GetRequiredService<ExtensionStateStore>(), "test.plugin", "alice-id", Ct);
        Assert.Equal(["42000"], direct["limits"]["budget"]);

        var second = await PluginMcpTools.CallAsync(mcp.ServiceProvider, alice, "http", "files_budget", null, Ct);
        Assert.Equal("42000", Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(Assert.Single(second.Content)).Text);
        var settings = tool.Calls.Last().Settings;
        Assert.Equal(["42000"], settings["limits"]["budget"]);
        Assert.Equal(["EUR"], settings["defaults"]["currency"]);

        // Another user gets the installation's values, not Alice's own.
        access.Scope = Bob with { Channel = "mcp" };
        await PluginMcpTools.CallAsync(mcp.ServiceProvider, alice, "http", "files_budget", null, Ct);
        settings = tool.Calls.Last().Settings;
        Assert.False(settings.ContainsKey("limits"));
        Assert.Equal(["EUR"], settings["defaults"]["currency"]);

        // Only the plugin's own settings: another plugin's values never reach it.
        await env.Services.GetRequiredService<ExtensionStateStore>().UpdateAsync<UiSettingsDocument>(UiContributionService.SettingsDocument, "test", d =>
        {
            d.Global["other.plugin/ui/limits"] = new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["budget"] = ["1"] };
            return d;
        }, Ct);
        var own = await UiContributionService.PluginSettingsAsync(env.Services.GetRequiredService<ExtensionStateStore>(), "test.plugin", "bob-id", Ct);
        Assert.Equal(["defaults"], own.Keys);
    }
}
