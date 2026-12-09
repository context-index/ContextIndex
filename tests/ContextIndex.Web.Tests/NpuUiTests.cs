// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The NPU option (general and per model) in its states: no NPU (disabled), a model that cannot run on an NPU (disabled with the reason),
/// the NPU plugin missing (offered: switching it on opens where to get one, nothing changes), supported (works).
/// Not parallel with the other resource-limit tests: the NPU evaluators and the policy are process-wide.
/// </summary>
[Collection(ResourceLimitsUiTests.Collection)]
public sealed class NpuUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private GpuUtilizationReading reading = GpuUtilizationReading.None;

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    private sealed class Settings(SystemSettings value) : ISettingsStore
    {
        public SystemSettings? Saved { get; private set; }
        public Task<SystemSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(value.Clone());
        public Task SaveAsync(SystemSettings settings, string? actor, CancellationToken cancellationToken = default)
        {
            Saved = settings.Clone();
            return Task.CompletedTask;
        }
    }

    private sealed class Gpus(Func<GpuUtilizationReading> current) : IGpuUtilizationSource
    {
        public GpuUtilizationReading Current => current();
        public IReadOnlyDictionary<string, double> AverageUtilization(TimeSpan window) => new Dictionary<string, double>();
    }

    private static readonly GpuMetrics Npu = new()
    {
        Id = "luid:0x00000000_0x0002e416", Name = "NPU Compute Accelerator Device", Source = "dxcore", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu,
        Vendor = GpuVendorCodes.Amd, Luid = "0x00000000_0x0002e416",
    };

    public NpuUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton<IGpuUtilizationSource>(_ => new Gpus(() => reading));
        context.Services.AddSingleton(new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, 4)));
        context.Services.AddSingleton(new Core.Usage.FeatureUsageCounters { Enabled = true });
    }

    public async ValueTask DisposeAsync()
    {
        Infrastructure.Resources.EmbeddingNpuSupport.Register();
        ResourceLimits.Configure(ResourceLimitPolicy.Default);
        await context.DisposeAsync();
    }

    /// <summary>The embedding runtime answers <paramref name="reason"/> for every model except Qwen3 (incompatible).</summary>
    private static void Embedding(string reason) => NpuSupport.Register(ModelKinds.Embedding, model =>
        model == "qwen3-embedding-0.6b"
            ? new NpuSupportStatus(ModelKinds.Embedding, false, NpuSupportReasons.ModelIncompatible, "a decoder model with a key/value cache cannot be compiled for the fixed shapes of an NPU", model)
            : new NpuSupportStatus(ModelKinds.Embedding, reason == NpuSupportReasons.Supported, reason, null, model));

    private IRenderedComponent<ResourceLimitsPanel> Panel(SystemSettings settings)
    {
        context.Services.AddSingleton<ISettingsStore>(new Settings(settings));
        context.Services.AddScoped<ResourceLimitStatusService>();
        return context.Render<ResourceLimitsPanel>(p => p.Add(c => c.Settings, settings));
    }

    [Fact]
    public void Without_the_plugin_switching_the_NPU_on_shows_where_to_get_it_and_changes_nothing()
    {
        reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Npu], "available");
        Embedding(NpuSupportReasons.PluginRequired);
        var settings = new SystemSettings();
        var cut = Panel(settings);
        cut.WaitForAssertion(() => Assert.False(One(cut, "#settings-use-npu").HasAttribute("disabled")), TestHost.Wait);
        Assert.Contains("possible with an NPU plugin", One(cut, "[data-testid=resource-limits-npu-note]").TextContent, StringComparison.Ordinal);
        Assert.Equal(NpuPluginDialog.StoreLink, One(cut, "[data-testid=resource-limits-npu-plugin]").GetAttribute("href"));

        One(cut, "#settings-use-npu").Change(true);
        var dialog = cut.WaitForElement("[data-testid=npu-plugin-dialog]", TestHost.Wait);
        Assert.Contains("Your NPU can run this model. NPU acceleration is provided by a plugin.", dialog.TextContent, StringComparison.Ordinal);
        Assert.Equal("admin.settings.resource-limits.npu.plugin", One(cut, "[data-testid=npu-plugin-text]").GetAttribute("data-ui-id"));
        Assert.False(settings.UseNpu);
        var usage = context.Services.GetRequiredService<Core.Usage.FeatureUsageCounters>();
        Assert.Contains(usage.Snapshot(), c => c.Key == "feature:plugins.upsell.npu.shown");

        // A real button (no link): it closes the dialog first, then opens the plugin's detail view in the plugin store.
        Assert.Equal("BUTTON", One(cut, "[data-testid=npu-plugin-open]").TagName);
        One(cut, "[data-testid=npu-plugin-open]").Click();
        // Click does not wait for the handler when the renderer is busy with another render (a background reading).
        cut.WaitForAssertion(() => Assert.Contains(usage.Snapshot(), c => c.Key == "feature:plugins.upsell.npu.opened"), TestHost.Wait);
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=npu-plugin-text]")), TestHost.Wait);
        Assert.EndsWith("/admin/plugins/store?plugin=contextindex.npu-acceleration", context.Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void With_the_plugin_and_a_supported_model_the_option_works()
    {
        reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Npu], "available");
        Embedding(NpuSupportReasons.Supported);
        var settings = new SystemSettings();
        var cut = Panel(settings);
        cut.WaitForAssertion(() => Assert.False(One(cut, "#settings-use-npu").HasAttribute("disabled")), TestHost.Wait);
        One(cut, "#settings-use-npu").Change(true);
        // The change handler is asynchronous: under load the setting is applied after Change returns.
        cut.WaitForAssertion(() => Assert.True(settings.UseNpu), TestHost.Wait);
        Assert.Empty(All(cut, "[data-testid=npu-plugin-text]"));
    }

    [Fact]
    public void Without_an_NPU_the_option_is_disabled()
    {
        Embedding(NpuSupportReasons.PluginRequired);
        var cut = Panel(new SystemSettings());
        Assert.True(One(cut, "#settings-use-npu").HasAttribute("disabled"));
        Assert.Equal("Unavailable: this computer has no NPU.", One(cut, "[data-testid=resource-limits-npu-note]").TextContent.Trim());
    }

    /// <summary>
    /// Regression (the merge's E2E run): the NPU support of a host whose services were disposed (another test host stopped, a host shutting
    /// down) threw ObjectDisposedException while the top bar rendered, which ended the circuit of every page. Reading it never throws now:
    /// the top bar shows no NPU figure and the settings page renders.
    /// </summary>
    [Fact]
    public void The_NPU_support_of_a_disposed_host_never_breaks_a_render()
    {
        var data = Path.Combine(Path.GetTempPath(), "ci-npu-ui-" + Guid.NewGuid().ToString("N"));
        var host = new ServiceCollection();
        host.AddSingleton<IDataPaths>(new Infrastructure.Configuration.DataPaths(data));
        host.AddSingleton<Core.Extensions.IExtensionPointResolver>(Core.Extensions.NoExtensionPoints.Instance);
        Infrastructure.Npu.NpuServices.AddNpuSupport(host, new Infrastructure.Configuration.ContextIndexOptions());
        var provider = host.BuildServiceProvider();
        var npu = provider.GetRequiredService<Infrastructure.Npu.NpuExecutionProviders>();
        provider.Dispose();
        try
        {
            var indicator = new Modules.Monitoring.ResourceIndicator { NpuPercent = 12 };
            Assert.Null(SystemIndicator.NpuFigure(indicator, npu));
            Assert.False(npu.PluginActiveSafe());
            _ = npu.Current;

            // The settings page renders with that NPU support registered (the trial line reads it).
            reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Npu], "available");
            Embedding(NpuSupportReasons.PluginRequired);
            context.Services.AddSingleton(npu);
            var cut = Panel(new SystemSettings());
            Assert.NotNull(One(cut, "#settings-use-npu"));
            Assert.Empty(All(cut, "[data-testid=resource-limits-npu-trial]"));
        }
        finally
        {
            try { Directory.Delete(data, recursive: true); }
            catch (IOException) { }
        }
    }

    [Theory]
    [InlineData("multilingual-e5-small-fp16", false, "an NPU plugin")]
    [InlineData("qwen3-embedding-0.6b", true, "decoder model")]
    public void A_models_NPU_choice_is_offered_with_the_plugin_or_disabled_with_the_reason(string model, bool disabled, string note)
    {
        reading = new GpuUtilizationReading(DateTimeOffset.UtcNow, [Npu], "available");
        Embedding(NpuSupportReasons.PluginRequired);
        var store = new Settings(new SystemSettings());
        context.Services.AddSingleton<ISettingsStore>(store);
        context.Services.AddScoped<ResourceLimitStatusService>();
        var cut = context.Render<ModelResourceLimits>(p => p.Add(c => c.Kind, ModelKinds.Embedding).Add(c => c.Model, model).Add(c => c.DisplayName, model));
        One(cut, "[data-testid=model-hardware-limits]").Click();
        cut.WaitForElement("[data-testid=model-hardware-custom]", TestHost.Wait);
        One(cut, "[data-testid=model-hardware-custom]").Change(true);
        cut.WaitForAssertion(() => Assert.Contains(note, One(cut, "[data-testid=model-hardware-npu-note]").TextContent, StringComparison.Ordinal), TestHost.Wait);
        Assert.Equal(disabled, One(cut, "[data-testid=model-hardware-npu]").HasAttribute("disabled"));
        if (disabled) return;

        One(cut, "[data-testid=model-hardware-npu]").Change("on");
        cut.WaitForElement("[data-testid=npu-plugin-dialog]", TestHost.Wait);
        Assert.Equal("inherit", One(cut, "[data-testid=model-hardware-npu]").GetAttribute("value"));
        One(cut, "[data-testid=npu-plugin-cancel]").Click();
        cut.WaitForAssertion(() => Assert.Empty(All(cut, "[data-testid=npu-plugin-text]")), TestHost.Wait);
    }
}
