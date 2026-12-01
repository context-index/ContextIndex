// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Modules.Notifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase;

/// <summary>Protects fixture values in isolated capture hosts without a persistent OS user key ring.</summary>
internal sealed class ShowcaseSecretProtector(IDataProtector protector)
    : INotificationSecretProtector, IObservabilitySecretProtector, ISignInSecretProtector
{
    private readonly IDataProtector protector = protector;

    public static void Register(IServiceCollection services)
    {
        var keys = new EphemeralDataProtectionProvider();
        services.AddSingleton<IDataProtectionProvider>(keys);
        services.AddSingleton<INotificationSecretProtector>(new ShowcaseSecretProtector(keys.CreateProtector("notifications")));
        services.AddSingleton<IObservabilitySecretProtector>(new ShowcaseSecretProtector(keys.CreateProtector("observability")));
        services.AddSingleton<ISignInSecretProtector>(new ShowcaseSecretProtector(keys.CreateProtector("sign-in")));
    }

    public string Protect(string value) => this.protector.Protect(value);
    public string Protect(string value, string purpose) => this.protector.CreateProtector(purpose).Protect(value);
    public string? Unprotect(string protectedValue) => Read(this.protector, protectedValue);
    public string? Unprotect(string protectedValue, string purpose) => Read(this.protector.CreateProtector(purpose), protectedValue);

    private static string? Read(IDataProtector protector, string protectedValue)
    {
        try { return protector.Unprotect(protectedValue); }
        catch (CryptographicException) { return null; }
    }
}
