using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat.Rag;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>
/// Redaction of log text before it is stored or exported: the secret patterns of <see cref="SecretRedactor"/> (API keys, tokens,
/// private keys, passwords in connection strings and assignments) plus bearer/basic credentials, credentials in URLs and
/// token-like query parameters. The application does not log secrets (SecretLoggingTests); this is defense in depth for
/// messages of libraries and exceptions.
/// </summary>
public static partial class LogRedactor
{
    /// <summary>Categories that are never written to the log store or exported: they log full URLs with query strings.</summary>
    public static readonly IReadOnlyList<string> ExcludedCategories =
    [
        "Microsoft.AspNetCore.Hosting.Diagnostics",
        "System.Net.Http.HttpClient",
        "OpenTelemetry",
    ];

    public static bool IsExcluded(string category)
    {
        foreach (var prefix in ExcludedCategories)
            if (category.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>A structured value: removed when its name denotes a secret (SetupToken, Password, ApiKey, …), otherwise redacted like text.</summary>
    public static string RedactValue(string name, string? value) =>
        SensitiveName().IsMatch(name) ? SecretRedactor.Placeholder : Redact(value);

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var result = SecretRedactor.Redact(text, out _);
        result = Authorization().Replace(result, m => m.Groups["scheme"].Value + " " + SecretRedactor.Placeholder);
        result = UrlCredentials().Replace(result, "://" + SecretRedactor.Placeholder + "@");
        result = QueryToken().Replace(result, m => m.Groups["key"].Value + "=" + SecretRedactor.Placeholder);
        result = NamedToken().Replace(result, m => m.Groups["key"].Value + SecretRedactor.Placeholder);
        return result;
    }

    [GeneratedRegex(@"\b(?<scheme>Bearer|Basic)\s+[A-Za-z0-9._~+/=-]{8,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Authorization();

    [GeneratedRegex(@"token|secret|password|passwd|pwd|api_?key|credential|cookie|authorization", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SensitiveName();

    [GeneratedRegex(@"://[^/\s:@]+:[^/\s@]+@", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex UrlCredentials();

    // "one-time token: 3f9c…", "token=…", "code: …" (the first-run setup token, recovery and reset codes) with long values.
    [GeneratedRegex(@"(?<key>\b(?:token|code|secret)\b\s*[:=]\s*)[A-Za-z0-9_\-]{16,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex NamedToken();

    [GeneratedRegex(@"(?<key>[?&](?:access_token|refresh_token|id_token|token|code|code_verifier|client_secret|key|api_key|apikey|password|sig|signature))=[^&\s""']+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex QueryToken();
}
