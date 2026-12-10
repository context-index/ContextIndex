// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Core.ClientAgents;

/// <summary>
/// The secret-like values ContextIndex recognises in text: private keys, common token formats (ContextIndex API keys and client agent
/// device tokens, Hugging Face, GitHub, GitLab, Slack, OpenAI-style, AWS access keys, JWTs), passwords in connection strings and
/// assignments of keys named like password/secret/token/api key. Shared by the chat's redaction of retrieved passages (which replaces them)
/// and the client agent's secret scan (which skips files that contain one). Every pattern has a match timeout of one second, so a caller
/// must expect <see cref="RegexMatchTimeoutException"/>.
/// </summary>
public static partial class SecretPatterns
{
    /// <summary>The replacement of <see cref="Redact"/> for a token or a secret value.</summary>
    public const string Placeholder = "[REDACTED]";

    /// <summary>The replacement of <see cref="Redact"/> for a whole private key block.</summary>
    public const string PrivateKeyPlaceholder = "[REDACTED PRIVATE KEY]";

    /// <summary>Names of the patterns, as <see cref="FindFirst"/> reports them.</summary>
    public static class Kinds
    {
        public const string PrivateKey = "private-key";
        public const string Token = "token";
        public const string ConnectionString = "connection-string";
        public const string Assignment = "assignment";
    }

    /// <summary>
    /// Replaces every secret-like value with a placeholder; assignments and connection strings keep the key name, so the text stays
    /// understandable. <paramref name="redacted"/> tells whether anything was replaced.
    /// </summary>
    public static string Redact(string text, out bool redacted)
    {
        ArgumentNullException.ThrowIfNull(text);
        var original = text;
        text = PrivateKey().Replace(text, PrivateKeyPlaceholder);
        text = Tokens().Replace(text, Placeholder);
        text = ConnectionStringSecret().Replace(text, m => m.Groups["key"].Value + "=" + Placeholder);
        text = Assignment().Replace(text, m => m.Groups["prefix"].Value + Placeholder);
        redacted = !ReferenceEquals(original, text) && !string.Equals(original, text, StringComparison.Ordinal);
        return text;
    }

    /// <summary>True when the text contains a secret-like value (the same patterns as <see cref="Redact"/>).</summary>
    public static bool ContainsSecret(string text) => FindFirst(text) is not null;

    /// <summary>
    /// The kind (<see cref="Kinds"/>) of the first pattern that matches, in the order private key, token, connection string, assignment;
    /// null when none does. Never returns the value itself, so callers can log the result.
    /// </summary>
    public static string? FindFirst(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (PrivateKey().IsMatch(text)) return Kinds.PrivateKey;
        if (Tokens().IsMatch(text)) return Kinds.Token;
        if (ConnectionStringSecret().IsMatch(text)) return Kinds.ConnectionString;
        if (Assignment().IsMatch(text)) return Kinds.Assignment;
        return null;
    }

    /// <summary>A PEM private key block, from its BEGIN to its END line.</summary>
    [GeneratedRegex(@"-----BEGIN (?:[A-Z ]+ )?PRIVATE KEY-----[\s\S]*?-----END (?:[A-Z ]+ )?PRIVATE KEY-----", RegexOptions.CultureInvariant, 1000)]
    public static partial Regex PrivateKey();

    /// <summary>Well-known token formats (cix_ API keys, cid_ device tokens, hf_, GitHub, GitLab, Slack, sk-, AWS access keys, JWTs).</summary>
    [GeneratedRegex(@"\b(?:cix_[A-Za-z0-9_-]{16,}|cid_[A-Za-z0-9_-]{16,}|hf_[A-Za-z0-9]{20,}|gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|glpat-[A-Za-z0-9_-]{20,}|xox[abprs]-[A-Za-z0-9-]{10,}|sk-(?:proj-|ant-)?[A-Za-z0-9_-]{20,}|(?:AKIA|ASIA)[A-Z0-9]{16}|eyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,})", RegexOptions.CultureInvariant, 1000)]
    public static partial Regex Tokens();

    /// <summary>A secret in a connection string (<c>Password=…</c>, <c>AccountKey=…</c>, …); group <c>key</c> is the key name.</summary>
    [GeneratedRegex(@"(?<key>\b(?:Password|Pwd|AccountKey|SharedAccessKey|Secret|ClientSecret))\s*=\s*[^;""'\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    public static partial Regex ConnectionStringSecret();

    /// <summary>
    /// key: "value" / key = 'value' / KEY=value, for names that denote secrets; short or placeholder-like values are kept. Group
    /// <c>prefix</c> is everything before the value.
    /// </summary>
    [GeneratedRegex(@"(?<prefix>\b[\w.-]*(?:password|passwd|secret|api[_-]?key|access[_-]?key|auth[_-]?token|private[_-]?key|client[_-]?secret)[\w.-]*[""']?\s*[:=]\s*(?<quote>[""']?))(?!\[REDACTED\]|\$\{|\{\{|<|%|\*{3})[^\s""',;]{8,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    public static partial Regex Assignment();
}
