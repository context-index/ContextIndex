namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Secret-shaped test values, assembled at run time so that no source line matches the token patterns of secret scanners (they are fake and
/// only exercise the redaction).
/// </summary>
internal static class FakeSecrets
{
    /// <summary>A GitHub personal access token shape (<c>ghp_</c> + 36 characters).</summary>
    public static readonly string GitHubToken = "ghp" + "_" + "abcdefghijklmnopqrstuvwxyz" + "0123456789";
}
