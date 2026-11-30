using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Infrastructure.Plugins;

public sealed record HostBuildState(string State, BuildProof? Attestation = null)
{
    // TODO(release coordinator): embed the offline production build verifier (Base64 DER SPKI).
    // Deliberately compiled into the product so deployment configuration cannot replace it.
    public const string ProductionVerifier = "";
    public bool Allows(string? builds) => this.State != "modified" || builds == "any";

    public static HostBuildState Inspect(string directory, bool development, IReadOnlyList<string> devVerifiers)
        => Verify(directory, ProductionVerifier, development, devVerifiers);

    internal static HostBuildState Verify(string directory, string productionVerifier, bool development, IReadOnlyList<string> devVerifiers)
    {
        var path = Path.Combine(directory, BuildAttestation.FileName);
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 16 * 1024 * 1024) return new("modified");
            var document = JsonSerializer.Deserialize<BuildAttestation>(stream, BuildAttestation.Json);
            if (document is null) return new("modified");
            bool Trusted(string key) => !string.IsNullOrWhiteSpace(key) && document.VerifyIdentity(key);
            var official = Trusted(productionVerifier);
            if (!(official || development && devVerifiers.Any(Trusted)) || !document.Matches(directory)) return new("modified");
            return new(official ? "official" : "development", document.Identity);
        }
        catch (FileNotFoundException) when (development && devVerifiers.Count == 0 && !File.Exists(path))
        {
            return new("development");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return new("modified");
        }
    }
}
