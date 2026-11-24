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
