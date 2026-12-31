// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.AccessControl;
using System.Security.Principal;
using ContextIndex.Cli;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.IntegrationTests.Cli;

/// <summary>
/// The hardening of <c>contextindex service install</c>'s server tray autostart (ServiceCommands.cs): system tools are run by their
/// absolute path, never resolved through PATH or the current directory; a file handed to schtasks sits in a freshly protected folder and
/// stays open (denying writers and deleters) until schtasks is done with it; and a CLI executable an account other than SYSTEM,
/// Administrators or TrustedInstaller could replace is refused rather than trusted with a privileged, automatic, multi-user autostart.
/// </summary>
public sealed class ServiceCommandsTests
{
    [Fact]
    public void Windows_system_tools_are_resolved_to_their_absolute_System32_path()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), ServiceCommands.WindowsTool("schtasks.exe"));
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "sc.exe"), ServiceCommands.WindowsTool("sc.exe"));
        Assert.True(Path.IsPathFullyQualified(ServiceCommands.WindowsTool("schtasks.exe")));
    }

    [Fact]
    public void A_freshly_created_tray_task_temp_directory_is_writable_only_by_trusted_accounts()
    {
        if (!OperatingSystem.IsWindows()) return;
        var directory = ServiceCommands.CreateTrayTaskTempDirectory();
        try
        {
            Assert.True(Directory.Exists(directory));
            // Reading the ACL back (what IsWritableOnlyByTrustedAccounts does) needs only READ_CONTROL, which an object's creator keeps
            // regardless of the DACL it was created with; writing a file into it (what "contextindex service install" itself does right
            // after, already elevated) is deliberately refused to this non-elevated test process by the very ACL under test, so it is not
            // exercised here - proof enough on its own that the directory really is Administrators/SYSTEM-only.
            Assert.True(ServiceCommands.IsWritableOnlyByTrustedAccounts(directory));
            Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(Path.Combine(directory, "contextindex-tray-task-test.xml"), "<Task/>"));
        }
        finally
        {
            // Best effort: this test process itself is not necessarily an elevated Administrator (the ACL this directory was created
            // with is deliberately Administrators-only, so a non-elevated cleanup here can fail the same way an attacker's would).
            TestPaths.TryDeleteDirectory(directory);
        }
    }

    [Fact]
    public void A_file_under_a_normal_users_own_temp_folder_is_not_writable_only_by_trusted_accounts()
    {
        if (!OperatingSystem.IsWindows()) return;
        // %TEMP% carries an explicit access rule for the signed-in account itself (its personal SID, not a trusted one), even when that
        // account happens to be an administrator: an executable there must still be refused for the autostart.
        var file = Path.Combine(Path.GetTempPath(), $"ci-service-commands-{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "not an installed program");
        try
        {
            Assert.False(ServiceCommands.IsWritableOnlyByTrustedAccounts(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void A_read_and_execute_only_grant_to_everyone_is_not_mistaken_for_write_access()
    {
        if (!OperatingSystem.IsWindows()) return;
        // FileSystemRights.Modify and FullControl are composite values that already have the Read&Execute bits turned on, so a naive
        // "(rights & FileSystemRights.Modify) != 0" would wrongly treat a plain Read&Execute grant as if it included write access
        // (they share bits) - this is exactly the grant every real, correctly installed program folder gives Everyone/Users/
        // ALL APPLICATION PACKAGES, so getting it wrong would refuse the autostart for every normal installation. Checked against
        // AccessRuleFacts directly (not the full IsWritableOnlyByTrustedAccounts, which also judges the parent folder - %TEMP% itself
        // is never a trusted parent, which is not what this regression test is about).
        var file = Path.Combine(Path.GetTempPath(), $"ci-service-commands-ro-{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "read and execute only");
        try
        {
            var security = new FileInfo(file).GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            security.AddAccessRule(new FileSystemAccessRule(everyone, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(file).SetAccessControl(security);
            var everyoneSid = everyone.Value;
            var facts = ServiceCommands.AccessRuleFacts(file).ToList();
            var everyoneFact = Assert.Single(facts, f => f.Sid == everyoneSid);
            Assert.False(everyoneFact.Write);
            Assert.False(ServiceDefinition.HasUntrustedWriteAccess(facts));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void A_missing_path_is_treated_like_every_other_untrusted_one()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Neither a file nor a directory exists at this path at all: nothing to read an ACL from, so it is never trusted.
        var missing = Path.Combine(Path.GetTempPath(), $"ci-service-commands-missing-{Guid.NewGuid():N}.xml");
        Assert.False(ServiceCommands.IsWritableOnlyByTrustedAccounts(missing));
    }
}
