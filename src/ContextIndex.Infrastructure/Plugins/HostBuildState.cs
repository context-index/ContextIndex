// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.Infrastructure.Plugins;

public sealed record HostBuildState(string State, BuildAttestation? Attestation = null)
{
    // Deliberately compiled into the product so deployment configuration cannot replace it.
    public const string ProductionVerifier = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEe0yuoOV2sMoJ7ZLN3GGaLA+bLRdDXTh4LWhWpViTdwGmzb9BGy1xyRkMaISrHBtc0n/0zu1DTtXkQdlvDL5VWQ==";
    public bool Allows(string? builds) => this.State != "modified" || builds == "any";

    public static HostBuildState Inspect(string directory, bool development, IReadOnlyList<string> devVerifiers)
        => Verify(directory, ProductionVerifier, development, devVerifiers);

    internal static HostBuildState Verify(string directory, string productionVerifier, bool development, IReadOnlyList<string> devVerifiers)
    {
        var path = Path.Combine(directory, BuildAttestation.FileName);
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 16 * 1024 * 1024) return new("modified");
            var document = JsonSerializer.Deserialize<BuildAttestation>(stream, BuildAttestation.Json);
            if (document is null) return new("modified");
            bool Trusted(string key) => !string.IsNullOrWhiteSpace(key) && document.VerifyIdentity(key);
            var official = Trusted(productionVerifier);
            if (!(official || development && devVerifiers.Any(Trusted)) || !document.Matches(directory)) return new("modified");
            return new(official ? "official" : "development", document);
        }
        catch (FileNotFoundException) when (development && devVerifiers.Count == 0 && !File.Exists(path))
        {
            return new("development");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return new("modified");
        }
    }
}
