// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Modules.Identity;
using ContextIndex.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>The optional ContextIndex Cloud step of the first-run setup (<c>/account/setup/cloud</c>) against a local fake cloud.</summary>
public sealed class SetupCloudStepTests
{
    private const string Page = "/account/setup/cloud";

    private sealed class CloudFactory : WebTestFactory
    {
        public FakeCloud Cloud { get; } = new(CloudClient.HostVersion, TimeProvider.System);

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = Cloud.Key.PublicKey,
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
    }

    /// <summary>The first administrator, signed in, with the recovery codes saved (as when the setup reaches this step).</summary>
    private static async Task<HttpClient> AdministratorAsync(WebTestFactory factory)
    {
        await factory.EnsureAdminAsync();
        var client = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var codes = await client.GetStringAsync("/account/recovery-codes");
        if (Regex.Match(codes, "name=\"batch\" value=\"([0-9a-f]{32})\"") is { Success: true } batch)
        {
            await PostAsync(client, "/account/recovery-codes/confirm", "/account/recovery-codes",
                new() { ["batch"] = batch.Groups[1].Value, ["saved"] = "true", ["returnUrl"] = "/" });
        }
        return client;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string formPage, Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = await WebTestFactory.AntiforgeryTokenAsync(client, formPage);
        return await client.PostAsync(path, new FormUrlEncodedContent(form));
    }

    // The token of the e-mail step's form: the cloud step has no form once the server is linked.
    private static Task<HttpResponseMessage> IntentAsync(HttpClient client, string intent) => PostAsync(client, Page, "/account/setup/email", new() { ["intent"] = intent });

    private static async Task<List<string>> AuditActionsAsync(WebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Select(a => a.Action).ToListAsync();
    }

    [Fact]
    public async Task The_email_step_leads_to_the_cloud_step_which_makes_no_request_until_asked()
    {
        await using var factory = new CloudFactory();
        var client = await AdministratorAsync(factory);
        var email = await PostAsync(client, "/account/setup/email", "/account/setup/email", new() { ["intent"] = "skip" });
        Assert.Equal(Page, email.Headers.Location?.ToString());
        factory.Cloud.Calls.Clear();

        var html = await client.GetStringAsync(Page);
        Assert.Contains("data-testid=\"setup-cloud-link\"", html, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"setup-cloud-skip\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Cloud.Calls, c => c.Path.StartsWith("/api/v1/device", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Skipping_is_confirmed_audited_and_does_not_link()
    {
        await using var factory = new CloudFactory();
        var client = await AdministratorAsync(factory);

        var response = await IntentAsync(client, "skip");

        Assert.Equal(Page + "?skipped=1", response.Headers.Location?.ToString());
        var html = await client.GetStringAsync(Page + "?skipped=1");
        Assert.Contains("data-testid=\"setup-cloud-skipped\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/admin/plugins/store\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Cloud.Calls, c => c.Path.StartsWith("/api/v1/device", StringComparison.Ordinal));
        var actions = await AuditActionsAsync(factory);
        Assert.Contains("setup.cloud-link-skipped", actions);
        Assert.DoesNotContain("cloud.link-started", actions);
    }

    [Fact]
    public async Task Linking_uses_the_device_flow_and_the_step_shows_the_account_once_approved()
    {
        await using var factory = new CloudFactory();
        var client = await AdministratorAsync(factory);

        Assert.Equal(Page, (await IntentAsync(client, "link")).Headers.Location?.ToString());
        var pending = await client.GetStringAsync(Page);
        Assert.Contains("BCDF-GHJK", pending, StringComparison.Ordinal);
        Assert.Contains("data-ci-submit-every=", pending, StringComparison.Ordinal);

        factory.Cloud.ApproveLink();
        // The poll respects the cloud's interval.
        await Task.Delay(TimeSpan.FromSeconds(6), TestContext.Current.CancellationToken);
        await IntentAsync(client, "check");
        var linked = await client.GetStringAsync(Page);
        Assert.Contains("data-testid=\"setup-cloud-linked\"", linked, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ci-submit-every=", linked, StringComparison.Ordinal);
        var actions = await AuditActionsAsync(factory);
        Assert.Contains("cloud.link-started", actions);
        Assert.Contains("cloud.linked", actions);

        // "Skip" never removes an existing link.
        await IntentAsync(client, "skip");
        Assert.DoesNotContain("cloud.unlinked", await AuditActionsAsync(factory));
    }

    [Fact]
    public async Task Skipping_while_the_approval_is_pending_cancels_the_link()
    {
        await using var factory = new CloudFactory();
        var client = await AdministratorAsync(factory);
        await IntentAsync(client, "link");

        await IntentAsync(client, "skip");

        Assert.DoesNotContain("BCDF-GHJK", await client.GetStringAsync(Page + "?skipped=1"), StringComparison.Ordinal);
        var actions = await AuditActionsAsync(factory);
        Assert.Contains("cloud.unlinked", actions);
        Assert.Contains("setup.cloud-link-skipped", actions);
    }

    [Fact]
    public async Task Without_commerce_the_setup_has_no_cloud_step()
    {
        await using var factory = new WebTestFactory();
        var client = await AdministratorAsync(factory);

        var email = await PostAsync(client, "/account/setup/email", "/account/setup/email", new() { ["intent"] = "skip" });
        Assert.Equal("/", email.Headers.Location?.ToString());
        var page = await client.GetAsync(Page);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }
}
