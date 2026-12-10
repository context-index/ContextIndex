// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.UnitTests.ClientAgents;

/// <summary>The secret patterns shared by the chat redaction and the client agent's secret scan, including the cid_ device tokens.</summary>
public sealed class SecretPatternsTests
{
    // Built at run time so the source file itself never contains a token-shaped literal.
    private static string Token(string prefix, int length) => prefix + new string('A', length / 2) + new string('7', length - length / 2);

    [Fact]
    public void Device_tokens_are_redacted_like_api_keys()
    {
        var device = Token(ClientAgentProtocol.DeviceTokenPrefix, 43);
        var apiKey = Token("cix_", 43);
        var text = $"agent token {device} and key {apiKey}.";
        var redacted = SecretPatterns.Redact(text, out var changed);
        Assert.True(changed);
        Assert.DoesNotContain(device, redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(apiKey, redacted, StringComparison.Ordinal);
        Assert.Equal($"agent token {SecretPatterns.Placeholder} and key {SecretPatterns.Placeholder}.", redacted);
        Assert.Equal(SecretPatterns.Kinds.Token, SecretPatterns.FindFirst(device));
    }

    [Fact]
    public void Short_prefix_lookalikes_are_not_secrets()
    {
        Assert.Null(SecretPatterns.FindFirst("cid_short and acid_test"));
        Assert.False(SecretPatterns.ContainsSecret("The cid_ prefix marks device tokens."));
    }

    [Fact]
    public void Each_kind_is_reported_without_the_value()
    {
        var pem = "-----BEGIN RSA " + "PRIVATE KEY-----\nMIIBOgIBAAJBAK\n-----END RSA " + "PRIVATE KEY-----";
        Assert.Equal(SecretPatterns.Kinds.PrivateKey, SecretPatterns.FindFirst("x\n" + pem + "\ny"));
        Assert.Equal(SecretPatterns.Kinds.Token, SecretPatterns.FindFirst("key " + Token("gh" + "p_", 36)));
        Assert.Equal(SecretPatterns.Kinds.ConnectionString, SecretPatterns.FindFirst("Server=db;User Id=app;Pass" + "word=hunter2;"));
        Assert.Equal(SecretPatterns.Kinds.Assignment, SecretPatterns.FindFirst("client_sec" + "ret: \"q8ZtV3nLw2Rk\""));
        Assert.Null(SecretPatterns.FindFirst("The password policy requires 12 characters."));
        Assert.Null(SecretPatterns.FindFirst("api_key = ${API_KEY}"));
    }

    [Fact]
    public void Redaction_keeps_key_names_and_marks_private_keys()
    {
        var pem = "-----BEGIN " + "PRIVATE KEY-----\nabc\n-----END " + "PRIVATE KEY-----";
        var text = $"{pem}\nPass" + "word=hunter2;\napi_key: \"Zx81kq0PlmN2\"";
        var redacted = SecretPatterns.Redact(text, out var changed);
        Assert.True(changed);
        Assert.Equal($"{SecretPatterns.PrivateKeyPlaceholder}\nPass" + $"word={SecretPatterns.Placeholder};\napi_key: \"{SecretPatterns.Placeholder}\"", redacted);
        var plain = "Nothing to see here.";
        Assert.Same(plain, SecretPatterns.Redact(plain, out var unchanged));
        Assert.False(unchanged);
    }
}
