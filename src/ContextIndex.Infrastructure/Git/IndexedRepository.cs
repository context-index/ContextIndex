// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Infrastructure.Git;

/// <summary>Checkout identity at index time. Only a digest of the normalized origin is persisted.</summary>
public sealed record IndexedRepository
{
    public string? FolderKey { get; init; }
    public string? Name { get; init; }
    public string Prefix { get; init; } = "";
    public string? OriginKey { get; init; }

    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string? Origin(string? remote)
    {
        if (string.IsNullOrWhiteSpace(remote)) return null;
        var value = remote.Trim();
        if (!value.Contains("://") && value.IndexOf(':') is > 1 and var separator)
            value = "ssh://" + value[..separator] + "/" + value[(separator + 1)..];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("ssh" or "https" or "http" or "git")) return null;
        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
        if (path.Length <= 1) return null;
        var host = uri.IdnHost + (uri.IsDefaultPort || (uri.Scheme == "ssh" && uri.Port == 22) ? "" : ":" + uri.Port);
        return Digest((host + path).ToLowerInvariant());
    }
}
