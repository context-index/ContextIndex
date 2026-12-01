// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Text;

/// <summary>
/// Files that typically hold secrets and are never indexed, whatever the configured extensions or exclusion patterns:
/// environment files (<c>.env</c>, <c>.env.local</c>, ...; the templates <c>.env.example</c>, <c>.env.sample</c>,
/// <c>.env.template</c> and <c>.env.dist</c> are indexed), private keys and key stores, credential files of package managers
/// and tools (also <c>nuget.config</c>, which can hold package source passwords), Terraform state and variable files, and files named like secrets (<c>secrets.json</c>, <c>app.secret.yaml</c>).
/// </summary>
public static class SensitiveFiles
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env", ".pem", ".key", ".p12", ".pfx", ".jks", ".keystore", ".truststore", ".ppk", ".gpg", ".pgp", ".asc", ".kdbx",
        ".tfvars", ".tfstate", ".secret", ".secrets", ".cer", ".der", ".p8", ".ovpn",
    };

    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519", "id_rsa.pub", "id_dsa.pub", "id_ecdsa.pub", "id_ed25519.pub",
        ".npmrc", ".yarnrc.yml", ".pypirc", ".netrc", "_netrc", ".pgpass", ".git-credentials", ".htpasswd", ".dockercfg",
        "credentials", "credentials.json", "credentials.yml", "credentials.yaml", "client_secret.json", "service-account.json",
        "serviceaccount.json", "kubeconfig", "terraform.tfstate.backup", "secring.gpg", "local.settings.json",
        // Package manager configuration that can hold feed credentials (NuGet package source passwords, yarn/pip/cargo tokens).
        "nuget.config", ".yarnrc", "pip.conf", "pip.ini", "credentials.toml", "settings-security.xml",
    };

    private static readonly HashSet<string> EnvironmentTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env.example", ".env.sample", ".env.template", ".env.dist", ".env.defaults",
    };

    private static readonly HashSet<string> SecretDirectories = new(StringComparer.OrdinalIgnoreCase) { ".ssh", ".gnupg", ".aws", ".azure", ".kube", ".m2" };

    /// <summary>True when the file must never be indexed.</summary>
    public static bool IsSensitive(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (SecretDirectories.Contains(segments[i])) return true;
        }
        var name = segments[^1];
        if (EnvironmentTemplates.Contains(name) || IsTemplateOf(name)) return false;
        if (Names.Contains(name)) return true;
        // .env, .env.local, .env.production, production.env
        if (name.Equals(".env", StringComparison.OrdinalIgnoreCase) || name.StartsWith(".env.", StringComparison.OrdinalIgnoreCase)) return true;
        var dot = name.LastIndexOf('.');
        if (dot >= 0 && Extensions.Contains(name[dot..])) return true;
        // secrets.json, app.secrets.yaml, client-secret.toml, my_secret.properties
        var stem = dot > 0 ? name[..dot] : name;
        return stem.Contains("secret", StringComparison.OrdinalIgnoreCase) && dot > 0 && IsConfigurationExtension(name[dot..]);
    }

    /// <summary>"x.env.example", "config.secrets.example.json" style templates are fine to index.</summary>
    private static bool IsTemplateOf(string name) =>
        name.EndsWith(".example", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sample", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".template", StringComparison.OrdinalIgnoreCase) || name.Contains(".example.", StringComparison.OrdinalIgnoreCase)
        || name.Contains(".sample.", StringComparison.OrdinalIgnoreCase) || name.Contains(".template.", StringComparison.OrdinalIgnoreCase);

    private static bool IsConfigurationExtension(string extension) => extension.ToLowerInvariant() is
        ".json" or ".jsonc" or ".yml" or ".yaml" or ".toml" or ".ini" or ".cfg" or ".conf" or ".properties" or ".xml" or ".txt" or ".env";
}
