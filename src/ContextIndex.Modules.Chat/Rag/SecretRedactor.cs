// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>
/// Replaces secret-like values in retrieved passages before they are put into a prompt: private keys, common token formats (ContextIndex
/// API keys, Hugging Face, GitHub, GitLab, Slack, OpenAI-style, AWS access keys, JWTs), passwords in connection strings and assignments of
/// keys named like password/secret/token/api key. This is defense in depth: indexed sources should not contain secrets, but a model must
/// never see (and repeat) one. The replacement keeps the key name so answers stay understandable.
/// </summary>
public static partial class SecretRedactor
{
    public const string Placeholder = "[REDACTED]";

    public static string Redact(string text, out bool redacted)
    {
        var original = text;
        text = PrivateKey().Replace(text, "[REDACTED PRIVATE KEY]");
        text = Tokens().Replace(text, Placeholder);
        text = ConnectionStringSecret().Replace(text, m => m.Groups["key"].Value + "=" + Placeholder);
        text = Assignment().Replace(text, m => m.Groups["prefix"].Value + Placeholder);
        redacted = !ReferenceEquals(original, text) && !string.Equals(original, text, StringComparison.Ordinal);
        return text;
    }

    [GeneratedRegex(@"-----BEGIN (?:[A-Z ]+ )?PRIVATE KEY-----[\s\S]*?-----END (?:[A-Z ]+ )?PRIVATE KEY-----", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"\b(?:cix_[A-Za-z0-9_-]{16,}|hf_[A-Za-z0-9]{20,}|gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|glpat-[A-Za-z0-9_-]{20,}|xox[abprs]-[A-Za-z0-9-]{10,}|sk-(?:proj-|ant-)?[A-Za-z0-9_-]{20,}|(?:AKIA|ASIA)[A-Z0-9]{16}|eyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Tokens();

    [GeneratedRegex(@"(?<key>\b(?:Password|Pwd|AccountKey|SharedAccessKey|Secret|ClientSecret))\s*=\s*[^;""'\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ConnectionStringSecret();

    // key: "value" / key = 'value' / KEY=value, for names that denote secrets; short or placeholder-like values are kept.
    [GeneratedRegex(@"(?<prefix>\b[\w.-]*(?:password|passwd|secret|api[_-]?key|access[_-]?key|auth[_-]?token|private[_-]?key|client[_-]?secret)[\w.-]*[""']?\s*[:=]\s*(?<quote>[""']?))(?!\[REDACTED\]|\$\{|\{\{|<|%|\*{3})[^\s""',;]{8,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Assignment();
}
