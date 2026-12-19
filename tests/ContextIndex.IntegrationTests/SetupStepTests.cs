// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The step-by-step first-run setup page: the token step leaves the proof (audited), every refused post keeps the entered values in the
/// browser's draft (never a password in the page), a reload shows them again, the container hint for localhost, and the draft ends with
/// the setup.
/// </summary>
public sealed class SetupStepTests
{
    private const string PgPassword = "Pg-Draft-Secret-4711";
    private const string AdminSecret = "Admin-Draft-Secret-0815";

    private sealed class ContainerFactory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["DOTNET_RUNNING_IN_CONTAINER"] = "true" };
    }

    /// <summary>A server without internet access: the model downloads go to a closed port.</summary>
    private sealed class OfflineFactory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Models:DownloadBaseUrl"] = "http://127.0.0.1:9", ["ContextIndex:Chat:DownloadBaseUrl"] = "http://127.0.0.1:9",
        };
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup?step=token");
        return await client.PostAsync(path, new FormUrlEncodedContent(form));
    }

    /// <summary>Accepts the token in the token step (the browser keeps the proof).</summary>
    private static async Task VerifyTokenAsync(WebTestFactory factory, HttpClient client)
    {
        var response = await PostAsync(client, "/account/setup/token/verify", new() { ["setupToken"] = factory.IssueSetupToken() });
        Assert.Equal("/account/setup?step=database", response.Headers.Location?.ToString());
    }

    private static async Task<List<string>> AuditActionsAsync(WebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Select(a => a.Action).ToListAsync();
    }

    [Fact]
    public async Task The_token_step_refuses_a_wrong_token_and_opens_the_other_steps_with_the_right_one()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("203.0.113.50");
        // Without the token every step shows the token step.
        Assert.Contains("data-step=\"token\"", await client.GetStringAsync("/account/setup?step=administrator"), StringComparison.Ordinal);

        var wrong = await PostAsync(client, "/account/setup/token/verify", new() { ["setupToken"] = "AAAAA-BBBBB-CCCCC-DDDDD" });
        Assert.Equal("/account/setup?error=token", wrong.Headers.Location?.ToString());
        var refused = await client.GetStringAsync("/account/setup?error=token");
        Assert.Contains("id=\"setup-error\"", refused, StringComparison.Ordinal);
        Assert.Contains("data-ci-focus-on-load", refused, StringComparison.Ordinal);
        Assert.Contains("aria-invalid=\"true\"", refused, StringComparison.Ordinal);
        Assert.Contains("href=\"#setupToken\"", refused, StringComparison.Ordinal);

        await VerifyTokenAsync(factory, client);
        var database = await client.GetStringAsync("/account/setup?step=database");
        Assert.Contains("data-step=\"database\"", database, StringComparison.Ordinal);
        Assert.Contains("data-enhance", database, StringComparison.Ordinal);
        // The administrator step opens once the models were chosen.
        Assert.Contains("data-step=\"models\"", await client.GetStringAsync("/account/setup?step=administrator"), StringComparison.Ordinal);
        var actions = await AuditActionsAsync(factory);
        Assert.Contains("setup.token-rejected", actions);
        Assert.Contains("setup.token-accepted", actions);
    }

    [Fact]
    public async Task A_failed_database_test_keeps_the_values_and_the_password_never_returns_to_the_browser()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("203.0.113.51");
        await VerifyTokenAsync(factory, client);

        // A test against a closed port: refused with the reason, the values kept.
        var test = await PostAsync(client, "/account/setup/database", new()
        {
            ["intent"] = "test", ["host"] = "127.0.0.1", ["port"] = "1", ["username"] = "ci_owner", ["password"] = PgPassword,
            ["databaseName"] = "ci_kept", ["sslMode"] = "disable",
        });
        var location = test.Headers.Location?.ToString() ?? "";
        Assert.Equal("/account/setup?database=postgresql&result=1", location);
        foreach (var page in new[] { await client.GetStringAsync(location), await client.GetStringAsync(location) })
        {
            // The same address again (a reload): the values, the problems and the result are shown again.
            Assert.Contains("value=\"127.0.0.1\"", page, StringComparison.Ordinal);
            Assert.Contains("value=\"1\"", page, StringComparison.Ordinal);
            Assert.Contains("value=\"ci_owner\"", page, StringComparison.Ordinal);
            Assert.Contains("value=\"ci_kept\"", page, StringComparison.Ordinal);
            Assert.Contains("value=\"disable\" selected", page, StringComparison.Ordinal);
            Assert.Contains("data-testid=\"setup-test-result\"", page, StringComparison.Ordinal);
            Assert.Contains("data-testid=\"setup-test-failed\"", page, StringComparison.Ordinal);
            Assert.Contains("id=\"setup-error\"", page, StringComparison.Ordinal);
            Assert.Contains("A password is kept for this setup", page, StringComparison.Ordinal);
            Assert.DoesNotContain(PgPassword, page, StringComparison.Ordinal);
            Assert.DoesNotContain(PgPassword, WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        }

        // A later test without typing the password again uses the kept one (no "A password is required."), the cookie holds only an id.
        var again = await PostAsync(client, "/account/setup/database", new()
        {
            ["intent"] = "test", ["host"] = "127.0.0.1", ["port"] = "1", ["username"] = "ci_owner", ["password"] = "", ["databaseName"] = "ci_kept",
        });
        Assert.Equal("/account/setup?database=postgresql&result=2", again.Headers.Location?.ToString());
        var second = await client.GetStringAsync("/account/setup?database=postgresql&result=2");
        Assert.DoesNotContain("A password is required.", second, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"setup-test-failed\"", second, StringComparison.Ordinal);
        foreach (var header in test.Headers.Concat(again.Headers).Where(h => h.Key == "Set-Cookie").SelectMany(h => h.Value))
            Assert.DoesNotContain(PgPassword, header, StringComparison.Ordinal);
        // A later visit of the step (without result=) shows the values but not the old problems.
        var visit = await client.GetStringAsync("/account/setup?database=postgresql");
        Assert.Contains("value=\"ci_owner\"", visit, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"setup-error\"", visit, StringComparison.Ordinal);

        // A validation error is shown at the top and next to its field.
        var invalid = await PostAsync(client, "/account/setup/database", new()
        {
            ["intent"] = "test", ["host"] = "127.0.0.1", ["port"] = "5432", ["username"] = "ci_owner", ["databaseName"] = "bad name",
        });
        var invalidPage = await client.GetStringAsync(invalid.Headers.Location!.ToString());
        Assert.Contains("href=\"#pgDatabase\"", invalidPage, StringComparison.Ordinal);
        Assert.Contains("id=\"pgDatabase-error\"", invalidPage, StringComparison.Ordinal);
        Assert.Contains("value=\"bad name\"", invalidPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_a_container_localhost_shows_the_hint_and_opens_the_docker_notes()
    {
        await using var factory = new ContainerFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("203.0.113.52");
        await VerifyTokenAsync(factory, client);
        // Before the test: the hint is there (hidden until localhost is typed), the notes closed.
        var before = await client.GetStringAsync("/account/setup?database=postgresql");
        Assert.Contains("id=\"setup-docker-hint\" hidden", before, StringComparison.Ordinal);
        Assert.Contains("data-ci-loopback-hint=\"setup-docker-hint\"", before, StringComparison.Ordinal);
        Assert.DoesNotContain("data-testid=\"setup-host-note-compose\" open", before, StringComparison.Ordinal);

        var test = await PostAsync(client, "/account/setup/database", new()
        {
            ["intent"] = "test", ["host"] = "localhost", ["port"] = "1", ["username"] = "ci_owner", ["password"] = PgPassword, ["databaseName"] = "ci_kept",
        });
        var after = await client.GetStringAsync(test.Headers.Location!.ToString());
        Assert.DoesNotContain("id=\"setup-docker-hint\" hidden", after, StringComparison.Ordinal);
        Assert.Contains("Inside a container, localhost is the container itself", after, StringComparison.Ordinal);
        Assert.Contains("data-ui-id=\"account.setup.database.postgres-form.host-notes.compose\"", after, StringComparison.Ordinal);
        Assert.Matches("<details[^>]*open[^>]*data-testid=\"setup-host-note-compose\"|<details[^>]*data-testid=\"setup-host-note-compose\"[^>]*open", after);
        Assert.DoesNotMatch("<details[^>]*open[^>]*data-testid=\"setup-host-note-direct\"", after);
    }

    [Fact]
    public async Task The_usage_choice_and_a_refused_administrator_form_keep_their_values_but_never_the_passwords()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("203.0.113.53");
        await VerifyTokenAsync(factory, client);

        var usage = await PostAsync(client, "/account/setup/usage", new() { ["usageStatistics"] = "true" });
        Assert.Equal("/account/setup?step=models", usage.Headers.Location?.ToString());
        var models = await PostAsync(client, "/account/setup/models", new()
        {
            ["embeddingModel"] = SetupModels.SmallestEmbedding, ["chatModel"] = SetupModels.SmallestChat, ["acceptModelLicenses"] = "true",
        });
        Assert.Equal("/account/setup?step=administrator", models.Headers.Location?.ToString());
        var administrator = await client.GetStringAsync("/account/setup?step=administrator");
        Assert.Contains("name=\"usageStatistics\" value=\"true\"", administrator, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"usageFeatureUsage\"", administrator, StringComparison.Ordinal);
        Assert.Contains("id=\"usageFeatureUsage\"", await client.GetStringAsync("/account/setup?step=usage"), StringComparison.Ordinal);

        var mismatch = await PostAsync(client, "/account/setup", new()
        {
            ["userName"] = "owner", ["displayName"] = "The Owner", ["password"] = AdminSecret, ["confirmPassword"] = AdminSecret + "x", ["usageStatistics"] = "true",
        });
        var location = mismatch.Headers.Location?.ToString() ?? "";
        Assert.StartsWith("/account/setup?step=administrator&error=mismatch&result=", location, StringComparison.Ordinal);
        var refused = await client.GetStringAsync(location);
        Assert.Contains("value=\"owner\"", refused, StringComparison.Ordinal);
        Assert.Contains("value=\"The Owner\"", refused, StringComparison.Ordinal);
        Assert.Contains("href=\"#confirmPassword\"", refused, StringComparison.Ordinal);
        Assert.Contains("id=\"confirmPassword-error\"", refused, StringComparison.Ordinal);
        Assert.DoesNotContain(AdminSecret, refused, StringComparison.Ordinal);

        // Success: the administrator exists, the draft and its cookie end.
        var drafts = factory.Services.GetRequiredService<SetupDrafts>();
        Assert.Equal(1, drafts.Count);
        var created = await PostAsync(client, "/account/setup", new()
        {
            ["userName"] = "owner", ["displayName"] = "The Owner", ["password"] = WebTestFactory.AdminPassword, ["confirmPassword"] = WebTestFactory.AdminPassword,
            ["usageStatistics"] = "true",
        });
        Assert.Equal(WebTestFactory.AfterSetupLocation, created.Headers.Location?.ToString());
        Assert.Equal(0, drafts.Count);
        Assert.Contains(created.Headers.GetValues("Set-Cookie"), c => c.StartsWith(SetupDrafts.CookieName + "=;", StringComparison.Ordinal));
        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync());
    }

    [Fact]
    public async Task The_chosen_models_become_the_defaults_and_the_setup_finishes_without_internet_access()
    {
        await using var factory = new OfflineFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("203.0.113.54");
        // Without the token the step (and this server's hardware) is not shown.
        Assert.Contains("data-step=\"token\"", await client.GetStringAsync("/account/setup?step=models"), StringComparison.Ordinal);
        await VerifyTokenAsync(factory, client);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/account/setup?step=models"));
        Assert.Contains("data-step=\"models\"", page, StringComparison.Ordinal);
        // A model of each kind is preselected (which one depends on the hardware), and the version is shown.
        Assert.Matches("name=\"embeddingModel\" value=\"[^\"]+\" checked", page);
        Assert.Matches("name=\"chatModel\" value=\"[^\"]+\" checked", page);
        Assert.Contains("ContextIndex " + ProductInfo.Current.Version, page, StringComparison.Ordinal);

        var refused = await PostAsync(client, "/account/setup/models", new() { ["embeddingModel"] = "no-such-model" });
        var location = refused.Headers.Location?.ToString() ?? "";
        Assert.StartsWith("/account/setup?step=models&error=models&result=", location, StringComparison.Ordinal);
        var problems = await client.GetStringAsync(location);
        foreach (var field in new[] { "embeddingModel", "chatModel", "acceptModelLicenses" })
            Assert.Contains($"href=\"#{field}\"", problems, StringComparison.Ordinal);
        Assert.Contains("data-step=\"models\"", await client.GetStringAsync("/account/setup?step=administrator"), StringComparison.Ordinal);

        Dictionary<string, string> Choice() => new()
        {
            ["embeddingModel"] = ModelCatalog.Fp16ModelId, ["chatModel"] = SetupModels.SmallestChat, ["acceptModelLicenses"] = "true",
        };
        var chosen = await PostAsync(client, "/account/setup/models", Choice());
        Assert.Equal("/account/setup?step=administrator", chosen.Headers.Location?.ToString());
        Assert.Contains($"name=\"embeddingModel\" value=\"{ModelCatalog.Fp16ModelId}\"", await client.GetStringAsync("/account/setup?step=administrator"),
            StringComparison.Ordinal);
        // Nothing is downloaded or changed before the administrator exists.
        Assert.DoesNotContain(await AuditActionsAsync(factory), a => a.StartsWith("model.", StringComparison.Ordinal) || a.StartsWith("chat.", StringComparison.Ordinal)
                                                                      || a == "setup.models-chosen");

        var form = Choice();
        (form["userName"], form["password"], form["confirmPassword"]) = ("owner", WebTestFactory.AdminPassword, WebTestFactory.AdminPassword);
        var created = await PostAsync(client, "/account/setup", form);
        Assert.Equal(WebTestFactory.AfterSetupLocation, created.Headers.Location?.ToString());

        using var scope = factory.Services.CreateScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>().GetDefaultAsync();
        Assert.Equal(ModelCatalog.Fp16ModelId, profile?.Model);
        var settings = await scope.ServiceProvider.GetRequiredService<IChatSettingsStore>().GetAsync();
        Assert.Equal("local:" + SetupModels.SmallestChat, settings.DefaultModel);
        var actions = await AuditActionsAsync(factory);
        foreach (var action in new[] { "setup.models-chosen", "embedding-profile.created", "model.download-started", "chat.model-license-accepted", "chat.model-download-started" })
            Assert.Contains(action, actions);
        // Both downloads fail in the background (no internet access); they can be retried under Administration.
        for (var i = 0; i < 600 && !(actions.Contains("model.download-failed") && actions.Contains("chat.model-download-failed")); i++)
        {
            await Task.Delay(200);
            actions = await AuditActionsAsync(factory);
        }
        Assert.Contains("model.download-failed", actions);
        Assert.Contains("chat.model-download-failed", actions);
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST.", true)]
    [InlineData("db.localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.1.2.3", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("postgres", false)]
    [InlineData("host.docker.internal", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Loopback_hosts_are_recognized(string? host, bool expected) => Assert.Equal(expected, SetupDrafts.IsLoopbackHost(host));
}
