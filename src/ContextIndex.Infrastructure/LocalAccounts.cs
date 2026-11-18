using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace ContextIndex.Infrastructure;

public sealed record AccountFile(string Salt, string Hash, int Iterations);
/// <summary>Single-user local administrator; PBKDF2 SHA256, per-install salt, fixed-time comparison.</summary>
public sealed class LocalAccounts(string accountPath)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private const int Iterations = 310000;
    public bool Exists => File.Exists(accountPath);
    public async Task<bool> CreateFirstAsync(string password, CancellationToken ct = default)
    {
        if (password.Length < 12 || password.Length > 1024) throw new ArgumentException("Password must have 12-1024 characters.");
        await gate.WaitAsync(ct);
        try
        {
            if (Exists) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(accountPath))!);
            var salt = RandomNumberGenerator.GetBytes(32);
            var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
            var record = new AccountFile(Convert.ToBase64String(salt), Convert.ToBase64String(hash), Iterations);
            // CreateNew avoids overwriting an account created by a concurrent process.
            await using var file = new FileStream(accountPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(file, record, cancellationToken: ct);
            return true;
        }
        finally { gate.Release(); }
    }
    public async Task<bool> VerifyAsync(string password, CancellationToken ct = default)
    {
        if (!Exists || password.Length > 1024) return false;
        try
        {
            await using var file = File.OpenRead(accountPath);
            var account = await JsonSerializer.DeserializeAsync<AccountFile>(file, cancellationToken: ct);
            if (account is null || account.Iterations is < 100000 or > 2000000) return false;
            var salt = Convert.FromBase64String(account.Salt);
            var expected = Convert.FromBase64String(account.Hash);
            if (salt.Length != 32 || expected.Length != 32) return false;
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, account.Iterations, HashAlgorithmName.SHA256, 32);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (Exception ex) when (ex is IOException or JsonException or FormatException or UnauthorizedAccessException) { return false; }
    }
}
