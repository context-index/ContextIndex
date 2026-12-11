// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Web.Components.Shared;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The pgvector setup guide of the connection checks: shown only for the pgvector failures, the installation method of the detected
/// server first, the detected major version in the commands, and an AI prompt with the facts but never a password.
/// </summary>
public sealed class PgvectorGuideUiTests : IAsyncDisposable
{
    private const string Secret = "Pg-Secret-Password-73!";
    private readonly BunitContext context = TestHost.Create();

    public PgvectorGuideUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private static PostgresSetupFacts WindowsFacts(bool superuser = true) => new()
    {
        MajorVersion = 18, Version = "18.1", VersionText = "PostgreSQL 18.1 on x86_64-windows, compiled by msvc-19.44.35217, 64-bit",
        Platform = "x86_64-windows", OperatingSystem = ServerOperatingSystems.Windows, Role = superuser ? "postgres" : "ci_owner", Superuser = superuser,
        PgvectorStatus = PgvectorStatuses.Missing, PgvectorInTemplate1 = false, Host = "db.example.test", Port = 5433,
    };

    private static PostgresSetupFacts DebianFacts() => new()
    {
        MajorVersion = 16, Version = "16.4 (Debian 16.4-1.pgdg120+2)",
        VersionText = "PostgreSQL 16.4 (Debian 16.4-1.pgdg120+2) on x86_64-pc-linux-gnu, compiled by gcc (Debian 12.2.0-14) 12.2.0, 64-bit",
        Platform = "x86_64-pc-linux-gnu", OperatingSystem = ServerOperatingSystems.Linux, Distribution = "debian", Role = "ci_owner", Superuser = false,
        PgvectorStatus = PgvectorStatuses.Missing, PgvectorInTemplate1 = false, Host = "10.0.0.5", Port = 5432,
    };

