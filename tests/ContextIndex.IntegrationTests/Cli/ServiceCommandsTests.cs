// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.AccessControl;
using System.Security.Principal;
using ContextIndex.Cli;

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
    public void Creating_the_tray_task_temp_directory_needs_an_elevated_administrator_token()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Real use is always already elevated ("contextindex service install" requires Environment.IsPrivilegedProcess before it gets
        // anywhere near this): setting the new folder's owner to BUILTIN\Administrators (so it is not left owned by whichever admin's
        // personal account happened to run the install - IsWritableOnlyByTrustedAccounts checks the owner, not just the ACL) needs that
        // same elevation. This test relies on the test process itself being unelevated, so it hits the same boundary a real caller would
        // not; some CI runners (e.g. GitHub Actions' windows-latest) already run their default account privileged, where the call below
        // succeeds instead of throwing, so there is nothing to observe there.
        // (A direct call, not a lambda passed to Assert.Throws: the platform-compat analyzer does not see the OperatingSystem.IsWindows
        // guard above through a closure.)
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "This process is already elevated, so the owner assignment would succeed instead of throwing.");
        Exception? thrown = null;
        try
        {
            ServiceCommands.CreateTrayTaskTempDirectory();
        }
        catch (Exception ex)
        {
            thrown = ex;
        }
        Assert.IsType<IOException>(thrown);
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
        // ALL APPLICATION PACKAGES, so getting it wrong would refuse the autostart for every normal installation. Checked against the
        // Everyone fact alone (not the file's owner fact AccessRuleFacts also yields, which this test's own personal account - not one
        // of the trusted ones - would always fail; ownership has its own, separate regression test below).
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
            var everyoneFact = Assert.Single(ServiceCommands.AccessRuleFacts(file, ServiceCommands.WriteRights), f => f.Sid == everyoneSid);
            Assert.False(everyoneFact.Write);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void An_object_owned_by_a_personal_account_is_untrusted_even_with_a_locked_down_dacl()
    {
        if (!OperatingSystem.IsWindows()) return;
        // A pristine SYSTEM/Administrators-only DACL is not enough on its own: the owner can always rewrite it regardless of what it
        // currently says, so an object owned by anyone outside TrustedExecutableWriterSids must still be refused - including this test
        // process's own, perfectly legitimate (non-elevated) account, which is exactly who ends up owning a file it creates without
        // elevation (the same reason CreateTrayTaskTempDirectory above needs elevation to assign Administrators as owner instead).
        var file = Path.Combine(Path.GetTempPath(), $"ci-service-commands-owner-{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "owned by a personal account");
        try
        {
            var security = new FileInfo(file).GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(administrators, FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(file).SetAccessControl(security);
            Assert.False(ServiceCommands.IsWritableOnlyByTrustedAccounts(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void The_ancestor_walk_reaches_the_drive_root_without_throwing()
    {
        if (!OperatingSystem.IsWindows()) return;
        // A real, small, SYSTEM/Administrators-owned file whose ancestor walk goes all the way up to the drive root (its own folder has
        // no subfolders, so this stays fast). Skipped if this Windows installation does not have it for some reason.
        var hosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        Assert.SkipWhen(!File.Exists(hosts), "No hosts file on this machine.");
        Assert.True(ServiceCommands.IsWritableOnlyByTrustedAccounts(hosts));
    }

    [Fact]
    public void Creating_new_files_in_a_folder_counts_as_write_access_only_under_the_full_mask()
    {
        if (!OperatingSystem.IsWindows()) return;
        // The target's own containing folder needs the full WriteRights check: an untrusted account able to create a new file there,
        // even without being able to replace an existing one, could still plant one of its own beside the executable. An ancestor
        // folder further up only needs the narrower ReplaceRights check (see its own doc comment) - this is the exact distinction
        // between the two masks that IsWritableOnlyByTrustedAccounts applies to the target's own folder versus everything above it.
        var dir = Path.Combine(Path.GetTempPath(), $"ci-service-commands-createfiles-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var security = new DirectoryInfo(dir).GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.CreateFiles, AccessControlType.Allow));
            new DirectoryInfo(dir).SetAccessControl(security);
            var usersSid = users.Value;
            var fullMaskFact = Assert.Single(ServiceCommands.AccessRuleFacts(dir, ServiceCommands.WriteRights), f => f.Sid == usersSid);
            Assert.True(fullMaskFact.Write);
            var replaceMaskFact = Assert.Single(ServiceCommands.AccessRuleFacts(dir, ServiceCommands.ReplaceRights), f => f.Sid == usersSid);
            Assert.False(replaceMaskFact.Write);
        }
        finally
        {
            // Best effort: breaking inheritance above left no explicit rule for this test's own (non-elevated) account either.
            TestPaths.TryDeleteDirectory(dir);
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

    [Fact]
    public void A_symbolic_link_is_refused_without_trusting_whatever_it_points_at()
    {
        if (!OperatingSystem.IsWindows()) return;
        // A reparse point is refused outright, before even looking at what it resolves to: a legitimate installation of this product
        // never uses one next to its executable, and an untrusted account able to plant a symbolic link there could otherwise point an
        // otherwise clean-looking path at a file of its own. (The target here still ends up owned by this test's own, non-elevated
        // account like every other fixture in this file, so on its own it would also fail the later ownership check - the next test
        // isolates the reparse-point detection itself, decoupled from that.)
        var target = Path.Combine(Path.GetTempPath(), $"ci-service-commands-link-target-{Guid.NewGuid():N}.txt");
        var link = Path.Combine(Path.GetTempPath(), $"ci-service-commands-link-{Guid.NewGuid():N}.txt");
        File.WriteAllText(target, "link target");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Needs an elevated token or Developer Mode on this machine; not exercised here either way.
            File.Delete(target);
            return;
        }
        try
        {
            Assert.False(ServiceCommands.IsWritableOnlyByTrustedAccounts(link));
        }
        finally
        {
            File.Delete(link);
            File.Delete(target);
        }
    }

    [Fact]
    public void A_symbolic_link_is_identified_by_its_own_attributes_not_by_resolving_it_first()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Isolates IsReparsePoint itself: it must report true for the link's own path without ever needing to resolve or even look at
        // the target (resolving first and judging the target instead is exactly the ordering bug this guards against), and false for
        // the target, which is just a regular file.
        var target = Path.Combine(Path.GetTempPath(), $"ci-service-commands-link-target2-{Guid.NewGuid():N}.txt");
        var link = Path.Combine(Path.GetTempPath(), $"ci-service-commands-link2-{Guid.NewGuid():N}.txt");
        File.WriteAllText(target, "link target");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            File.Delete(target);
            return;
        }
        try
        {
            Assert.True(ServiceCommands.IsReparsePoint(link));
            Assert.False(ServiceCommands.IsReparsePoint(target));
        }
        finally
        {
            File.Delete(link);
            File.Delete(target);
        }
    }
}
