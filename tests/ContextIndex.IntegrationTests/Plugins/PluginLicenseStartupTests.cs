// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    /// <summary>When set, the plugin's check answers with this instead of <see cref="answer"/> (the number of the check, from 1).</summary>
    private Func<int, PluginLicenseStatus>? respond;
    private int checks;
    private readonly ManualClock clock = new(DateTimeOffset.UtcNow);

    public PluginLicenseStartupTests()
    {
        runtime = new PluginRuntime(new PluginOptions { Enabled = true }, Path.Combine(directory, "plugins"), Path.Combine(directory, "native"), NullLogger.Instance);
        runtime.RegisterLicensedPluginForTests(Sha, Plugin);
        runtime.SetLicenseCheck(Sha, Plugin, _ =>
        {
            var number = Interlocked.Increment(ref checks);
            return Task.FromResult(respond?.Invoke(number) ?? answer);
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
    /// <summary>The host's services with <see cref="clock"/> as their time (the runtime's <see cref="PluginRuntime.Clock"/>).</summary>
    private IServiceProvider Services() => new ServiceCollection().AddSingleton<TimeProvider>(clock).BuildServiceProvider();

    /// <summary>What the licence guard reports when its check failed (an exception reading the licence or the database).</summary>
    private PluginLicenseStatus Failed() =>
        new(PluginLicenseStates.Invalid, "The license could not be checked (SqliteException: SQLite Error 5: 'database is locked').", clock.GetUtcNow());

    private PluginLicenseStatus Valid() => new(PluginLicenseStates.Valid, null, clock.GetUtcNow());

    [Fact]
    public async Task A_check_that_failed_at_the_start_is_checked_again_and_a_valid_licence_becomes_usable()
    {
        respond = n => n == 1 ? Failed() : Valid();
        runtime.AttachServices(Services());
        Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
        Assert.Equal(PluginLicenseStates.Invalid, runtime.LicenseStatus(Plugin)!.State);
        Assert.NotNull(runtime.LicenseRefusal(Plugin));
        Assert.False(runtime.IsLicenseStatusProvisional(Plugin));

        // Not at once (the guard is not asked in a loop), but once the report is a few seconds old.
        Assert.Empty(runtime.LicenseChecksDue());
        clock.Advance(PluginRuntime.InvalidRecheckAfter);
        Assert.Equal(new[] { Plugin }, runtime.LicenseChecksDue());
        Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("startup (repeated)", Ct));
        Assert.Equal(2, checks);
        Assert.Equal(PluginLicenseStates.Valid, runtime.LicenseStatus(Plugin)!.State);
        Assert.Null(runtime.LicenseRefusal(Plugin));
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, await runtime.RunUnreportedLicenseChecksAsync("hourly pass", Ct));
    }

    [Fact]
    public async Task A_licence_that_stays_invalid_is_refused_after_every_check_and_other_refusals_are_not_repeated()
    {
        respond = _ => Failed();
        runtime.AttachServices(Services());
        for (var pass = 1; pass <= 3; pass++)
        {
            Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("startup", Ct));
            Assert.Equal(PluginLicenseStates.Invalid, runtime.LicenseStatus(Plugin)!.State);
            Assert.NotNull(runtime.LicenseRefusal(Plugin));
            clock.Advance(TimeSpan.FromSeconds(10));
        }
        Assert.Equal(3, checks);

        // Missing, expired, another instance, tampering: states of the licence itself, found by a check that worked; not repeated.
        foreach (var state in new[] { PluginLicenseStates.Missing, PluginLicenseStates.Expired, PluginLicenseStates.WrongInstance, PluginLicenseStates.TamperingSuspected })
        {
            respond = _ => new PluginLicenseStatus(state, null, clock.GetUtcNow());
            clock.Advance(TimeSpan.FromSeconds(10));
            Assert.Equal(1, await runtime.RunUnreportedLicenseChecksAsync("hourly pass", Ct));
            Assert.Equal(state, runtime.LicenseStatus(Plugin)!.State);
            Assert.NotNull(runtime.LicenseRefusal(Plugin));
            clock.Advance(TimeSpan.FromHours(1));
            Assert.Empty(runtime.LicenseChecksDue());
            // The next state is reported by a check after an upload.
            runtime.RecordLicenseStatus(Plugin, Failed() with { CheckedAt = clock.GetUtcNow() - TimeSpan.FromMinutes(1) });
        }
    }

    [Fact]
    public async Task The_startup_service_repeats_the_pass_after_a_failed_check_until_the_licence_is_usable()
    {
        // The second check (the first repetition) still fails, the third finds the valid licence; time passes between the checks.
        respond = n =>
        {
            var status = n <= 2 ? Failed() : Valid();
            clock.Advance(TimeSpan.FromSeconds(6));
            return status;
        };
        runtime.AttachServices(Services());
        var service = new PluginLicenseStartupChecks(runtime, NullLogger<PluginLicenseStartupChecks>.Instance)
        {
            RetryDelays = [TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero],
        };
        await service.StartAsync(Ct);
        await service.Running!.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        Assert.Equal(3, checks);
        Assert.Equal(PluginLicenseStates.Valid, runtime.LicenseStatus(Plugin)!.State);
        Assert.Null(runtime.LicenseRefusal(Plugin));
        await service.StopAsync(Ct);
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset now = now;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }
}
