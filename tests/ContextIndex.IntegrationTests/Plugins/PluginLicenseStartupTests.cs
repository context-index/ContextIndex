// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// A licence status a plugin reported before the host had started (its services were not attached yet) can only say that the licence cannot
/// be checked yet: the startup pass checks such a plugin again, so a valid licence is recognized right after every start (problem P-24).
/// </summary>
public sealed class PluginLicenseStartupTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Plugin = "acme.startup-licence";
    private const string Sha = "sha-acme-startup-licence";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-licence-startup-" + Guid.NewGuid().ToString("N"));
    private readonly PluginRuntime runtime;
    private PluginLicenseStatus answer = new(PluginLicenseStates.Valid, null, DateTimeOffset.UtcNow);
    private int checks;

    public PluginLicenseStartupTests()
    {
        runtime = new PluginRuntime(new PluginOptions { Enabled = true }, Path.Combine(directory, "plugins"), Path.Combine(directory, "native"), NullLogger.Instance);
        runtime.RegisterLicensedPluginForTests(Sha, Plugin);
        runtime.SetLicenseCheck(Sha, Plugin, _ =>
        {
            Interlocked.Increment(ref checks);
            return Task.FromResult(answer);
        });
    }

    public void Dispose()
    {
        runtime.Dispose();
        try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
    }

    private static PluginLicenseStatus NotYet() =>
        new(PluginLicenseStates.Invalid, "The license cannot be checked yet: ContextIndex has not finished starting.", DateTimeOffset.UtcNow);

    [Fact]
    public async Task A_status_reported_before_the_start_is_provisional_and_the_startup_pass_replaces_it_with_the_real_one()
    {
        // A plugin built with an older licensing package reports "cannot be checked yet" while it registers.
        runtime.RecordLicenseStatus(Plugin, NotYet());
        Assert.True(runtime.IsLicenseStatusProvisional(Plugin));
        Assert.NotNull(runtime.LicenseRefusal(Plugin));

        runtime.AttachServices(new ServiceCollection().BuildServiceProvider());
        Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
        Assert.Equal(1, checks);
        Assert.False(runtime.IsLicenseStatusProvisional(Plugin));
        Assert.Equal(PluginLicenseStates.Valid, runtime.LicenseStatus(Plugin)!.State);
        Assert.Null(runtime.LicenseRefusal(Plugin));
        // Checked once: the next pass has nothing to do.
        Assert.Equal(0, await runtime.RunUnreportedLicenseChecksAsync("hourly pass", Ct));
    }

    [Fact]
    public async Task An_invalid_licence_found_after_the_start_stays_refused_and_is_not_checked_again_by_the_startup_pass()
    {
        answer = new PluginLicenseStatus(PluginLicenseStates.SignatureInvalid, "not signed by the publisher", DateTimeOffset.UtcNow);
        runtime.RecordLicenseStatus(Plugin, NotYet());
        runtime.AttachServices(new ServiceCollection().BuildServiceProvider());
        Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
        Assert.Equal(PluginLicenseStates.SignatureInvalid, runtime.LicenseStatus(Plugin)!.State);
        Assert.NotNull(runtime.LicenseRefusal(Plugin));
        Assert.False(runtime.IsLicenseStatusProvisional(Plugin));
        Assert.Equal(0, await runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
        Assert.Equal(1, checks);
    }
}
