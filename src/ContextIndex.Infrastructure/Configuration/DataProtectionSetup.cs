// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Configuration;

/// <summary>
/// Data Protection key ring (cookies, antiforgery, OAuth keys, password-reset tokens, encrypted settings) in
/// <c>&lt;data&gt;/keys</c>, encrypted at rest: with the certificate from <c>ContextIndex:DataProtection:CertificatePath</c> when
/// configured, otherwise with DPAPI on Windows. On Linux/macOS without a certificate the keys are stored unencrypted —
/// protect the data directory. Every component that uses the key ring (web host, command-line tool, database bootstrap)
/// must use this setup: a key created without it would be written unencrypted, and certificate-protected keys could not
/// be read.
/// </summary>
public static class DataProtectionSetup
{
    public const string ApplicationName = "ContextIndex";

    public static IServiceCollection AddContextIndexDataProtection(this IServiceCollection services, string keysDirectory, ContextIndexOptions options)
    {
        services.AddDataProtection().UseContextIndexKeyRing(keysDirectory, options.DataProtection);
        return services;
    }

    /// <summary>Persists the key ring in <paramref name="keysDirectory"/> with the application name and key encryption at rest.</summary>
    public static IDataProtectionBuilder UseContextIndexKeyRing(this IDataProtectionBuilder builder, string keysDirectory, DataProtectionOptions? options)
    {
        builder.PersistKeysToFileSystem(new DirectoryInfo(keysDirectory)).SetApplicationName(ApplicationName);
        if (!string.IsNullOrWhiteSpace(options?.CertificatePath))
        {
            // The configured PFX already persists the key. On Windows, importing another copy into
            // the service account's profile fails for hosts running without a loaded user profile.
            var storage = OperatingSystem.IsWindows() ? X509KeyStorageFlags.EphemeralKeySet : X509KeyStorageFlags.DefaultKeySet;
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(options.CertificatePath, options.CertificatePassword, storage);
            builder.ProtectKeysWithCertificate(certificate);
        }
        else if (OperatingSystem.IsWindows())
        {
            builder.ProtectKeysWithDpapi();
        }
        return builder;
    }
}