    private static ConnectorTestReport Missing(PostgresSetupFacts? facts) => new()
    {
        Checks =
        [
            new ConnectorCheck(ConnectorCheckIds.Authentication, CheckStatus.Verified, "Signed in as 'postgres'."),
            new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.Verified, "'postgres' is a superuser."),
            new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Failed, ServiceMessages.PgVectorMissing),
            new ConnectorCheck(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Unknown, ServiceMessages.PgVectorNotTested),
        ],
        SetupFacts = facts,
    };

    private IRenderedComponent<ConnectorChecks> Checks(ConnectorTestReport report, bool isStatic = false) =>
        context.Render<ConnectorChecks>(p => p.Add(c => c.Report, report).Add(c => c.Static, isStatic)
            .Add(c => c.RetestForm, isStatic ? "setup-postgres-form" : null).Add(c => c.RetestName, "intent").Add(c => c.RetestValue, "test"));

    private static IReadOnlyList<string> TabTitles(IRenderedComponent<ConnectorChecks> cut) => All(cut, "[data-testid=pgvector-methods] [role=tab]").Select(t => t.TextContent.Trim()).ToList();

    private static async Task SelectTabAsync(IRenderedComponent<ConnectorChecks> cut, string title) =>
        await cut.InvokeAsync(() => All(cut, "[data-testid=pgvector-methods] [role=tab]").Single(t => t.TextContent.Trim() == title).Click());

    [Fact]
    public void The_guide_appears_only_under_a_pgvector_failure()
    {
        var ready = Checks(new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Verified, "pgvector 0.8.1 is available."),
                new ConnectorCheck(ConnectorCheckIds.PgvectorInstallable, CheckStatus.Verified, ServiceMessages.PgVectorSuperuser),
            ],
            SetupFacts = WindowsFacts() with { PgvectorStatus = PgvectorStatuses.Available },
        });
        Assert.Empty(All(ready, "[data-testid=pgvector-guide]"));

        // Other failures (no CREATEDB, unreachable) and "trusted, but the role cannot create databases" are not pgvector's to fix.
        var noCreateDb = Checks(new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.CreateDatabase, CheckStatus.NotPermitted, "'ci' cannot create databases."),
                new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Verified, "pgvector 0.8.1 is available."),
                new ConnectorCheck(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted, ServiceMessages.PgVectorTrustedNoCreate),
            ],
        });
        Assert.Empty(All(noCreateDb, "[data-testid=pgvector-guide]"));
        var unreachable = Checks(new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.Connectivity, CheckStatus.Failed, "Connection refused."),
                new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Unknown, ServiceMessages.PgNotTestedNoConnection),
            ],
        });
        Assert.Empty(All(unreachable, "[data-testid=pgvector-guide]"));

        // Missing: under the failed "pgvector available" check, with the installation methods and the template1 step.
        var missing = Checks(Missing(WindowsFacts()));
        var guide = One(missing, "[data-check=pgvector-available] [data-testid=pgvector-guide]");
        Assert.Equal(PgvectorIssues.Missing, guide.GetAttribute("data-issue"));
        Assert.Contains("How to fix", One(missing, "[data-testid=pgvector-guide] > summary").TextContent, StringComparison.Ordinal);
        Assert.Single(All(missing, "[data-testid=pgvector-guide]"));
        Assert.NotEmpty(All(missing, "[data-testid=pgvector-methods]"));
        Assert.Contains("2. Enable it for new project databases", One(missing, "[data-testid=pgvector-enable-step]").TextContent, StringComparison.Ordinal);

        // Installed but not installable in new databases: under that check, only the template1 step (and the AI prompt).
        var untrusted = Checks(new ConnectorTestReport
        {
            Checks =
            [
                new ConnectorCheck(ConnectorCheckIds.PgvectorAvailable, CheckStatus.Verified, "pgvector 0.8.1 is available."),
                new ConnectorCheck(ConnectorCheckIds.PgvectorInstallable, CheckStatus.NotPermitted, ServiceMessages.PgVectorUntrusted),
            ],
            SetupFacts = DebianFacts() with { PgvectorStatus = PgvectorStatuses.Available, PgvectorVersion = "0.8.1", PgvectorTrusted = false },
        });
        var notInstallable = One(untrusted, "[data-check=pgvector-installable] [data-testid=pgvector-guide]");
        Assert.Equal(PgvectorIssues.NotInstallable, notInstallable.GetAttribute("data-issue"));
        Assert.Empty(All(untrusted, "[data-testid=pgvector-methods]"));
        Assert.Contains("pgvector 0.8.1 is installed on the server", notInstallable.TextContent, StringComparison.Ordinal);
        Assert.Contains("not a superuser", One(untrusted, "[data-testid=pgvector-guide] .ci-callout-warning").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(All(untrusted, "[data-testid=pgvector-ai-prompt]"));
    }

    [Fact]
    public async Task The_detected_windows_server_gets_the_windows_steps_first_with_its_major_version()
    {
        var cut = Checks(Missing(WindowsFacts()));
        var titles = TabTitles(cut);
        Assert.Equal("Windows (EDB installer)", titles[0]);
        Assert.Equal(["Debian / Ubuntu", "RHEL / Fedora", "macOS (Homebrew)", "Docker", "Managed cloud", "Ask an AI assistant"], titles.Skip(1));
        Assert.Equal("windows", One(cut, "[data-testid=pgvector-guide]").GetAttribute("data-os"));
        Assert.Contains("Recommended for this server: Windows (EDB installer)", One(cut, "[data-testid=pgvector-recommended]").TextContent, StringComparison.Ordinal);
        Assert.Contains("PostgreSQL 18.1 on Windows (x86_64-windows)", One(cut, "[data-testid=pgvector-facts]").TextContent, StringComparison.Ordinal);

        // The official build-from-source steps (pgvector README, Windows) with the detected major version.
        var windows = One(cut, "[data-testid=pgvector-method-windows]").TextContent;
        Assert.Contains("Desktop development with C++", windows, StringComparison.Ordinal);
        Assert.Contains("x64 Native Tools Command Prompt for VS", windows, StringComparison.Ordinal);
        var commands = One(cut, "[data-testid=pgvector-windows-commands] code").TextContent.ReplaceLineEndings("\n");
        Assert.Equal($"""
            set "PGROOT=C:\Program Files\PostgreSQL\18"
            cd %TEMP%
            git clone --branch {PgvectorGuide.ReleaseTag} https://github.com/pgvector/pgvector.git
            cd pgvector
            nmake /F Makefile.win
            nmake /F Makefile.win install
            """.ReplaceLineEndings("\n"), commands);
        Assert.Matches(@"^v\d+\.\d+\.\d+$", PgvectorGuide.ReleaseTag);

        // template1 step: host and port filled in, the EDB psql.exe, a superuser and never a password.
        var psql = One(cut, "[data-testid=pgvector-psql] code").TextContent;
        Assert.Equal("\"C:\\Program Files\\PostgreSQL\\18\\bin\\psql.exe\" -h db.example.test -p 5433 -U postgres -d template1 -c \"CREATE EXTENSION IF NOT EXISTS vector;\"", psql);
        Assert.Contains("SELECT extversion FROM pg_extension WHERE extname='vector';", cut.Markup, StringComparison.Ordinal);

        // The other tabs fill in the major version as well.
        await SelectTabAsync(cut, "Debian / Ubuntu");
        Assert.Contains("sudo apt install postgresql-18-pgvector", One(cut, "[data-testid=pgvector-method-debian]").TextContent, StringComparison.Ordinal);
        await SelectTabAsync(cut, "RHEL / Fedora");
        Assert.Contains("sudo dnf install pgvector_18", One(cut, "[data-testid=pgvector-method-rhel]").TextContent, StringComparison.Ordinal);
        await SelectTabAsync(cut, "macOS (Homebrew)");
        Assert.Contains("brew install pgvector", One(cut, "[data-testid=pgvector-method-macos]").TextContent, StringComparison.Ordinal);
        await SelectTabAsync(cut, "Docker");
        Assert.Contains("docker pull pgvector/pgvector:pg18", One(cut, "[data-testid=pgvector-method-docker]").TextContent, StringComparison.Ordinal);
        await SelectTabAsync(cut, "Managed cloud");
        Assert.Contains("azure.extensions", One(cut, "[data-testid=pgvector-method-cloud]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_and_unknown_servers_get_their_own_order()
    {
        var debian = Checks(Missing(DebianFacts()));
        Assert.Equal("Debian / Ubuntu", TabTitles(debian)[0]);
        Assert.Contains("sudo apt install postgresql-16-pgvector", One(debian, "[data-testid=pgvector-method-debian]").TextContent, StringComparison.Ordinal);
        // Not a superuser: the template1 step names postgres and says why.
        Assert.StartsWith("psql -h 10.0.0.5 -p 5432 -U postgres -d template1", One(debian, "[data-testid=pgvector-psql] code").TextContent, StringComparison.Ordinal);
        Assert.Contains("The role ci_owner is not a superuser", debian.Markup, StringComparison.Ordinal);

        var rhel = Checks(Missing(DebianFacts() with { Distribution = "rhel" }));
        Assert.Equal("RHEL / Fedora", TabTitles(rhel)[0]);
        var cloud = Checks(Missing(DebianFacts() with { ManagedService = "azure" }));
        Assert.Equal("Managed cloud", TabTitles(cloud)[0]);

        // A report stored before the facts were recorded: generic order and placeholders.
        var old = Checks(Missing(null));
        Assert.Equal("Windows (EDB installer)", TabTitles(old)[0]);
        Assert.Empty(All(old, "[data-testid=pgvector-recommended]"));
        Assert.Contains(@"C:\Program Files\PostgreSQL\<major>", One(old, "[data-testid=pgvector-windows-commands] code").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_ai_prompt_contains_the_facts_and_the_goal_but_no_password()
    {
        var cut = Checks(Missing(WindowsFacts()));
        await SelectTabAsync(cut, "Ask an AI assistant");
        var prompt = One(cut, "[data-testid=pgvector-ai-prompt] code").TextContent;
        Assert.Contains("PostgreSQL 18.1 on x86_64-windows, compiled by msvc-19.44.35217, 64-bit", prompt, StringComparison.Ordinal);
        Assert.Contains("- Operating system of the database server: Windows (x86_64-windows)", prompt, StringComparison.Ordinal);
        Assert.Contains("- The role postgres is a superuser: Yes", prompt, StringComparison.Ordinal);
        Assert.Contains("- pgvector on the server: not installed", prompt, StringComparison.Ordinal);
        Assert.Contains("- pgvector enabled in template1: No", prompt, StringComparison.Ordinal);
        Assert.Contains("pgvector available: " + ServiceMessages.PgVectorMissing, prompt, StringComparison.Ordinal);
        Assert.Contains("Goal: install pgvector and enable it in template1 so new databases inherit it.", prompt, StringComparison.Ordinal);
        Assert.Contains("Do not change any other server settings", prompt, StringComparison.Ordinal);
        Assert.Contains("ask me before anything destructive", prompt, StringComparison.Ordinal);
        Assert.EndsWith("SELECT extversion FROM pg_extension WHERE extname='vector';", prompt, StringComparison.Ordinal);
        var advice = One(cut, "[data-testid=pgvector-ai-advice]").TextContent;
        Assert.Contains("14B", advice, StringComparison.Ordinal);
        Assert.Contains("Never paste passwords into the chat.", advice, StringComparison.Ordinal);

        // The facts carry no password (the connector never puts one there), and no command passes one.
        foreach (var text in new[] { prompt, cut.Markup })
        {
            Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
            Assert.DoesNotContain("PGPASSWORD", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Password=", text, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain(typeof(PostgresSetupFacts).GetProperties(), p => p.Name.Contains("Password", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_ai_prompt_is_in_the_ui_language_with_the_untranslated_query()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = Checks(Missing(WindowsFacts()), isStatic: true);
        var prompt = One(cut, "[data-testid=pgvector-ai-prompt] code").TextContent;
        Assert.Contains("الهدف", prompt, StringComparison.Ordinal);
        Assert.Contains("PostgreSQL 18.1 on x86_64-windows", prompt, StringComparison.Ordinal);
        Assert.EndsWith(PgvectorGuide.VerifySql, prompt, StringComparison.Ordinal);
        Assert.Contains("set \"PGROOT=C:\\Program Files\\PostgreSQL\\18\"", One(cut, "[data-testid=pgvector-windows-commands] code").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void On_the_static_setup_page_the_methods_are_an_accordion_with_script_copy_and_a_submit_retest()
    {
        var cut = Checks(Missing(WindowsFacts()), isStatic: true);
        Assert.Empty(All(cut, "[role=tab]"));
        var methods = All(cut, "[data-testid=pgvector-methods] > details");
        Assert.Equal(["windows", "debian", "rhel", "macos", "docker", "cloud", "ai"], methods.Select(m => m.GetAttribute("data-method")));
        Assert.True(methods[0].HasAttribute("open"));
        Assert.All(methods.Skip(1), m => Assert.False(m.HasAttribute("open")));
        Assert.Single(methods.Select(m => m.GetAttribute("name")).Distinct());

        // Copy buttons copy the code element they reference (js/ci.js), without a circuit.
        var copy = All(cut, "[data-ci-copy-from]");
        Assert.NotEmpty(copy);
        foreach (var button in copy) Assert.NotNull(cut.Find("#" + button.GetAttribute("data-ci-copy-from")));
        var retest = One(cut, "[data-testid=pgvector-retest]");
        Assert.Equal("submit", retest.GetAttribute("type"));
        Assert.Equal("setup-postgres-form", retest.GetAttribute("form"));
        Assert.Equal("intent", retest.GetAttribute("name"));
        Assert.Equal("test", retest.GetAttribute("value"));
    }

    [Fact]
    public async Task Test_again_runs_the_test_on_interactive_pages()
    {
        var runs = 0;
        var cut = context.Render<ConnectorChecks>(p => p.Add(c => c.Report, Missing(WindowsFacts())).Add(c => c.OnRetest, () => runs++));
        await cut.InvokeAsync(() => One(cut, "button[data-testid=pgvector-retest]").Click());
        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData("PostgreSQL 18.1 on x86_64-windows, compiled by msvc-19.44.35217, 64-bit", "x86_64-windows", ServerOperatingSystems.Windows, null)]
    [InlineData("PostgreSQL 16.4 (Debian 16.4-1.pgdg120+2) on x86_64-pc-linux-gnu, compiled by gcc (Debian 12.2.0-14) 12.2.0, 64-bit", "x86_64-pc-linux-gnu", ServerOperatingSystems.Linux, "debian")]
    [InlineData("PostgreSQL 16.2 (Ubuntu 16.2-1.pgdg22.04+1) on x86_64-pc-linux-gnu, compiled by gcc", "x86_64-pc-linux-gnu", ServerOperatingSystems.Linux, "debian")]
    [InlineData("PostgreSQL 16.3 on x86_64-pc-linux-gnu, compiled by gcc (GCC) 11.4.1 20231218 (Red Hat 11.4.1-3), 64-bit", "x86_64-pc-linux-gnu", ServerOperatingSystems.Linux, "rhel")]
    [InlineData("PostgreSQL 17.2 on x86_64-pc-linux-musl, compiled by gcc (Alpine 13.2.1_git20240309) 13.2.1 20240309, 64-bit", "x86_64-pc-linux-musl", ServerOperatingSystems.Linux, "alpine")]
    [InlineData("PostgreSQL 17.0 (Homebrew) on aarch64-apple-darwin23.6.0, compiled by Apple clang version 16.0.0, 64-bit", "aarch64-apple-darwin23.6.0", ServerOperatingSystems.MacOs, "homebrew")]
    [InlineData("PostgreSQL 16.1 on amd64-portbld-freebsd14.0, compiled by FreeBSD clang version 16.0.6, 64-bit", "amd64-portbld-freebsd14.0", ServerOperatingSystems.FreeBsd, null)]
    [InlineData("", null, ServerOperatingSystems.Unknown, null)]
    public void The_operating_system_is_read_from_the_version_text(string text, string? platform, string os, string? distribution)
    {
        var parsed = PostgresSetupFacts.ParseVersionText(text);
        Assert.Equal(platform, parsed.Platform);
        Assert.Equal(os, parsed.OperatingSystem);
        Assert.Equal(distribution, parsed.Distribution);
    }
}
