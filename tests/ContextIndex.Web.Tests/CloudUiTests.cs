using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The ContextIndex Cloud in the UI: with the release switch off the section renders nothing (the page looks as before); the licence panel shows
/// the non-commercial confirmation, the user seats and the automatic renewal of cloud licences only when the licence has them.
/// </summary>
public sealed class CloudUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly ContextIndexOptions options = new();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    public CloudUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(options);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    [Fact]
    public void With_the_release_switch_off_the_cloud_section_renders_nothing()
    {
        Assert.False(options.Commerce.Enabled);
        var cut = context.Render<PluginCloudSection>();
        Assert.Equal("", cut.Markup.Trim());
    }

    private static PluginLicenseInfo License(LicenseNonCommercial? nonCommercial, int? userSeats, bool autoRenewed)
    {
        var expires = DateTimeOffset.UtcNow.AddDays(20);
        var account = new PluginLicenseAccountInfo("cloud", LicenseEmailRules.AnyAdministrator, "installation-1@personal.contextindex.invalid", true, "this installation",
            "A free Personal licence issued to this installation without an account.", []);
        var seats = new PluginLicenseSeatsInfo(1, LicenseSeatKinds.Installation, "6f0c3a5e-2b1d-4c8e-9a7f-0123456789ab", "0123456789abcdef0123456789abcdef",
            new PluginSeatInfo(1, "admin@example.org", "certificate", "CERT-1", DateTimeOffset.UtcNow), [], [], [], []);
        var details = new PluginLicenseDetails(new LicenseCustomer("installation-1@personal.contextindex.invalid"), ["contextindex.npu-acceleration"],
            nonCommercial is null ? LicenseEditions.Business : LicenseEditions.Personal, "SUB-1", null, DateTimeOffset.UtcNow.AddDays(-10), null, 0,
            "https://account.contextindex.ch/license", new string('a', 64), seats, account, new PluginLicenseActivationInfo("account.contextindex.ch", false, false), null,
            nonCommercial, userSeats, autoRenewed);
        return new PluginLicenseInfo(true, false, "personal.cilic", new string('b', 64), DateTimeOffset.UtcNow, "system", "LIC-1", "ContextIndex Personal", expires, null, [],
            "trusted", null, PluginLicenseStates.Valid, 20, 7, 2, details, PluginLicenseStates.Valid, "Valid.");
    }

    [Fact]
    public void A_free_personal_licence_shows_its_non_commercial_confirmation_and_that_it_needs_the_internet_now_and_then()
    {
        var confirmed = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration")
            .Add(c => c.License, License(new LicenseNonCommercial(confirmed, "2026-11", confirmed.AddYears(1)), null, autoRenewed: true)));
        var nonCommercial = Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']").TextContent;
        Assert.Contains("Non-commercial use only", nonCommercial, StringComparison.Ordinal);
        Assert.Contains("licence terms 2026-11", nonCommercial, StringComparison.Ordinal);
        var renewal = Dom.One(cut, "[data-testid=plugin-license-auto-renewal]").TextContent;
        Assert.Contains("renewed automatically every 30 days while this server is online", renewal, StringComparison.Ordinal);
        Assert.Contains("its data stays", renewal, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']"));
        Assert.Contains("Matches the account this installation", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_business_licence_shows_its_user_seats_and_the_grace_after_the_expiry()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration").Add(c => c.License, License(null, 5, autoRenewed: true)));
        Assert.Equal("Userseats5", Dom.One(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']").TextContent.Replace("\n", "").Replace(" ", ""));
        Assert.Contains("plus the grace period", Dom.One(cut, "[data-testid=plugin-license-auto-renewal]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']"));
    }

    [Fact]
    public void A_licence_without_the_new_members_looks_as_before()
    {
        var cut = context.Render<PluginLicensePanel>(p => p.Add(c => c.PluginId, "contextindex.npu-acceleration").Add(c => c.License, License(null, null, autoRenewed: false)));
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.non-commercial']"));
        Assert.Empty(Dom.All(cut, "[data-ui-id='admin.plugins.assemblies.card.license.user-seats']"));
        Assert.Empty(Dom.All(cut, "[data-testid=plugin-license-auto-renewal]"));
    }
}
