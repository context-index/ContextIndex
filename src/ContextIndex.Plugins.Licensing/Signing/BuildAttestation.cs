using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextIndex.Plugins.Signing;

/// <summary>The build id commits to the build time and the complete, ordinally sorted inventory.
/// The separate signature over the identity lets the cloud verify it without the full inventory.</summary>
public sealed record BuildAttestation(BuildProof Identity, DateTimeOffset BuiltAt, SortedDictionary<string, string> Files)
{
    public const string FileName = "build-attestation.json";
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static BuildAttestation Sign(string folder, string version, string commit, DateTimeOffset builtAt, string pem, string? password = null)
    {
        using var key = PublisherKeys.ImportPrivateKey(pem, password);
        if (PublisherKeys.AlgorithmOf(key) != PublisherKeys.EcdsaP256)
            throw new ArgumentException("Build attestation requires a P-256 key.", nameof(pem));
        var files = Inventory(folder);
        var identity = new BuildProof(BuildId(files, builtAt), version, commit, "");
        var signature = PublisherKeys.Sign(key, SignedBytes(identity)).Signature;
        return new(identity with { Signature = Convert.ToBase64String(signature) }, builtAt, files);
    }

    public bool VerifyIdentity(string verifier)
    {
        if (this.Identity is not { BuildId.Length: 64, Version.Length: > 0, Commit.Length: > 0, Signature.Length: > 0 }) return false;
        return PublisherKeys.Verify(PublisherKeys.ParsePublicKey(verifier), PublisherKeys.EcdsaP256,
            SignedBytes(this.Identity), Convert.FromBase64String(this.Identity.Signature));
    }

    public bool Matches(string folder)
    {
        if (this.Files is null) return false;
        var inventory = Inventory(folder);
        return this.Identity.BuildId == BuildId(inventory, this.BuiltAt) && inventory.Count == this.Files.Count &&
            inventory.All(entry => this.Files.TryGetValue(entry.Key, out var hash) && hash == entry.Value);
    }

    private static byte[] SignedBytes(BuildProof identity) => JsonSerializer.SerializeToUtf8Bytes(
        new[] { "contextindex-build/1", identity.BuildId, identity.Version, identity.Commit });

    private static string BuildId(SortedDictionary<string, string> files, DateTimeOffset time)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { builtAt = time.ToUniversalTime(), files });
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static SortedDictionary<string, string> Inventory(string folder)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked build asset: " + path);
            using var stream = File.OpenRead(path);
            result.Add(Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/'), Convert.ToHexStringLower(SHA256.HashData(stream)));
        }
        void Tree(string directory)
        {
            if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked build directory: " + directory);
            foreach (var file in Directory.EnumerateFiles(directory)) Add(file);
            foreach (var child in Directory.EnumerateDirectories(directory)) Tree(child);
        }
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(path);
            if (Path.GetExtension(name).ToLowerInvariant() is ".dll" or ".so" or ".dylib" or ".exe" ||
                name is "ContextIndex.Web" or "contextindex" or "createdump" || name.Contains(".so.", StringComparison.Ordinal) ||
                name.EndsWith(".deps.json", StringComparison.Ordinal) || name.EndsWith(".runtimeconfig.json", StringComparison.Ordinal) ||
                name.EndsWith(".staticwebassets.endpoints.json", StringComparison.Ordinal)) Add(path);
        }
        foreach (var name in new[] { "wwwroot", "runtimes" }.Concat(CultureInfo.GetCultures(CultureTypes.AllCultures)
            .Select(c => c.Name).Where(n => n.Length > 0)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var directory = Path.Combine(folder, name);
            if (Directory.Exists(directory)) Tree(directory);
        }
        if (!result.ContainsKey("ContextIndex.Core.dll")) throw new IOException("Missing ContextIndex.Core.dll in publish folder.");
        return result;
    }
}
