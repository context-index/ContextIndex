// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The step-by-step first-run setup page (SetupWizard): one step with the step indicator, the error summary at the top of the step that
/// js/ci.js focuses (links to the fields) and the error next to the field, the values of the draft in the fields (never a password), the
/// container hint for localhost, the notes on the host, and right-to-left Arabic.
/// </summary>
public sealed class SetupWizardUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    private sealed class FakeAntiforgery : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => new("test-token", "__RequestVerificationToken");
    }

    public SetupWizardUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddSingleton<AntiforgeryStateProvider>(new FakeAntiforgery());
    }

    private static readonly SetupTokenState ValidToken = new(true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(20), false);

    private IRenderedComponent<SetupWizard> Render(SetupWizardState state) => context.Render<SetupWizard>(p => p.Add(c => c.State, state));

    private static readonly ConnectorTestReport Refused = new()
    {
        Checks =
        [
            new ConnectorCheck(ConnectorCheckIds.Connectivity, CheckStatus.Failed, "Connection to localhost:5432 was refused: no PostgreSQL server listens on this port."),
            new ConnectorCheck(ConnectorCheckIds.Authentication, CheckStatus.Unknown, "Not tested (the server could not be reached)."),
        ],
    };

    [Fact]
    public void The_token_step_is_the_only_step_until_the_token_was_accepted()
    {
        var cut = Render(new SetupWizardState { Token = ValidToken });
        Assert.Equal("token", cut.Find("[data-testid=setup-wizard]").GetAttribute("data-step"));
        var steps = cut.FindAll(".ci-stepper .ci-step");
        Assert.Equal(5, steps.Count);
        Assert.Equal(["token", "database", "usage", "models", "administrator"], steps.Select(s => s.GetAttribute("data-ui-key")));
        Assert.Equal("step", steps[0].QuerySelector(".ci-step-btn")!.GetAttribute("aria-current"));
        // Later steps are not links before the token was accepted; their labels stay for screen readers.
        Assert.Empty(cut.FindAll(".ci-stepper a"));
        Assert.All(steps.Skip(1), s => Assert.Equal("true", s.QuerySelector(".ci-step-btn")!.GetAttribute("aria-disabled")));
        Assert.Contains("visually-hidden", steps[2].QuerySelector(".ci-step-text")!.ClassName, StringComparison.Ordinal);
        Assert.Equal("Setup steps", cut.Find("nav.ci-stepper").GetAttribute("aria-label"));
        Assert.Contains("ci-stepper-compact", cut.Find("nav.ci-stepper").ClassName, StringComparison.Ordinal);

        var form = cut.Find("[data-testid=setup-token-form]");
        Assert.Equal("/account/setup/token/verify", form.GetAttribute("action"));
        Assert.True(form.HasAttribute("data-enhance"));
        Assert.True(cut.Find("#setupToken").HasAttribute("required"));
        Assert.Empty(cut.FindAll("[data-testid=validation-summary]"));
        // The places of the token and "Request a new token" are under "More help", closed while the token is valid.
        var help = cut.Find("[data-testid=setup-token-help]");
        Assert.False(help.HasAttribute("open"));
        Assert.NotNull(help.QuerySelector("[data-testid=setup-token-places]"));
        Assert.NotNull(help.QuerySelector("[data-testid=setup-token-request]"));
    }

    [Fact]
    public void A_wrong_token_shows_the_summary_focused_and_the_error_next_to_the_field()
    {
        var cut = Render(new SetupWizardState { Token = ValidToken, Error = "token" });
        var summary = cut.Find("[data-testid=validation-summary]");
        Assert.Equal("setup-error", summary.Id);
        Assert.True(summary.HasAttribute("data-ci-focus-on-load"));
        Assert.Equal("alert", summary.QuerySelector(".ci-callout")!.GetAttribute("role"));
        Assert.Equal("#setupToken", summary.QuerySelector("a.ci-validation-link")!.GetAttribute("href"));
        Assert.Contains("The setup token is invalid.", summary.TextContent, StringComparison.Ordinal);
        var field = cut.Find("#setupToken");
        Assert.Equal("true", field.GetAttribute("aria-invalid"));
        Assert.Equal("setupToken-error", field.GetAttribute("aria-describedby"));
        Assert.Contains("The setup token is invalid.", cut.Find("#setupToken-error").TextContent, StringComparison.Ordinal);
        // An expired token: "More help" opens with "Request a new token".
        var expired = Render(new SetupWizardState { Token = ValidToken with { Expired = true }, Error = "token-expired" });
        Assert.True(expired.Find("[data-testid=setup-token-help]").HasAttribute("open"));
        Assert.NotNull(expired.Find("[data-testid=setup-token-expired]"));
    }

    [Fact]
    public void After_the_token_every_step_is_a_link_and_the_database_step_continues_with_sqlite()
    {
        var cut = Render(new SetupWizardState { Step = SetupSteps.Database, TokenProven = true, Token = ValidToken, ProviderName = "SQLite (local file)", PostgresAvailable = true });
        var links = cut.FindAll(".ci-stepper a.ci-step-btn");
        Assert.Equal(["/account/setup?step=token", "/account/setup?step=usage", "/account/setup?step=models", "/account/setup?step=administrator"],
            links.Select(a => a.GetAttribute("href")));
        Assert.Contains("ci-step-done", cut.FindAll(".ci-stepper .ci-step")[0].ClassName, StringComparison.Ordinal);
        Assert.Equal("Users, settings and projects are stored in SQLite (local file).", cut.Find("[data-testid=setup-database-current]").TextContent);
        Assert.Equal("/account/setup?step=usage", cut.Find("[data-testid=setup-database-continue]").GetAttribute("href"));
        Assert.Equal("/account/setup?database=postgresql", cut.Find("[data-testid=setup-use-postgres]").GetAttribute("href"));
        Assert.False(cut.Find("[data-testid=setup-database-help]").HasAttribute("open"));
        Assert.Empty(cut.FindAll("[data-testid=setup-postgres-form]"));
    }

    [Fact]
    public void A_failed_test_keeps_the_values_shows_the_reason_below_the_buttons_and_never_renders_the_password()
    {
        var draft = new SetupDraft
        {
            Result = 3,
            Database = new SetupDatabaseDraft
            {
                Host = "db.internal", Port = 6543, Username = "ci_owner", DatabaseName = "ci_kept", SslMode = ConnectorSslModes.Require,
                ProtectedPassword = "CfDJ8-protected-password", Report = Refused,
            },
        };
        var cut = Render(new SetupWizardState { Step = SetupSteps.Database, TokenProven = true, Token = ValidToken, ShowPostgres = true, PostgresAvailable = true, Draft = draft, ShowResult = true });
        Assert.Equal("db.internal", cut.Find("#pgHost").GetAttribute("value"));
        Assert.Equal("6543", cut.Find("#pgPort").GetAttribute("value"));
        Assert.Equal("ci_owner", cut.Find("#pgUser").GetAttribute("value"));
        Assert.Equal("ci_kept", cut.Find("#pgDatabase").GetAttribute("value"));
        Assert.True(cut.Find("#pgSsl option[value=require]").HasAttribute("selected"));
        var password = cut.Find("#pgPassword");
        Assert.Null(password.GetAttribute("value"));
        // It looks filled: the kept password is announced by the placeholder.
        Assert.Equal("•••••• (stored)", password.GetAttribute("placeholder"));
        Assert.False(password.HasAttribute("required"));
        Assert.Contains("A password is kept for this setup", cut.Find("#pgPassword-help").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("CfDJ8-protected-password", cut.Markup, StringComparison.Ordinal);

        // The summary at the top names the failed check and links to the result; the result follows the form's buttons.
        var summary = cut.Find("[data-testid=validation-summary]");
        Assert.Contains("Server connectivity", summary.TextContent, StringComparison.Ordinal);
        Assert.Equal("#setup-test-result", summary.QuerySelector("a")!.GetAttribute("href"));
        var result = cut.Find("[data-testid=setup-test-result]");
        Assert.Equal("form", result.PreviousElementSibling!.TagName.ToLowerInvariant());
        Assert.Contains("was refused", result.QuerySelector("[data-testid=setup-test-reasons]")!.TextContent, StringComparison.Ordinal);
        // A host that cannot be reached: the full list stays closed (the reason is shown above it).
        Assert.False(cut.Find("[data-testid=setup-test-checks]").HasAttribute("open"));
        // Not in a container: no hint, the notes on the host closed.
        Assert.Empty(cut.FindAll("[data-testid=setup-docker-hint]"));
        Assert.Equal(3, cut.FindAll("[data-testid=setup-host-notes] details").Count);
        Assert.All(cut.FindAll("[data-testid=setup-host-notes] details"), d => Assert.False(d.HasAttribute("open")));

        // A later visit of the step (no result=): the values, without the old problems and result.
        var visit = Render(new SetupWizardState { Step = SetupSteps.Database, TokenProven = true, ShowPostgres = true, PostgresAvailable = true, Draft = draft });
        Assert.Equal("db.internal", visit.Find("#pgHost").GetAttribute("value"));
        Assert.Empty(visit.FindAll("[data-testid=validation-summary]"));
        Assert.Empty(visit.FindAll("[data-testid=setup-test-result]"));
    }

    [Fact]
    public void In_a_container_localhost_shows_the_hint_and_opens_the_docker_notes()
    {
        var draft = new SetupDraft { Result = 1, Database = new SetupDatabaseDraft { Host = "127.0.0.1", Username = "ci", Report = Refused } };
        var cut = Render(new SetupWizardState
        {
            Step = SetupSteps.Database, TokenProven = true, ShowPostgres = true, PostgresAvailable = true, InContainer = true, Draft = draft, ShowResult = true,
        });
        Assert.False(cut.Find("#setup-docker-hint").HasAttribute("hidden"));
        Assert.Equal("setup-docker-hint", cut.Find("#pgHost").GetAttribute("data-ci-loopback-hint"));
        Assert.True(cut.Find("[data-testid=setup-host-note-compose]").HasAttribute("open"));
        Assert.True(cut.Find("[data-testid=setup-host-note-host]").HasAttribute("open"));
        Assert.False(cut.Find("[data-testid=setup-host-note-direct]").HasAttribute("open"));
        // The hint leads the summary and links to the host field, but is not repeated as the field's error.
        var first = cut.Find("[data-testid=validation-summary] li");
        Assert.Contains("Inside a container, localhost is the container itself", first.TextContent, StringComparison.Ordinal);
        Assert.Equal("#pgHost", first.QuerySelector("a")!.GetAttribute("href"));
        Assert.Empty(cut.FindAll("#pgHost-error"));

        // Another host: the hint stays hidden until localhost is typed (js/ci.js).
        var other = Render(new SetupWizardState
        {
            Step = SetupSteps.Database, TokenProven = true, ShowPostgres = true, PostgresAvailable = true, InContainer = true,
            Draft = new SetupDraft { Database = new SetupDatabaseDraft { Host = "postgres" } },
        });
        Assert.True(other.Find("#setup-docker-hint").HasAttribute("hidden"));
        Assert.False(other.Find("[data-testid=setup-host-note-compose]").HasAttribute("open"));
    }

    [Fact]
    public void The_usage_and_administrator_steps_show_the_kept_values_and_errors_next_to_the_fields()
    {
        var draft = new SetupDraft
        {
            Result = 2, UsageStatistics = true, FeatureUsage = false,
            Administrator = new SetupAdministratorDraft { UserName = "owner", DisplayName = "The Owner", Issues = [new SetupIssue("confirmPassword", "PasswordMismatch", true)] },
        };
        var usage = Render(new SetupWizardState { Step = SetupSteps.Usage, TokenProven = true, Draft = draft });
        Assert.True(usage.Find("#usageStatistics").HasAttribute("checked"));
        Assert.False(usage.Find("#usageFeatureUsage").HasAttribute("checked"));
        Assert.Equal("/account/setup/usage", usage.Find("[data-testid=setup-usage-form]").GetAttribute("action"));
        Assert.False(usage.Find("[data-testid=setup-usage-help]").HasAttribute("open"));

        var cut = Render(new SetupWizardState { Step = SetupSteps.Administrator, TokenProven = true, Draft = draft, ShowResult = true, Error = "mismatch" });
        Assert.Equal("owner", cut.Find("#userName").GetAttribute("value"));
        Assert.Equal("The Owner", cut.Find("#displayName").GetAttribute("value"));
        Assert.Null(cut.Find("#password").GetAttribute("value"));
        Assert.Null(cut.Find("#confirmPassword").GetAttribute("value"));
        Assert.Contains("Enter the password again", cut.Find("#password-help").TextContent, StringComparison.Ordinal);
        Assert.Equal("#confirmPassword", cut.Find("[data-testid=validation-summary] a").GetAttribute("href"));
        Assert.Equal("The passwords do not match.", cut.Find("#confirmPassword-error").TextContent.Trim());
        // The choice of the usage statistics step is posted with the account.
        Assert.Single(cut.FindAll("input[type=hidden][name=usageStatistics][value=true]"));
        Assert.Empty(cut.FindAll("input[name=usageFeatureUsage]"));
        Assert.Equal("/account/setup", cut.Find("[data-testid=setup-administrator-form]").GetAttribute("action"));
    }

    [Fact]
    public void The_models_step_preselects_the_recommendation_and_keeps_the_choice()
    {
        var hardware = new SetupHardware(32L << 30, 16, FreeDiskBytes: 1L << 40);
        var recommendation = SetupModels.Recommend(hardware);
        var view = new SetupModelsView(hardware, recommendation, SetupModels.EmbeddingChoices(hardware, recommendation.Embedding),
            SetupModels.ChatChoices(hardware, recommendation.Chat, []), new HashSet<string>());
        var cut = Render(new SetupWizardState { Step = SetupSteps.Models, TokenProven = true, Token = ValidToken, Models = view });
        Assert.Equal(recommendation.Embedding, cut.Find("input[name=embeddingModel][checked]").GetAttribute("value"));
        Assert.Equal(recommendation.Chat, cut.Find("input[name=chatModel][checked]").GetAttribute("value"));
        Assert.Contains("Recommended", cut.Find("#embeddingModel .ci-radio-card-selected").TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find("#acceptModelLicenses").HasAttribute("checked"));
        Assert.Equal("/account/setup/models", cut.Find("[data-testid=setup-models-form]").GetAttribute("action"));
        Assert.Contains("32.0 GB", cut.Find("[data-testid=setup-models-hardware]").TextContent, StringComparison.Ordinal);
        var ids = cut.FindAll("[data-ui-id]").Select(e => e.GetAttribute("data-ui-id")!).ToHashSet();
        Assert.Superset(new HashSet<string> { "account.setup.models", "account.setup.models.hardware", "account.setup.models.embedding", "account.setup.models.chat",
            "account.setup.models.accept", "account.setup.models.licenses", "account.setup.models.continue", "account.setup.models.back", "account.setup.version" }, ids);

        // The choice is kept and posted with the account; a disabled chat offers the embedding model only.
        var draft = new SetupDraft { Models = new SetupModelsDraft { Embedding = SetupModels.SmallestEmbedding, Chat = SetupModels.SmallestChat, LicensesAccepted = true } };
        var back = Render(new SetupWizardState { Step = SetupSteps.Models, TokenProven = true, Draft = draft, Models = view with { Chat = [] } });
        Assert.Equal(SetupModels.SmallestEmbedding, back.Find("input[name=embeddingModel][checked]").GetAttribute("value"));
        Assert.Empty(back.FindAll("input[name=chatModel]"));
        Assert.NotNull(back.Find("[data-testid=setup-models-chat-disabled]"));
        Assert.True(back.Find("#acceptModelLicenses").HasAttribute("checked"));
        var administrator = Render(new SetupWizardState { Step = SetupSteps.Administrator, TokenProven = true, Draft = draft });
        Assert.Single(administrator.FindAll($"input[type=hidden][name=chatModel][value='{SetupModels.SmallestChat}']"));
        Assert.Single(administrator.FindAll("input[type=hidden][name=acceptModelLicenses][value=true]"));
    }

    [Fact]
    public void Every_section_setting_and_action_carries_its_catalog_id()
    {
        string[] Ids(SetupWizardState state) => Render(state).FindAll("[data-ui-id]").Select(e => e.GetAttribute("data-ui-id")!).ToArray();
        var token = Ids(new SetupWizardState { Token = ValidToken, Error = "token" });
        Assert.Superset(new HashSet<string> { "account.setup", "account.setup.steps", "account.setup.token", "account.setup.token.state", "account.setup.token.field",
            "account.setup.token.continue", "account.setup.token.help", "account.setup.token.request", "account.setup.error" }, token.ToHashSet());
        var database = Ids(new SetupWizardState
        {
            Step = SetupSteps.Database, TokenProven = true, ShowPostgres = true, PostgresAvailable = true, InContainer = true, ShowResult = true,
            Draft = new SetupDraft { Result = 0, Database = new SetupDatabaseDraft { Host = "localhost", Report = Refused } },
        });
        Assert.Superset(new HashSet<string> { "account.setup.database", "account.setup.database.postgres-form", "account.setup.database.postgres-form.host",
            "account.setup.database.postgres-form.port", "account.setup.database.postgres-form.user", "account.setup.database.postgres-form.password",
            "account.setup.database.postgres-form.database-name", "account.setup.database.postgres-form.tls", "account.setup.database.postgres-form.docker-hint",
            "account.setup.database.postgres-form.host-notes", "account.setup.database.postgres-form.host-notes.compose",
            "account.setup.database.postgres-form.host-notes.host-machine", "account.setup.database.postgres-form.host-notes.direct",
            "account.setup.database.postgres-form.test", "account.setup.database.postgres-form.use", "account.setup.database.postgres-form.back",
            "account.setup.database.postgres-form.result", "account.setup.database.postgres-form.help", "account.setup.connector-checks" }, database.ToHashSet());
        var sqlite = Ids(new SetupWizardState { Step = SetupSteps.Database, TokenProven = true, PostgresAvailable = true, CurrentIsSqlite = false });
        Assert.Superset(new HashSet<string> { "account.setup.database.continue", "account.setup.database.use-sqlite", "account.setup.database.help" }, sqlite.ToHashSet());
        var usage = Ids(new SetupWizardState { Step = SetupSteps.Usage, TokenProven = true });
        Assert.Superset(new HashSet<string> { "account.setup.usage", "account.setup.usage.choice", "account.setup.usage.help", "account.setup.usage.preview",
            "account.setup.usage.continue", "account.setup.usage.back" }, usage.ToHashSet());
        var administrator = Ids(new SetupWizardState { Step = SetupSteps.Administrator, TokenProven = true });
        Assert.Superset(new HashSet<string> { "account.setup.administrator", "account.setup.administrator.user-name", "account.setup.administrator.display-name",
            "account.setup.administrator.password", "account.setup.administrator.confirm-password", "account.setup.administrator.create",
            "account.setup.administrator.back", "account.setup.administrator.help" }, administrator.ToHashSet());
    }

    [Fact]
    public void The_steps_are_shown_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Render(new SetupWizardState { Step = SetupSteps.Database, TokenProven = true, ShowPostgres = true, PostgresAvailable = true, InContainer = true,
            Draft = new SetupDraft { Database = new SetupDatabaseDraft { Host = "localhost" } } });
        Assert.Equal("خطوات الإعداد", cut.Find("nav.ci-stepper").GetAttribute("aria-label"));
        Assert.Equal("قاعدة البيانات", cut.Find("#setup-step-title").TextContent);
        Assert.Contains("داخل الحاوية", cut.Find("[data-testid=setup-docker-hint]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Compose", cut.Find("[data-testid=setup-host-note-compose] summary").TextContent, StringComparison.Ordinal);
        // Technical values stay left-to-right inside the right-to-left page.
        Assert.Equal("ltr", Render(new SetupWizardState { Token = ValidToken }).Find("#setupToken").GetAttribute("dir"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
