// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Notifications;

/// <summary>The host's delivery override. Administration always edits the stored channel.</summary>
public sealed record MailDeliveryRoute(string Mode, string? CaptureHost = null, int CapturePort = 1025, Uri? Inbox = null)
{
    public static MailDeliveryRoute Saved { get; } = new("saved");

    public EmailChannelSettings Resolve(EmailChannelSettings saved) => this.Mode switch
    {
        "capture" => new EmailChannelSettings
        {
            Enabled = true,
            Host = this.CaptureHost,
            Port = this.CapturePort,
            Security = SmtpSecurityModes.None,
            FromAddress = saved.FromAddress ?? "contextindex@example.test",
            FromName = saved.FromName,
            AllowPasswordReset = saved.AllowPasswordReset,
        },
        "off" => new EmailChannelSettings { Enabled = false },
        _ => saved,
    };
}
