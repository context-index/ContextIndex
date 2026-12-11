// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// A theme plugin like Dark Mode (extension point ui-contributions, kind theme, a licence guard, pricing in the manifest), through the real
/// plugin runtime: approved and selected while the host runs, its theme is offered at once - for a free plugin without a licence, also while the
/// licence check after the activation reports "missing" - and the host tells open pages (IUiContributions.Changed). Before it is selected, the
/// theme switch learns that the plugin is installed but not switched on, so it never asks to install it. The plugin reads whether it is free
/// from the host (IPluginHost.Pricing): its assembly is loaded from verified bytes and has no file location next to its manifest.
/// </summary>
public sealed class PluginThemeActivationTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private PublisherKeyPair publisher = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory(services: services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        publisher = PackageWebFactory.DevelopmentPublisher;
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private PluginRuntime Runtime => factory.Services.GetRequiredService<PluginRuntime>();

    private IUiContributions Ui => factory.Services.GetRequiredService<IUiContributions>();

    private const string PluginSource = """
        using ContextIndex.Core.Plugins;
        using ContextIndex.Plugins.Licensing;

        namespace Test.Themes;

        public sealed class ThemePlugin : IContextIndexPlugin
        {
            public string Id => "%ID%";
            public string DisplayName => "Night theme";
            // Stale on purpose (like Dark Mode 1.0.0): the manifest's version is the one the host shows and compares.
            public string Version => "0.1.0-from-code";

            public void Register(IPluginRegistration registration)
            {
                var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
                {
                    PluginId = Id, PublisherPublicKeys = ["%KEY%"], ClockSecret = System.Text.Encoding.UTF8.GetBytes("test-theme-clock-secret-0123456789"),
                });
                registration.AddExtension(new Appearance(registration.Host, guard));
            }
        }

        // Like Dark Mode: offered while the manifest says free, otherwise only with a usable licence. The pricing comes from the host
        // (Assembly.Location is empty for a plugin the host loads, so a manifest next to the assembly cannot be read).
        public sealed class Appearance(IPluginHost? host, LicenseGuard guard) : IUiContributionProvider
        {
            public string Id => "appearance";
            public string DisplayName => "Night theme";

            public IReadOnlyList<UiContribution> GetContributions() =>
            [
                new UiContribution("night", UiContributionKinds.Theme, "Night")
                {
                    Theme = new UiTheme("dark", new Dictionary<string, string> { ["--ci-bg"] = "#101418", ["--ci-text"] = "#e6e9ef" }),
                },
            ];

            public async Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken)
            {
                var free = %FREE%;
                if (free) return UiAvailability.All;
                var status = await guard.CheckAsync(cancellationToken: cancellationToken);
                return status.IsUsable ? UiAvailability.All
                    : new UiAvailability(false, Reason: "no usable licence (" + status.State + "); assembly location: '" + Location + "'");
            }

            public static string Location => typeof(Appearance).Assembly.Location;

            // How Dark Mode 1.0.0 decided: the manifest next to the assembly (it is on disk, but the assembly has no location).
            private static bool ManifestNextToAssemblySaysFree()
            {
                var folder = System.IO.Path.GetDirectoryName(Location);
                if (string.IsNullOrEmpty(folder)) return false;
                var path = System.IO.Path.Combine(folder, "contextindex-plugin.json");
                return System.IO.File.Exists(path) && System.IO.File.ReadAllText(path).Contains("\"free\"", StringComparison.Ordinal);
            }

            public Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiContent.Empty);
        }
        """;

    private static string Manifest(string id, string pricing) => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Night theme", "version": "1.0.0", "publisher": { "name": "Sample publisher" },
          "license": "LicenseRef-ContextIndex-SAL-1.1", "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "ui-contributions" ], "activation": { "requiresRestart": false }, "pricing": {{pricing}}
        }
        """;

    /// <summary>Where the plugin reads whether it is free: the host (plugin API 1.6) or, like Dark Mode 1.0.0, the manifest next to its assembly.</summary>
    private const string FromHost = "host?.Pricing?.Model == PluginPricingModels.Free";
    private const string FromManifestFile = "ManifestNextToAssemblySaysFree()";

    private byte[] Package(string id, string pricing, string free = FromHost)
    {
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var source = PluginSource.Replace("%ID%", id, StringComparison.Ordinal).Replace("%KEY%", publisher.PublicKey, StringComparison.Ordinal)
            .Replace("%FREE%", free, StringComparison.Ordinal);
        return TestPackages.PackForCurrentHost(new Dictionary<string, byte[]>
        {
            ["Test.Themes.dll"] = TestPackages.Compile("Test.Themes", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(Manifest(id, pricing)),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
    }

    private async Task InstallAndApproveAsync(string id, string pricing, string free = FromHost)
    {
        var content = new ByteArrayContent(Package(id, pricing, free));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var upload = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=night.cipkg", content, Ct);
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == id && p.GetProperty("fileOnDisk").GetBoolean());
        var approval = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = id,
        }, Ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, await approval.Content.ReadAsStringAsync(Ct));
    }

    private async Task SelectAsync(string id)
    {
        var response = await admin.PutAsJsonAsync("/api/v1/admin/extension-points/ui-contributions/selection",
            new { keys = new[] { id + "/appearance" } }, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<string> StylesheetAsync() => await (await admin.GetAsync("/plugin-themes.css", Ct)).Content.ReadAsStringAsync(Ct);

    [Fact]
    public async Task A_free_theme_plugin_approved_and_selected_while_the_host_runs_is_offered_at_once_without_a_licence()
    {
        const string id = "acme.night-free";
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged() => changed.TrySetResult();
        Ui.Changed += OnChanged;
        try
        {
            await InstallAndApproveAsync(id, """{ "model": "free", "mayBecomePaid": false }""");
            // Installed and approved, not selected yet: no theme, and the switch knows why (it does not ask to install the plugin).
            Assert.Empty(await Ui.ThemesAsync(Ct));
            Assert.Equal(new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = id + "/appearance" }, await Ui.ThemePluginStateAsync(id, Ct));
            Assert.Equal(UiThemePluginState.NotActive, await Ui.ThemePluginStateAsync("acme.not-installed", Ct));

            await factory.Services.GetRequiredService<ExtensionPointHost>().AddToSelectionAsync(
                ContextIndex.Core.Security.AccessScope.LocalAdministrator("admin"), "ui-contributions", id + "/appearance", ExtensionSelectionSources.ThemeDialog, Ct);
            // Open pages are told (the theme switch reads the themes again without a reload).
            await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

            // Offered at once: no licence, whether or not the licence check after the activation has reported its "missing" state yet.
            Assert.Null(Runtime.LicenseRefusal(id));
            var theme = Assert.Single(await Ui.ThemesAsync(Ct));
            Assert.Equal((id + "/night", "dark"), (theme.Id, theme.Base));
            Assert.Equal(new UiThemePluginState(true, null, null) { SelectionKey = id + "/appearance" }, await Ui.ThemePluginStateAsync(id, Ct));
            var css = await StylesheetAsync();
            Assert.Contains($":root[data-ci-theme=\"{id}/night\"] {{ color-scheme: dark;", css, StringComparison.Ordinal);
            Assert.Contains("--ci-bg: #101418;", css, StringComparison.Ordinal);

            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (Runtime.LicenseStatus(id) is null || Runtime.IsCheckingLicense(id))
            {
                if (DateTime.UtcNow > deadline) Assert.Fail("The licence check after the activation did not run.");
                await Task.Delay(25, Ct);
            }
            Assert.Equal(PluginLicenseStates.Missing, Runtime.LicenseStatus(id)!.State);
            Assert.Single(await Ui.ThemesAsync(Ct));

            // One version everywhere: the verified manifest's (the store compares it with the catalog), not the plugin code's.
            Assert.Equal("1.0.0", Runtime.Describe().Single(p => p.PluginId == id).Version);

            // The licence check reaches the audit log by itself (the flusher keeps running), without anyone opening the plugins page.
            var auditDeadline = DateTime.UtcNow.AddSeconds(30);
            while (!(await factory.AuditAsync("plugin.license.checked")).Any(a => a.Details?.Contains("free plugin, no licence required", StringComparison.Ordinal) == true))
            {
                if (DateTime.UtcNow > auditDeadline) Assert.Fail("The licence check after the activation was not audited without opening the plugins page.");
                await Task.Delay(100, Ct);
            }
        }
        finally
        {
            Ui.Changed -= OnChanged;
        }
    }

    [Fact]
    public async Task A_paid_theme_plugin_without_a_licence_is_withheld_with_the_reason_and_the_host_passes_the_pricing()
    {
        const string id = "acme.night-paid";
        await InstallAndApproveAsync(id, """{ "model": "paid", "mayBecomePaid": false }""");
        await SelectAsync(id);
        var contribution = Runtime.ExtensionContributions.Single(c => c.PluginId == id);
        Assert.Equal(PluginPricingModels.Paid, contribution.Host?.Pricing?.Model);

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (Runtime.LicenseStatus(id) is null || Runtime.IsCheckingLicense(id))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The licence check after the activation did not run.");
            await Task.Delay(25, Ct);
        }
        Assert.Empty(await Ui.ThemesAsync(Ct));
        var state = await Ui.ThemePluginStateAsync(id, Ct);
        Assert.Equal((true, UiThemeWithheld.Licence), (state.Active, state.Withheld));
        Assert.Contains("needs a licence", state.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain($"data-ci-theme=\"{id}/night\"", await StylesheetAsync(), StringComparison.Ordinal);
    }

    /// <summary>
    /// What a restart does (as in PluginRestartTests): read the database approvals before the container is built, then load; with the host's
    /// extension points and UI contributions over the restarted runtime (the selection is the stored one). No licence check has run yet.
    /// </summary>
    private (PluginRuntime Runtime, UiContributionService Ui) Restart()
    {
        var database = factory.Services.GetRequiredService<EffectiveDatabase>();
        var module = DatabaseBootstrap.Module(factory.Services.GetRequiredService<IReadOnlyList<IDatabaseProviderModule>>(), database.Provider);
        var paths = factory.Services.GetRequiredService<DataPaths>();
        var runtime = new PluginRuntime(factory.Services.GetRequiredService<PluginOptions>(), paths.PluginsDirectory,
            Path.Combine(factory.Root, "native-restart"), NullLogger.Instance, isDevelopment: this.Runtime.IsDevelopment);
        runtime.LoadAtStartup(() => PluginApprovalBootstrap.ReadApprovals(module, database, paths, NullLogger.Instance));
        var state = factory.Services.GetRequiredService<ExtensionStateStore>();
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var host = new ExtensionPointHost(runtime, state, scopes, NullLogger<ExtensionPointHost>.Instance);
        return (runtime, new UiContributionService(host, state, scopes, NullLogger<UiContributionService>.Instance, plugins: runtime));
    }

    [Fact]
    public async Task A_free_theme_plugin_loaded_at_startup_is_offered_before_any_licence_check_without_a_licence()
    {
        const string id = "acme.night-startup";
        await InstallAndApproveAsync(id, """{ "model": "free", "mayBecomePaid": false }""");
        await SelectAsync(id);

        var (runtime, ui) = Restart();
        using (runtime)
        {
            Assert.Equal(PluginRuntimeState.Active, runtime.Describe().Single(p => p.PluginId == id).State);
            // The startup pass has not checked the licence: no status, and none is needed.
            Assert.Null(runtime.LicenseStatus(id));
            Assert.True(runtime.HasLicenseCheck(id));
            Assert.Null(runtime.LicenseRefusal(id));
            var theme = Assert.Single(await ui.ThemesAsync(Ct));
            Assert.Equal(id + "/night", theme.Id);
            Assert.Contains($":root[data-ci-theme=\"{id}/night\"]", (await ui.ThemeStylesheetAsync(Ct)).Css, StringComparison.Ordinal);
            Assert.Equal(new UiThemePluginState(true, null, null) { SelectionKey = id + "/appearance" }, await ui.ThemePluginStateAsync(id, Ct));
        }
    }

    [Fact]
    public async Task A_plugin_that_reads_its_pricing_next_to_its_assembly_counts_itself_paid_and_withholds_its_theme()
    {
        // The owner's case (Dark Mode 1.0.0): free in its manifest, installed, approved, selected, the host needs no licence - but the plugin
        // looks for its manifest next to its assembly, which the host loaded from verified bytes (no location), counts itself paid and says
        // "unavailable" without a licence. Fixed in the plugin by IPluginHost.Pricing; the theme switch now says why instead of "install it".
        const string id = "acme.night-file";
        await InstallAndApproveAsync(id, """{ "model": "free", "mayBecomePaid": false }""", FromManifestFile);
        await SelectAsync(id);
        Assert.True(File.Exists(Path.Combine(factory.Plugins, id, PluginPackageArchive.ManifestFileName)), "the manifest is on disk next to the plugin");
        Assert.Null(Runtime.LicenseRefusal(id));

        Assert.Empty(await Ui.ThemesAsync(Ct));
        var state = await Ui.ThemePluginStateAsync(id, Ct);
        Assert.Equal((true, UiThemeWithheld.Unavailable), (state.Active, state.Withheld));
        Assert.Contains("no usable licence", state.Problem, StringComparison.Ordinal);
        Assert.Contains("assembly location: ''", state.Problem, StringComparison.Ordinal);
    }
}
