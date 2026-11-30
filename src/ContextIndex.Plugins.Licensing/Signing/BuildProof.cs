namespace ContextIndex.Plugins.Signing;

/// <summary>Compact signed identity included in cloud licence requests.</summary>
public sealed record BuildProof(string BuildId, string Version, string Commit, string Signature)
{
    public string HeaderValue() => Convert.ToBase64String(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this, BuildAttestation.Json));
}
