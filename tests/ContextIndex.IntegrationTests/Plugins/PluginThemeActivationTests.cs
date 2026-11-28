using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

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
        factory = new PackageWebFactory();
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        publisher = PublisherKeys.Generate();
        var trusted = await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers",
            new { name = "Sample publisher", publicKey = publisher.PublicKey, expectedFingerprint = publisher.Fingerprint }, Ct);
        Assert.True(trusted.IsSuccessStatusCode, await trusted.Content.ReadAsStringAsync(Ct));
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
            public string Version => "1.0.0";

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
                var free = host?.Pricing?.Model == PluginPricingModels.Free;
                if (free) return UiAvailability.All;
                var status = await guard.CheckAsync(cancellationToken: cancellationToken);
                return status.IsUsable ? UiAvailability.All : new UiAvailability(false, Reason: "no usable licence (" + status.State + ")");
            }

            public Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiContent.Empty);
        }
        """;

    private static string Manifest(string id, string pricing) => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Night theme", "version": "1.0.0", "publisher": { "name": "Sample publisher" },
          "license": "LicenseRef-ContextIndex-SAL-1.0", "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "ui-contributions" ], "activation": { "requiresRestart": false }, "pricing": {{pricing}}
        }
        """;

    private byte[] Package(string id, string pricing)
    {
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var source = PluginSource.Replace("%ID%", id, StringComparison.Ordinal).Replace("%KEY%", publisher.PublicKey, StringComparison.Ordinal);
        return TestPackages.Pack(new Dictionary<string, byte[]>
        {
            ["Test.Themes.dll"] = TestPackages.Compile("Test.Themes", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(Manifest(id, pricing)),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
    }

    private async Task InstallAndApproveAsync(string id, string pricing)
    {
        var content = new ByteArrayContent(Package(id, pricing));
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
            Assert.Equal(new UiThemePluginState(true, UiThemeWithheld.NotSelected, null), await Ui.ThemePluginStateAsync(id, Ct));
            Assert.Equal(UiThemePluginState.NotActive, await Ui.ThemePluginStateAsync("acme.not-installed", Ct));

            await SelectAsync(id);
            // Open pages are told (the theme switch reads the themes again without a reload).
            await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

            // Offered at once: no licence, whether or not the licence check after the activation has reported its "missing" state yet.
            Assert.Null(Runtime.LicenseRefusal(id));
            var theme = Assert.Single(await Ui.ThemesAsync(Ct));
            Assert.Equal((id + "/night", "dark"), (theme.Id, theme.Base));
            Assert.Equal(new UiThemePluginState(true, null, null), await Ui.ThemePluginStateAsync(id, Ct));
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
}
