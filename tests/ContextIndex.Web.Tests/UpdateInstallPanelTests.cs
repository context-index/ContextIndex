// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using Bunit;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Infrastructure.Updates.Install;
using ContextIndex.Web.Components.Pages.Admin;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Install from the application" on Administration → Updates: the install button (and the PostgreSQL backup confirmation), the reasons why
/// a server cannot install with their remedy, every step (downloading, verifying, ready to restart, restarting, failed with the reason),
/// the result of the last installation, and the manual commands when the in-app installation is not possible or failed.
/// </summary>
public sealed class UpdateInstallPanelTests : IAsyncDisposable
{
    private const string Target = "1.2.0";
    private readonly BunitContext context = TestHost.Create();
    private readonly List<string> calls = [];

    public UpdateInstallPanelTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static readonly UpgradeCommand Linux = new(UpgradeCommandKinds.LinuxSystemd, "bash", "sudo systemctl stop contextindex");

    private static InstallStatus Status(InstallPhase phase = InstallPhase.Idle, InstallReadiness? readiness = null, InstallJournal? last = null, string? error = null) =>
        new(readiness ?? new InstallReadiness { Strategy = InstallStrategies.Swap, RestartMode = RestartModes.ServiceManager },
            new InstallProgress(phase, phase == InstallPhase.Idle ? null : Target, error, DateTimeOffset.UtcNow), last, [Linux]);

    private IRenderedComponent<UpdateInstallPanel> Render(InstallStatus status, DownloadProgress? download = null) =>
        context.Render<UpdateInstallPanel>(p => p
            .Add(c => c.Status, status).Add(c => c.Target, Target)
            .Add(c => c.Download, download ?? new DownloadProgress(DownloadState.Idle, null, null, 0, null, null, null, null, DateTimeOffset.UtcNow))
            .Add(c => c.OnInstall, EventCallback.Factory.Create<bool>(this, confirmed => calls.Add("install:" + confirmed)))
            .Add(c => c.OnRestart, EventCallback.Factory.Create(this, () => calls.Add("restart")))
            .Add(c => c.OnDiscard, EventCallback.Factory.Create(this, () => calls.Add("discard"))));

    [Fact]
    public void A_server_that_can_install_offers_the_install_button_and_explains_the_steps()
    {
        var cut = Render(Status());
        Assert.Equal("idle", Dom.One(cut, "[data-testid=update-install]").GetAttribute("data-phase"));
        Assert.Contains("puts it next to the running version and test-starts it", cut.Markup, StringComparison.Ordinal);
        var install = Dom.One(cut, "[data-ui-id='admin.updates.upgrade.install.start']");
        Assert.Contains("Install update", install.TextContent, StringComparison.Ordinal);
        install.Click();
        Assert.Equal(["install:False"], calls);
        // No manual commands while the in-app installation is possible.
        Assert.Empty(Dom.All(cut, "[data-testid=update-manual-commands]"));
    }

    [Fact]
    public void Postgresql_with_safe_upgrades_needs_the_backup_confirmation_first()
    {
        var cut = Render(Status(readiness: new InstallReadiness { BackupConfirmationRequired = true }));
        var install = Dom.One(cut, "button[data-testid=update-install-start]");
        Assert.True(install.HasAttribute("disabled"));
        Assert.Contains("I have backed up every PostgreSQL database", cut.Markup, StringComparison.Ordinal);
        Dom.One(cut, "input[data-testid=update-install-confirm-backup]").Change(true);
        cut.WaitForAssertion(() => Assert.False(Dom.One(cut, "button[data-testid=update-install-start]").HasAttribute("disabled")));
        Dom.One(cut, "button[data-testid=update-install-start]").Click();
        Assert.Equal(["install:True"], calls);
    }

