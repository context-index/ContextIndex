// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.Testing;

/// <summary>Provide encrypted key rings for fixture accounts without a Windows DPAPI logon session.</summary>
internal static class TestKeyProtection
{
    private static readonly Lazy<bool> NeedsCertificate = new(ProbeDpapi);
    private static readonly string Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static readonly Lazy<byte[]> Certificate = new(CreateCertificate);

    public static bool NeedsWindowsFallback => NeedsCertificate.Value;

    // Use the host configuration so protectors created outside DI and child CLI processes use the same key ring.
    public static void Configure(string directory, Action<string, string> set)
    {
        if (!NeedsWindowsFallback) return;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"fixture-{Guid.NewGuid():N}.pfx");
        File.WriteAllBytes(path, Certificate.Value);
        set("ContextIndex:DataProtection:CertificatePath", path);
        set("ContextIndex:DataProtection:CertificatePassword", Password);
    }

    private static bool ProbeDpapi()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            new DpapiXmlEncryptor(false, NullLoggerFactory.Instance).Encrypt(new XElement("probe"));
            return false;
        }
        catch (CryptographicException)
        {
            return true;
        }
    }

    private static byte[] CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=ContextIndex test fixture", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(7));
        return certificate.Export(X509ContentType.Pfx, Password);
    }
}
