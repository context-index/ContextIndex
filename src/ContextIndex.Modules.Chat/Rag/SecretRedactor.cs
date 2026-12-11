// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Modules.Chat.Rag;

/// <summary>
/// Replaces secret-like values in retrieved passages before they are put into a prompt: private keys, common token formats (ContextIndex
/// API keys and device tokens, Hugging Face, GitHub, GitLab, Slack, OpenAI-style, AWS access keys, JWTs), passwords in connection strings
/// and assignments of keys named like password/secret/token/api key. This is defense in depth: indexed sources should not contain secrets,
/// but a model must never see (and repeat) one. The replacement keeps the key name so answers stay understandable. The patterns are
/// <see cref="SecretPatterns"/> (shared with the client agent's secret scan).
/// </summary>
public static class SecretRedactor
{
    public const string Placeholder = SecretPatterns.Placeholder;

    public static string Redact(string text, out bool redacted) => SecretPatterns.Redact(text, out redacted);
}
