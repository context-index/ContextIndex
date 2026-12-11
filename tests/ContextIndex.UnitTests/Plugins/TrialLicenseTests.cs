// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>
/// Trial licences on the client: a signed trial flag and end (default 3 days, the licence service decides per trial), the plugin works fully
/// until the end, then the state is trial-ended (no grace period), and the days left are reported for the UI. A fake issuer signs them here.
/// </summary>
public sealed class TrialLicenseTests
{
    private const string Plugin = "contextindex.npu-acceleration";
    private const string Instance = "b1c7f3a0-0000-4000-8000-000000000001";
    private static readonly DateTimeOffset Started = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();

    private static LicenseCheck Verify(byte[] file, DateTimeOffset at) =>
        new LicenseVerifier(Publisher.PublicKey).Verify(file, Plugin, Instance, at, new LicenseVerificationOptions());

    [Fact]
    public void A_trial_works_until_its_end_and_then_ends_without_grace()
    {
        var payload = LicenseTrials.Payload(Plugin, "trial@example.org", Instance, Started);
        Assert.Equal((true, Started.AddDays(LicenseTrials.DefaultDays), 0), (payload.IsTrial, payload.ExpiresAt, payload.GraceDays));
        var file = LicenseIssuer.Issue(payload, Publisher.PrivateKeyPem);

        var during = Verify(file, Started.AddDays(1));
        Assert.Equal(PluginLicenseStates.Valid, during.State);
        Assert.True(during.License!.IsTrial);
        var status = new PluginLicenseStatus(during.State, during.Message, Started.AddDays(1), ValidUntil: during.ValidUntil, Trial: true);
        Assert.Equal(2, status.TrialDaysLeft(Started.AddDays(1)));
        Assert.Equal(1, status.TrialDaysLeft(Started.AddDays(2.5)));

        var after = Verify(file, Started.AddDays(3).AddMinutes(1));
        Assert.Equal(PluginLicenseStates.TrialEnded, after.State);
        Assert.False(after.IsUsable);
        Assert.Null(new PluginLicenseStatus(after.State, after.Message, Started.AddDays(4), ValidUntil: after.ValidUntil, Trial: true).TrialDaysLeft(Started.AddDays(4)));
    }

    [Fact]
    public void The_service_decides_the_length_and_a_trial_needs_an_end_without_grace()
    {
        var week = LicenseTrials.Payload(Plugin, "trial@example.org", Instance, Started, days: 7);
        Assert.Equal(Started.AddDays(7), week.ExpiresAt);
        Assert.Equal(PluginLicenseStates.Valid, Verify(LicenseIssuer.Issue(week, Publisher.PrivateKeyPem), Started.AddDays(6)).State);
        Assert.NotNull(LicenseValidation(week with { GraceDays = 3 }));
        Assert.NotNull(LicenseValidation(week with { ExpiresAt = null }));
        // A paid licence (no trial flag) keeps its grace period as before.
        var paid = week with { Trial = null, GraceDays = 2, LicenseId = "LIC-1" };
        Assert.Equal(PluginLicenseStates.Grace, Verify(LicenseIssuer.Issue(paid, Publisher.PrivateKeyPem), Started.AddDays(8)).State);
    }

    private static string? LicenseValidation(LicensePayload payload)
    {
        try
        {
            LicenseIssuer.Issue(payload, Publisher.PrivateKeyPem);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }
}