    [Fact]
    public void A_server_that_cannot_install_says_why_with_the_remedy_and_the_manual_commands()
    {
        var readiness = new InstallReadiness
        {
            Blockers =
            [
                new InstallBlocker(InstallBlockers.NotWritable, "The account 'contextindex' cannot create or rename folders in '/opt/contextindex'.",
                    "sudo chown -R contextindex: /opt/contextindex"),
                new InstallBlocker(InstallBlockers.ManualMigrations, "AutomaticUpgrade is Never."),
            ],
        };
        var cut = Render(Status(readiness: readiness));
        Assert.Equal("blocked", Dom.One(cut, "[data-testid=update-install]").GetAttribute("data-phase"));
        Assert.Empty(Dom.All(cut, "[data-testid=update-install-start]"));
        var blockers = Dom.All(cut, "[data-testid=update-install-blocker]");
        Assert.Equal([InstallBlockers.NotWritable, InstallBlockers.ManualMigrations], blockers.Select(b => b.GetAttribute("data-code")));
        Assert.Contains("The service account cannot write next to the program folder.", blockers[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("cannot create or rename folders in '/opt/contextindex'", blockers[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Database upgrades are run by the operator.", blockers[1].TextContent, StringComparison.Ordinal);
        Assert.Contains("sudo chown -R contextindex: /opt/contextindex", Dom.One(cut, "[data-testid=update-install-remedy]").TextContent, StringComparison.Ordinal);
        Assert.Contains("ContextIndex never does it by itself", cut.Markup, StringComparison.Ordinal);
        var manual = Dom.One(cut, "[data-ui-id='admin.updates.upgrade.manual-commands']");
        Assert.Contains("Linux (systemd, /opt/contextindex/current)", manual.TextContent, StringComparison.Ordinal);
        Assert.Contains("sudo systemctl stop contextindex", manual.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Downloading_and_verifying_show_their_progress_and_can_be_cancelled()
    {
        var download = new DownloadProgress(DownloadState.Downloading, Target, "contextindex-1.2.0-linux-x64.tar.gz", 50, 100, null, null, null, DateTimeOffset.UtcNow);
        var cut = Render(Status(InstallPhase.Downloading), download);
        Assert.Equal("downloading", Dom.One(cut, "[data-testid=update-install]").GetAttribute("data-phase"));
        Assert.Contains("Downloading 1.2.0", Dom.One(cut, "[data-testid=update-install-progress]").TextContent, StringComparison.Ordinal);
        Dom.One(cut, "[data-testid=update-install-cancel]").Click();
        Assert.Equal(["discard"], calls);

        var verifying = Render(Status(InstallPhase.Verifying));
        Assert.Contains("checksum, extraction and a test start of the new programs", Dom.One(verifying, "[data-testid=update-install-progress]").TextContent,
            StringComparison.Ordinal);
        Assert.NotEmpty(Dom.All(verifying, "[data-testid=update-install-cancel]"));
    }

    [Fact]
    public void A_prepared_version_waits_for_the_restart_and_can_be_discarded()
    {
        var prepared = new InstallJournal { State = InstallStates.Prepared, FromVersion = "1.0.0", ToVersion = Target, CarriedOver = ["web/appsettings.json"] };
        var cut = Render(Status(InstallPhase.ReadyToRestart, last: prepared));
        var ready = Dom.One(cut, "[data-testid=update-install-ready]");
        Assert.Contains("ContextIndex 1.2.0 is ready to install.", ready.TextContent, StringComparison.Ordinal);
        Assert.Contains("Kept local configuration: web/appsettings.json.", ready.TextContent, StringComparison.Ordinal);
        Dom.One(cut, "[data-ui-id='admin.updates.upgrade.install.restart']").Click();
        Dom.One(cut, "[data-testid=update-install-discard]").Click();
        Assert.Equal(["restart", "discard"], calls);
        // A prepared journal is not a "last installation" result.
        Assert.Empty(Dom.All(cut, "[data-testid=update-install-last]"));
    }

    [Fact]
    public void Restarting_is_announced_and_offers_no_further_action()
    {
        var cut = Render(Status(InstallPhase.Restarting));
        Assert.Contains("Restarting into ContextIndex 1.2.0", Dom.One(cut, "[data-testid=update-install-restarting]").TextContent, StringComparison.Ordinal);
        Assert.Empty(Dom.All(cut, "button"));
    }

    [Fact]
    public void A_failure_shows_its_reason_a_retry_and_the_manual_commands()
    {
        var cut = Render(Status(InstallPhase.Failed, error: "The test start of cli/contextindex failed (exit code 126)."));
        Assert.Equal("failed", Dom.One(cut, "[data-testid=update-install]").GetAttribute("data-phase"));
        Assert.Contains("The installation failed: The test start of cli/contextindex failed (exit code 126).", Dom.One(cut, "[data-testid=update-install-failed]").TextContent,
            StringComparison.Ordinal);
        Assert.Contains("Try again", Dom.One(cut, "[data-testid=update-install-start]").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(Dom.All(cut, "[data-testid=update-manual-commands]"));
    }

    [Theory]
    [InlineData(InstallStates.Installed, "ContextIndex 1.2.0 was installed from the application", false)]
    [InlineData(InstallStates.RolledBack, "Installing ContextIndex 1.2.0 failed and ContextIndex 1.0.0 was put back: The new version failed to start.", true)]
    [InlineData(InstallStates.Failed, "Installing ContextIndex 1.2.0 failed: The new version failed to start.", true)]
    public void The_last_installation_is_reported(string state, string text, bool manualCommands)
    {
        var last = new InstallJournal
        {
            State = state, FromVersion = "1.0.0", ToVersion = Target, CompletedAt = DateTimeOffset.UtcNow, PreviousRoot = "/opt/contextindex/x.previous-1.0.0",
            Error = state == InstallStates.Installed ? null : "The new version failed to start.",
            RestoredBackup = state == InstallStates.RolledBack ? "/data/backups/20261127T100000Z-pre-upgrade-1.2.0" : null,
        };
        var cut = Render(Status(last: last));
        var callout = Dom.One(cut, "[data-testid=update-install-last]");
        Assert.Equal(state, callout.GetAttribute("data-state"));
        Assert.Contains(text, callout.TextContent, StringComparison.Ordinal);
        if (state == InstallStates.RolledBack)
            Assert.Contains("The database was restored from /data/backups/20261127T100000Z-pre-upgrade-1.2.0.", callout.TextContent, StringComparison.Ordinal);
        Assert.Equal(manualCommands, Dom.All(cut, "[data-testid=update-manual-commands]").Count > 0);
    }

    [Fact]
    public void Warnings_are_shown_next_to_the_install_button()
    {
        var cut = Render(Status(readiness: new InstallReadiness { Warnings = [InstallWarnings.WritableProgramFolder, InstallWarnings.RestartUnverified] }));
        var warnings = Dom.All(cut, "[data-testid=update-install-warning]");
        Assert.Equal([InstallWarnings.WritableProgramFolder, InstallWarnings.RestartUnverified], warnings.Select(w => w.GetAttribute("data-code")));
        Assert.Contains("a read-only program folder is safer", warnings[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Arabic_explains_why_in_arabic_and_keeps_paths_and_commands_as_left_to_right_code()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        var readiness = new InstallReadiness
        {
            Blockers =
            [
                new InstallBlocker(InstallBlockers.NotWritable,
                    ServiceMessages.Format(ServiceMessages.UpdateBlockNotWritable, "contextindex", "/opt/contextindex"), "sudo chown -R contextindex: /opt/contextindex"),
                new InstallBlocker(InstallBlockers.DiskSpace, ServiceMessages.Format(ServiceMessages.UpdateBlockDiskSpace, "/opt/contextindex", 900, 120)),
            ],
        };
        var cut = Render(Status(readiness: readiness));
        Assert.Contains("التثبيت من التطبيق", Dom.One(cut, "[data-testid=update-install] h3").TextContent, StringComparison.Ordinal);
        var blockers = Dom.All(cut, "[data-testid=update-install-blocker]");
        // The headline and the details are translated; the account, the folder and the sizes stay as they are.
        Assert.Contains("لا يستطيع حساب الخدمة الكتابة بجوار مجلد البرنامج.", blockers[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("لا يستطيع الحساب 'contextindex' إنشاء مجلدات في '/opt/contextindex'", blockers[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("المطلوب 900 MB، والمتاح 120 MB", blockers[1].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot create or rename", cut.Markup, StringComparison.Ordinal);
        // Commands are code blocks (left to right in a right-to-left page through css/rtl.css: .ci-codeblock, pre).
        var remedy = Dom.One(cut, "[data-testid=update-install-remedy]");
        Assert.Contains("ci-codeblock", remedy.ClassName, StringComparison.Ordinal);
        Assert.Equal("sudo chown -R contextindex: /opt/contextindex", remedy.QuerySelector("pre code")!.TextContent);
        Assert.Contains("أوامر الترقية اليدوية", Dom.One(cut, "[data-ui-id='admin.updates.upgrade.manual-commands']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Service_messages_in_a_failure_are_shown_in_the_ui_language()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        var error = ServiceMessages.Format(ServiceMessages.UpdateInstallNotPossible, ServiceMessages.UpdateBlockNoRestartHost);
        var cut = Render(Status(InstallPhase.Failed, error: error));
        Assert.Contains("Diese Instanz kann Updates nicht selbst installieren: Nur der Web-Host installiert Updates",
            Dom.One(cut, "[data-testid=update-install-failed]").TextContent, StringComparison.Ordinal);
    }
}
