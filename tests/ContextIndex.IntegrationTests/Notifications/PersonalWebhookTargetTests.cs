// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Notifications;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.AspNetCore.Http;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>"Allow internal webhook targets" applies to system webhooks only: a user's personal webhook never reaches internal addresses.</summary>
public sealed class PersonalWebhookTargetTests
{
    private static readonly NotificationMessage Message = new()
    {
        EventType = NotificationEventTypes.CpuHigh, TypeName = "High CPU", Severity = NotificationSeverity.Warning, SeverityName = "Warning", Title = "High CPU use",
    };

    [Fact]
    public async Task Personal_webhooks_are_refused_for_internal_targets_while_system_webhooks_may_use_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var receiver = await LocalHttpServer.StartAsync(async context =>
        {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsync("INTERNAL-BODY-CANARY", ct);
        });
        var policy = new WebhookPolicySettings { AllowInternalTargets = true, AllowHttp = true, AllowPersonalWebhooks = true };
        var sender = new WebhookSender(TimeProvider.System);
        var target = new WebhookTarget(receiver.BaseUrl + "/hook", WebhookFormats.Generic, null, null, null);

        var system = await sender.SendAsync(target, Message, policy, ct);
        Assert.False(system.Success);
        Assert.Contains("INTERNAL-BODY-CANARY", system.Error, StringComparison.Ordinal);
        var requests = receiver.Requests.Count;

        var personal = await sender.SendAsync(target, Message, policy, ct, personal: true);
        Assert.False(personal.Success);
        Assert.True(personal.Permanent);
        Assert.DoesNotContain("INTERNAL-BODY-CANARY", personal.Error, StringComparison.Ordinal);
        Assert.Equal(requests, receiver.Requests.Count);
    }
}
