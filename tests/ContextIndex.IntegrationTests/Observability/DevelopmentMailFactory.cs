// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.IntegrationTests.Notifications;

namespace ContextIndex.IntegrationTests.Observability;

public sealed class DevelopmentMailFactory(string? mode, string environment = "Development") : WebTestFactory
{
    public FakeSmtpServer Capture { get; } = new();
    public FakeSmtpServer Saved { get; } = new();
    protected override string EnvironmentName => environment;

    protected override IReadOnlyDictionary<string, string?> Settings
    {
        get
        {
            var settings = new Dictionary<string, string?>
            {
                ["ContextIndex:DevMail:SmtpHost"] = "127.0.0.1",
                ["ContextIndex:DevMail:SmtpPort"] = this.Capture.Port.ToString(CultureInfo.InvariantCulture),
                ["ContextIndex:DevMail:WebUrl"] = "http://127.0.0.1:1080",
            };
            if (mode is not null) settings["ContextIndex:DevMail:Mode"] = mode;
            return settings;
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await this.Capture.DisposeAsync();
        await this.Saved.DisposeAsync();
    }
}
