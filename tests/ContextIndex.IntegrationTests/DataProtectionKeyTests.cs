// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The Data Protection key ring in <c>&lt;data&gt;/keys</c> (cookies, antiforgery, OAuth keys, encrypted settings) is encrypted
/// at rest: DPAPI on Windows, or the configured certificate — also for keys created outside the web host.
/// </summary>
public sealed class DataProtectionKeyTests
{
    /// <summary>A key file holds an encrypted secret (of the expected decryptor) and no plaintext master key.</summary>
    internal static void AssertEncryptedKey(string xml, string decryptor)
    {
        Assert.Contains("<encryptedSecret", xml, StringComparison.Ordinal);
        Assert.Contains(decryptor, xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", xml, StringComparison.Ordinal);
    }

    private static string[] KeyFiles(string dataDirectory) => Directory.GetFiles(Path.Combine(dataDirectory, "keys"), "key-*.xml");

    [Fact]
    public void The_data_and_key_ring_directories_are_owner_only_outside_windows()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes; Windows uses the profile's ACLs.");
            return;
        }
        var data = Path.Combine(Path.GetTempPath(), "ci-mode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        try
        {
            File.SetUnixFileMode(data, (UnixFileMode)0b111_101_101);
            var paths = new DataPaths(data);
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Assert.Equal(ownerOnly, File.GetUnixFileMode(paths.DataDirectory));
            Assert.Equal(ownerOnly, File.GetUnixFileMode(paths.KeysDirectory));
        }
        finally
        {
            Directory.Delete(data, recursive: true);
        }
    }

    [Fact]
    public async Task Windows_host_uses_dpapi_and_fails_closed_if_the_profile_is_unavailable()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI is only used on Windows (other platforms use the certificate option).");
            return;
        }
        await using var factory = new WebTestFactory { UsePlatformKeyProtection = true };
        var options = factory.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
        Assert.IsType<DpapiXmlEncryptor>(options.XmlEncryptor);
        if (TestKeyProtection.NeedsWindowsFallback)
        {
            var protector = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
            Assert.Throws<CryptographicException>(() => protector.Protect("probe"));
            Assert.Empty(KeyFiles(factory.DataDirectory));
            return;
        }
        await factory.EnsureAdminAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode); // antiforgery token => key ring
        var keys = KeyFiles(factory.DataDirectory);
        Assert.NotEmpty(keys);
        Assert.All(keys, k => AssertEncryptedKey(File.ReadAllText(k), "DpapiXmlDecryptor"));
    }

    [Fact]
    public async Task A_configured_certificate_encrypts_the_key_ring_of_the_web_host_and_of_the_database_bootstrap()
    {
        var root = TestPaths.NewTempDirectory("ci-dpcert-");
        try
        {
            var certificatePath = Path.Combine(root, "keyring.pfx");
            using (var rsa = RSA.Create(2048))
            {
                var request = new CertificateRequest("CN=ContextIndex key ring test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
                await File.WriteAllBytesAsync(certificatePath, certificate.Export(X509ContentType.Pfx, "test-password"));
            }
            var protection = new Infrastructure.Configuration.DataProtectionOptions { CertificatePath = certificatePath, CertificatePassword = "test-password" };

            await using (var factory = new CertificateFactory(certificatePath))
            {
                await factory.EnsureAdminAsync();
                var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
                Assert.NotEmpty(KeyFiles(factory.DataDirectory));
                Assert.All(KeyFiles(factory.DataDirectory), k => AssertEncryptedKey(File.ReadAllText(k), "EncryptedXmlDecryptor"));
            }

            // The administrator's database selection (connection string encrypted with the key ring) uses the same protection.
            var paths = new DataPaths(Path.Combine(root, "bootstrap"));
            const string connectionString = "Host=db.example;Database=ci;Username=ci;Password=bootstrap-secret-42";
            DatabaseBootstrap.SaveSelection(paths, DatabaseProvider.PostgreSql, connectionString, "admin", protection);
            Assert.DoesNotContain("bootstrap-secret-42", await File.ReadAllTextAsync(paths.DatabaseBootstrapFile), StringComparison.Ordinal);
            Assert.All(KeyFiles(paths.DataDirectory), k => AssertEncryptedKey(File.ReadAllText(k), "EncryptedXmlDecryptor"));
            var modules = new IDatabaseProviderModule[] { new Infrastructure.Sqlite.SqliteProviderModule(), new Infrastructure.PostgreSql.PostgreSqlProviderModule() };
            var resolved = DatabaseBootstrap.Resolve(new ContextIndexOptions { DataProtection = protection }, providerConfigured: false, paths, modules);
            Assert.Equal(connectionString, resolved.ConnectionString);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            TestPaths.TryDeleteDirectory(root);
        }
    }

    private sealed class CertificateFactory(string certificatePath) : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DataProtection:CertificatePath"] = certificatePath,
            ["ContextIndex:DataProtection:CertificatePassword"] = "test-password",
        };
    }

    [Fact]
    public void All_hosts_share_the_key_ring_setup()
    {
        // The web host, the command-line tool and the database bootstrap must not configure Data Protection on their own:
        // a key ring configured without key encryption writes new keys unencrypted.
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var offenders = Directory.EnumerateFiles(Path.Combine(root!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.EndsWith("DataProtectionSetup.cs", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("PersistKeysToFileSystem", StringComparison.Ordinal)
                                                             || text.Contains(".AddDataProtection()", StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(root!, f)).ToList();
        Assert.Empty(offenders);
    }
}
