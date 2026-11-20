using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Signing;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>Plugin package upload, trusted publishers and the license panel: rendering, states, warnings and localization.</summary>
public sealed class PluginPackageUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public PluginPackageUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static PluginLicenseInfo License(PluginLicenseStatus? status, bool installed = true) => new(installed, Licensed: true, "example.cilic", new string('a', 64),
        DateTimeOffset.UtcNow.AddDays(-1), "admin", status?.LicenseId, status?.Licensee, status?.ValidUntil, status?.BoundInstanceId, status?.Features ?? [], "trusted", status);

    [Fact]
    public void A_valid_license_shows_licensee_validity_binding_and_features()
    {
        var status = new PluginLicenseStatus(PluginLicenseStates.Valid, "Licensed to Example GmbH.", DateTimeOffset.UtcNow, "LIC-1", "Example GmbH",
            new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 2, 14, 0, 0, 0, TimeSpan.Zero), "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", ["export"]);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines").Add(c => c.License, License(status)));
        Assert.Equal("Valid", Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.Equal("Example GmbH", Dom.One(cut, "[data-testid=plugin-license-licensee]").TextContent.Trim());
        Assert.Contains("6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("export", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Signed by a trusted publisher", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Replace license file", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-license-message]"));
        Assert.NotNull(Dom.One(cut, "[data-testid=plugin-license-remove]"));
    }

    [Theory]
    [InlineData(PluginLicenseStates.TamperingSuspected, "Tampering suspected")]
    [InlineData(PluginLicenseStates.Expired, "Expired")]
    [InlineData(PluginLicenseStates.WrongInstance, "Other installation")]
    [InlineData(PluginLicenseStates.Missing, "No license")]
    public void Unusable_licenses_explain_why_and_that_data_is_kept(string state, string label)
    {
        var status = new PluginLicenseStatus(state, "Reason given by the plugin.", DateTimeOffset.UtcNow);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines").Add(c => c.License, License(status, installed: state != PluginLicenseStates.Missing)));
        Assert.Equal(label, Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        var message = Dom.One(cut, "[data-testid=plugin-license-message]").TextContent;
        Assert.Contains("Reason given by the plugin.", message, StringComparison.Ordinal);
        Assert.Contains("existing data and index results are kept", message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_license_panel_is_localized()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var status = new PluginLicenseStatus(PluginLicenseStates.Grace, "Abgelaufen.", DateTimeOffset.UtcNow, "LIC-1", "Beispiel GmbH");
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "acme.lines").Add(c => c.License, License(status)));
        Assert.Equal("Kulanzzeit", Dom.One(cut, "[data-testid=plugin-license-state]").TextContent.Trim());
        Assert.Contains("Lizenzdatei ersetzen", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Lizenznehmer", cut.Markup, StringComparison.Ordinal);
    }

    private static TrustedPublisherInfo Key(string source, string name)
    {
        var pair = PublisherKeys.Generate();
        return new TrustedPublisherInfo(source == PublisherKeySources.Database ? Guid.NewGuid() : null, source, name, pair.Fingerprint, pair.Algorithm, pair.PublicKey,
            source == PublisherKeySources.Database ? "admin" : null, source == PublisherKeySources.Database ? DateTimeOffset.UtcNow : null, null);
    }

    [Fact]
    public void Trusted_publishers_show_fingerprints_sources_and_only_removable_keys_have_actions()
    {
        var added = Key(PublisherKeySources.Database, "Acme Ltd");
        var configured = Key(PublisherKeySources.Configuration, "Configured Inc");
        var cut = context.Render<PluginPublisherKeys>(p => p
            .Add(c => c.Publishers, [added, configured])
            .Add(c => c.Policy, new PluginPackagePolicy(false, false, 64)));
        var fingerprints = Dom.All(cut, "[data-testid=plugin-publisher-fingerprint]").Select(f => f.TextContent.Trim()).ToList();
        Assert.Equal([PublisherKeys.FormatFingerprint(added.Fingerprint), PublisherKeys.FormatFingerprint(configured.Fingerprint)], fingerprints);
        Assert.Contains("Configuration (read-only)", cut.Markup, StringComparison.Ordinal);
        Assert.Single(Dom.All(cut, "button[aria-label^='Remove publisher key']"));
        Assert.Contains("No official publisher key is built into this version", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-policy-warning]"));
        Assert.False(Dom.One(cut, "input[type=checkbox]").HasAttribute("checked"));
    }

    [Fact]
    public void The_package_policy_warns_when_unverified_packages_are_allowed_and_is_locked_by_the_deployment()
    {
        var allowed = context.Render<PluginPublisherKeys>(p => p.Add(c => c.Publishers, []).Add(c => c.Policy, new PluginPackagePolicy(true, false, 64)));
        Assert.Contains("Unverified packages can be installed", Dom.One(allowed, "[data-testid=plugin-policy-warning]").TextContent, StringComparison.Ordinal);
        Assert.Contains("No publisher keys are trusted yet.", allowed.Markup, StringComparison.Ordinal);

        var locked = context.Render<PluginPublisherKeys>(p => p.Add(c => c.Publishers, []).Add(c => c.Policy, new PluginPackagePolicy(true, true, 64)));
        Assert.True(Dom.One(locked, "input[type=checkbox]").HasAttribute("disabled"));
        Assert.Contains("RequireTrustedSignature", locked.Markup, StringComparison.Ordinal);
        Assert.Empty(Dom.All(locked, "[data-testid=plugin-policy-warning]"));
    }

    [Fact]
    public void The_upload_zone_accepts_packages_and_rejects_oversized_files_before_uploading()
    {
        var cut = context.Render<PluginPackageUpload>(p => p.Add(c => c.MaxMegabytes, 1));
        var input = Dom.One(cut, "[data-testid=plugin-upload-input]");
        Assert.Equal(".cipkg,.zip", input.GetAttribute("accept"));
        Assert.Contains("Packages up to 1 MB.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal("plugin-upload-status", input.GetAttribute("aria-describedby"));
        cut.FindComponent<Microsoft.AspNetCore.Components.Forms.InputFile>().UploadFiles(
            InputFileContent.CreateFromBinary(new byte[2 * 1024 * 1024], "big.cipkg"));
        Assert.Contains("larger than 1 MB", Dom.One(cut, "[data-testid=plugin-upload-error]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-upload-progress]"));
    }
}
