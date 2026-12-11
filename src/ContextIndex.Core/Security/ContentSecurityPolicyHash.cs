// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Core.Security;

/// <summary>Hash sources of a Content-Security-Policy (<c>'sha256-…'</c>) for inline content the server renders itself.</summary>
public static class ContentSecurityPolicyHash
{
    /// <summary>
    /// The source that allows exactly <paramref name="content"/> as the text of an inline element. Browsers hash the text after the
    /// HTML parser normalized line endings to LF, so render the content with LF line endings (<see cref="WithLfLineEndings"/>).
    /// </summary>
    public static string Sha256(string content) =>
        "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(content))) + "'";

    /// <summary><paramref name="content"/> with LF line endings, the form a browser hashes (source files may use CRLF).</summary>
    public static string WithLfLineEndings(string content) => content.ReplaceLineEndings("\n");
}
