using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// The licence check a plugin registers runs once right after its activation (approval, install, startup), in the background: a free plugin
/// with a licence guard is usable at once without a licence, a paid plugin without one says that it needs a licence (not "not reported yet"),
/// and a licence installed before the approval is valid as soon as the plugin is active.
/// </summary>
public sealed class PluginLicenceActivationTests : IAsyncLifetime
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

    private const string PluginSource = """
        using ContextIndex.Core.Plugins;
        using ContextIndex.Plugins.Licensing;

        namespace Test.Guarded;

        public sealed class GuardedPlugin : IContextIndexPlugin
        {
            public string Id => "%ID%";
            public string DisplayName => "Guarded figures";
            public string Version => "1.0.0";

            public void Register(IPluginRegistration registration)
            {
                // The guard registers the plugin's licence check with the host (like the Dark Mode plugin, free or paid).
                var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
                {
                    PluginId = Id, PublisherPublicKeys = ["%KEY%"], ClockSecret = System.Text.Encoding.UTF8.GetBytes("test-guarded-clock-secret-0123456789"),
                });
                registration.AddExtension(new GuardedFigures());
            }
        }

        public sealed class GuardedFigures : ITopBarIndicatorProvider
        {
            public string Id => "figures";
            public string DisplayName => "Guarded figures";

            public Task<TopBarIndicatorResult> GetFiguresAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new TopBarIndicatorResult([new TopBarFigure("one", "One", 1)]));

            public Task<TopBarSettingsForm> GetSettingsAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new TopBarSettingsForm("Guarded", null, []));
        }
        """;

    private static string Manifest(string id, string? pricing) => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Guarded figures", "version": "1.0.0", "publisher": { "name": "Sample publisher" },
          "license": "LicenseRef-ContextIndex-SAL-1.0", "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "top-bar-indicators" ], "activation": { "requiresRestart": false }{{(pricing is null ? "" : ", \"pricing\": " + pricing)}}
        }
        """;

    private byte[] Package(string id, string? pricing)
    {
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var source = PluginSource.Replace("%ID%", id, StringComparison.Ordinal).Replace("%KEY%", publisher.PublicKey, StringComparison.Ordinal);
        return TestPackages.Pack(new Dictionary<string, byte[]>
        {
            ["Test.Guarded.dll"] = TestPackages.Compile("Test.Guarded", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(Manifest(id, pricing)),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
    }

    private async Task InstallAndApproveAsync(string id, string? pricing, Func<Task>? beforeApproval = null)
    {
        var content = new ByteArrayContent(Package(id, pricing));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var upload = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=guarded.cipkg", content, Ct);
        Assert.True(upload.StatusCode == HttpStatusCode.OK, await upload.Content.ReadAsStringAsync(Ct));
        if (beforeApproval is not null) await beforeApproval();
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == id && p.GetProperty("fileOnDisk").GetBoolean());
        var approval = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = id,
        }, Ct);
        Assert.True(approval.StatusCode == HttpStatusCode.OK, await approval.Content.ReadAsStringAsync(Ct));
        Assert.True(Runtime.HasLicenseCheck(id));
    }

    /// <summary>Waits for the background check after the activation (its result is recorded before the call returns).</summary>
    private async Task<PluginLicenseStatus> CheckedAsync(string id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (Runtime.LicenseStatus(id) is null || Runtime.IsCheckingLicense(id))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The licence check after the activation did not run.");
            await Task.Delay(25, Ct);
        }
        return Runtime.LicenseStatus(id)!;
    }

    private async Task<JsonElement> ContributionAsync(string id)
    {
        var points = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/extension-points", Ct);
        return points.EnumerateArray().SelectMany(p => p.GetProperty("contributions").EnumerateArray())
            .Single(c => c.GetProperty("pluginId").GetString() == id);
    }

    private async Task<string> InstanceAsync() => (await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct)).GetProperty("instanceId").GetString()!;

    private async Task UploadLicenceAsync(string id, LicensePayload payload)
    {
        var response = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{id}?fileName=guarded.cilic",
            new ByteArrayContent(LicenseIssuer.Issue(payload, publisher.PrivateKeyPem)), Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_free_plugin_with_a_licence_guard_is_usable_right_after_its_approval_without_a_licence()
    {
        const string id = "acme.guarded-free";
        await InstallAndApproveAsync(id, """{ "model": "free", "mayBecomePaid": false }""");
        // Usable at once: a free plugin needs no licence, even before its check has run.
        Assert.True(Runtime.IsFree(id));
        Assert.False(Runtime.RequiresLicense(id));
        Assert.Null(Runtime.LicenseRefusal(id));
        var contribution = await ContributionAsync(id);
        Assert.True(contribution.GetProperty("usable").GetBoolean(), contribution.ToString());

        // The check still ran after the activation (audited, system), reporting the missing licence without blocking anything.
        Assert.Equal(PluginLicenseStates.Missing, (await CheckedAsync(id)).State);
        Assert.True((await ContributionAsync(id)).GetProperty("usable").GetBoolean());
        await WaitForAuditAsync("plugin.license.checked", id);
    }

    [Fact]
    public async Task A_paid_plugin_without_a_licence_says_that_it_needs_one_and_a_trial_makes_it_usable()
    {
        const string id = "acme.guarded-paid";
        await InstallAndApproveAsync(id, """{ "model": "paid", "mayBecomePaid": false }""");
        Assert.True(Runtime.RequiresLicense(id));
        Assert.Equal(PluginLicenseStates.Missing, (await CheckedAsync(id)).State);
        var refused = await ContributionAsync(id);
        Assert.False(refused.GetProperty("usable").GetBoolean());
        var problem = refused.GetProperty("licenseProblem").GetString()!;
        Assert.Contains("needs a licence", problem, StringComparison.Ordinal);
        Assert.Contains("trial", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("not reported", problem, StringComparison.Ordinal);

        // A development trial (the licensing library's format) makes it usable.
        await UploadLicenceAsync(id, LicenseTrials.Payload(id, "trial@example.org", await InstanceAsync(), DateTimeOffset.UtcNow.AddMinutes(-5), 3));
        Assert.True(Runtime.LicenseStatus(id)!.Trial);
        Assert.True((await ContributionAsync(id)).GetProperty("usable").GetBoolean());
    }

    [Fact]
    public async Task A_licence_installed_before_the_approval_is_valid_as_soon_as_the_plugin_is_active()
    {
        const string id = "acme.guarded-early";
        await InstallAndApproveAsync(id, null, beforeApproval: async () => await UploadLicenceAsync(id, new LicensePayload
        {
            LicenseId = "LIC-EARLY-1", PluginId = id, Licensee = "Example GmbH", InstanceId = await InstanceAsync(), IssuedAt = DateTimeOffset.UtcNow.AddDays(-1),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30), Features = ["top-bar-indicators"],
        }));
        Assert.Equal(PluginLicenseStates.Valid, (await CheckedAsync(id)).State);
        Assert.True((await ContributionAsync(id)).GetProperty("usable").GetBoolean());
        var plugin = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct)).GetProperty("plugins").EnumerateArray()
            .First(p => p.GetProperty("expectedPluginId").GetString() == id);
        Assert.Equal(PluginLicenseStates.Valid, plugin.GetProperty("license").GetProperty("status").GetProperty("state").GetString());
    }

    [Fact]
    public async Task Plugins_loaded_at_startup_are_checked_by_the_startup_pass()
    {
        const string id = "acme.guarded-startup";
        await InstallAndApproveAsync(id, """{ "model": "paid", "mayBecomePaid": false }""");
        await CheckedAsync(id);
        // A second pass checks only plugins that have not reported yet: nothing to do now.
        Assert.Equal(0, await Runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
    }

    private async Task WaitForAuditAsync(string action, string target)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            // The runtime queues its events; the plugin page flushes them to the audit log.
            await admin.GetAsync("/api/v1/admin/plugins", Ct);
            if ((await factory.AuditAsync(action)).Any(a => a.Details?.Contains("after activation", StringComparison.Ordinal) == true)) return;
            if (DateTime.UtcNow > deadline) Assert.Fail($"No audit event {action} for {target}.");
            await Task.Delay(50, Ct);
        }
    }
}
