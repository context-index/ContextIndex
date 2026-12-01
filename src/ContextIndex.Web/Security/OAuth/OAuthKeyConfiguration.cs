// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;

namespace ContextIndex.Web.Security.OAuth;

/// <summary>
/// Supplies persistent token signing and encryption keys to OpenIddict: PKCS#12 certificates from configuration, or RSA
/// keys generated once and stored in <c>&lt;data&gt;/keys</c> encrypted with ASP.NET Core Data Protection (whose key
/// ring is persisted in the same folder). Development certificates and ephemeral keys are never used.
/// </summary>
public sealed class OAuthKeyConfiguration(ContextIndexOptions options, DataPaths paths, IDataProtectionProvider dataProtection,
    ILogger<OAuthKeyConfiguration> logger) : IConfigureOptions<OpenIddictServerOptions>
{
    private const string Purpose = "ContextIndex.OAuth.Keys.v1";
    private static readonly Lock Gate = new();

    public void Configure(OpenIddictServerOptions server)
    {
        var oauth = options.OAuth;
        var signing = LoadCertificate(oauth.SigningCertificatePath, oauth.SigningCertificatePassword) is { } signingCertificate
            ? (SecurityKey)new X509SecurityKey(signingCertificate)
            : LoadOrCreateRsaKey("oauth-signing.key");
        var encryption = LoadCertificate(oauth.EncryptionCertificatePath, oauth.EncryptionCertificatePassword) is { } encryptionCertificate
            ? (SecurityKey)new X509SecurityKey(encryptionCertificate)
            : LoadOrCreateRsaKey("oauth-encryption.key");
        server.SigningCredentials.Add(new SigningCredentials(signing, SecurityAlgorithms.RsaSha256));
        server.EncryptionCredentials.Add(new EncryptingCredentials(encryption, SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512));
    }

    private static X509Certificate2? LoadCertificate(string? path, string? password)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey) throw new InvalidOperationException($"The OAuth certificate '{path}' has no private key.");
        return certificate;
    }

    private RsaSecurityKey LoadOrCreateRsaKey(string fileName)
    {
        var protector = dataProtection.CreateProtector(Purpose, fileName);
        var file = Path.Combine(paths.KeysDirectory, fileName);
        lock (Gate)
        {
            if (File.Exists(file))
            {
                try
                {
                    var rsa = RSA.Create();
                    rsa.ImportPkcs8PrivateKey(protector.Unprotect(Convert.FromBase64String(File.ReadAllText(file).Trim())), out _);
                    return ToKey(rsa);
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException)
                {
                    // The Data Protection key ring was lost or replaced: issue a new key (existing tokens become invalid).
                    var backup = file + ".invalid-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
                    File.Move(file, backup);
                    logger.LogError(ex, "The OAuth key {File} could not be decrypted; it was moved to {Backup} and a new key is generated. " +
                                        "Previously issued OAuth tokens are no longer valid.", file, backup);
                }
            }
            var created = RSA.Create(3072);
            var protectedKey = Convert.ToBase64String(protector.Protect(created.ExportPkcs8PrivateKey()));
            var temporary = file + ".tmp";
            File.WriteAllText(temporary, protectedKey);
            File.Move(temporary, file, overwrite: true);
            logger.LogInformation("Generated OAuth key {File}", file);
            return ToKey(created);
        }
    }

    private static RsaSecurityKey ToKey(RSA rsa)
    {
        var parameters = rsa.ExportParameters(false);
        var id = Convert.ToHexStringLower(SHA256.HashData([.. parameters.Modulus!, .. parameters.Exponent!]))[..16];
        return new RsaSecurityKey(rsa) { KeyId = id };
    }
}
