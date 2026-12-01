// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Plugins.Signing;

internal sealed record BuildAttestationPayload(string BuildId, string Version, string Commit, Dictionary<string, string> Hashes, string InventoryHash, DateTimeOffset? BuiltAt = null)
{
    public bool IsValid() => BuildId is { Length: > 0 and <= 128 } && Regex.IsMatch(BuildId, @"\A[A-Za-z0-9][A-Za-z0-9._+-]*\z") &&
        Version is { Length: <= 100 } && !string.IsNullOrWhiteSpace(Version) &&
        Commit is { Length: 40 or 64 } && Commit.All(char.IsAsciiHexDigit) && IsHash(InventoryHash) &&
        Hashes?.ContainsKey("ContextIndex.Core.dll") == true && Hashes.Values.All(IsHash);

    private static bool IsHash(string? hash) => hash is { Length: 64 } && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
