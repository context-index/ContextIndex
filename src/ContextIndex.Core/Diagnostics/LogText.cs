// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics.CodeAnalysis;

namespace ContextIndex.Core.Diagnostics;

/// <summary>Text from outside (a route value, a setting, a file or plugin name, a server's message) as it may be written to a log.</summary>
public static class LogText
{
    /// <summary><paramref name="value"/> on one line: every line break becomes a space, so a crafted value cannot add a forged log line.</summary>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? OneLine(string? value) =>
        value?.Replace('\r', ' ').Replace('\n', ' ').Replace('\u0085', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ');
}
