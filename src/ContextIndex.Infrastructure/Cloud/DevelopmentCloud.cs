using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.Infrastructure.Cloud;

public static class DevelopmentCloud
{
    public const string LocalUrl = "https://127.0.0.1:8790";
    public const string StagingVerifier = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEkAMwK+StbtMBOnNToDm9xqls6+fl5kzXCXJkHK9edGBa6QaPzvI0UFdhPOQqkRfMHhBwubzJ3Oq4BLDtJt5JRw==";

    public static void Apply(CommerceOptions commerce, IConfiguration configuration, string target)
    {
        commerce.CloudUrl = target switch
        {
            "local" => LocalUrl,
            "dev" => "https://account-dev.contextindex.ch",
            "staging" => "https://account-staging.contextindex.ch",
            "off" => "",
            _ => throw new ArgumentException("DevelopmentCloud must be off, local, dev or staging.", nameof(target)),
        };
        commerce.Enabled = target != "off";
        commerce.LicenseKeys.Clear();
        if (!commerce.Enabled) return;
        var key = target == "staging" ? StagingVerifier : configuration[$"DevelopmentCloudKeys:{target}"]
            ?? File.ReadAllText(target == "local" ? "D:/ContextIndex-dev-keys/cloud-local/licence.public.txt"
                : Path.Combine("D:/ContextIndex-dev-keys", "cloud", target + ".public.txt")).Trim();
        var spki = PublisherKeys.ParsePublicKey(key);
        using var verifier = PublisherKeys.ImportPublicKey(spki);
        commerce.LicenseKeys.Add(Convert.ToBase64String(spki));
    }
}
