// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;

namespace ContextIndex.UnitTests.Security;

/// <summary>
/// Text from outside in log lines and audit entries: no line break reaches a log (CodeQL cs/log-forging), and an e-mail address typed without
/// a sign-in is never recorded in full (CodeQL cs/exposure-of-sensitive-information).
/// </summary>
public sealed class LogTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("shop-äöü مشروع", "shop-äöü مشروع")]
    [InlineData("shop\r\nAUDIT login.succeeded by admin", "shop  AUDIT login.succeeded by admin")]
    [InlineData("a\nb\rc\u0085d\u2028e\u2029f", "a b c d e f")]
    public void Text_for_logs_stays_on_one_line(string? value, string? expected) => Assert.Equal(expected, LogText.OneLine(value));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("jörg مدير 李 😀", "jörg مدير 李 😀")]
    [InlineData("docs/a b.md (sha256 1f)", "docs/a b.md (sha256 1f)")]
    [InlineData("x\r\n\t\u001b[31m\u0085\u2028\u2029", "x    [31m   ")]
    [InlineData("a\u202Eb\u2066c", "a b c")]
    public void Audit_text_for_logs_keeps_every_language_but_no_control_characters(string? value, string? expected) => Assert.Equal(expected, LogText.Printable(value));

    [Theory]
    [InlineData(null, "?")]
    [InlineData("  ", "?")]
    [InlineData(" jane.doe ", "jane.doe")]
    [InlineData("jane.doe@example.com", "j***@example.com")]
    [InlineData("@example.com", "***@example.com")]
    [InlineData("a@b@example.com", "a***@example.com")]
    [InlineData("jane\r\nAUDIT", "jane??AUDIT")]
    [InlineData("pass word!", "pass?word?")]
    public void A_typed_name_is_rebuilt_and_a_typed_address_is_masked(string? typed, string expected) => Assert.Equal(expected, TypedAccountName.ForAudit(typed));

    [Fact]
    public void A_typed_name_is_limited_to_100_characters() => Assert.Equal(100, TypedAccountName.ForAudit(new string('a', 500)).Length);
}
