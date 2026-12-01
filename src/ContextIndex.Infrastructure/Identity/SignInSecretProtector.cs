// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.AspNetCore.DataProtection;

namespace ContextIndex.Infrastructure.Identity;

/// <summary>Encrypts sign-in secrets with the installation's Data Protection key ring, one protector per purpose (same in every host).</summary>
public sealed class SignInSecretProtector(DataPaths paths, ContextIndexOptions options) : ISignInSecretProtector
{
    private readonly Lazy<IDataProtectionProvider> provider = new(() => DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection));

    public string Protect(string value, string purpose) => provider.Value.CreateProtector(purpose).Protect(value);

    public string? Unprotect(string protectedValue, string purpose)
    {
        try { return provider.Value.CreateProtector(purpose).Unprotect(protectedValue); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}
