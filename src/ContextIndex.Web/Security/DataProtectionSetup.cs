using System.Security.Cryptography.X509Certificates;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;

namespace ContextIndex.Web.Security;

/// <summary>
/// Data Protection key ring (cookies, antiforgery, OAuth tokens) in <c>&lt;data&gt;/keys</c>, encrypted at rest:
/// with the certificate from <c>ContextIndex:DataProtection:CertificatePath</c> when configured, otherwise with DPAPI
/// on Windows. On Linux/macOS without a certificate the keys are stored unencrypted — protect the data directory.
/// </summary>
public static class DataProtectionSetup
{
    public static IServiceCollection AddContextIndexDataProtection(this IServiceCollection services, string keysDirectory, ContextIndexOptions options)
    {
        var builder = services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory))
            .SetApplicationName("ContextIndex");
        if (!string.IsNullOrWhiteSpace(options.DataProtection.CertificatePath))
        {
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(options.DataProtection.CertificatePath, options.DataProtection.CertificatePassword);
            builder.ProtectKeysWithCertificate(certificate);
        }
        else if (OperatingSystem.IsWindows())
        {
            builder.ProtectKeysWithDpapi();
        }
        return services;
    }
}
