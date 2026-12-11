// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ContextIndex.Plugins.Signing;

/// <summary>The release-signed envelope shared by the host and the cloud.</summary>
public sealed record BuildAttestation(string Format, int FormatVersion, string Algorithm, string Payload, string Signature)
{
    public const string FileName = "build-attestation.json";
    public const string WireFormat = "contextindex-build-attestation";
    public static JsonSerializerOptions Json { get; } = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static BuildAttestation Sign(string folder, string version, string commit, DateTimeOffset builtAt, string pem, string? password = null)
    {
        using var key = PublisherKeys.ImportPrivateKey(pem, password);
        if (PublisherKeys.AlgorithmOf(key) != PublisherKeys.EcdsaP256)
            throw new ArgumentException("Build attestation requires a P-256 key.", nameof(pem));
        var inventory = Inventory(folder);
        // The full inventory may include thousands of web assets and native dependencies. Its digest
        // commits to every path and hash while keeping the signed seat request and GET header small.
        var hashes = inventory.Where(e => e.Key.StartsWith("ContextIndex.", StringComparison.Ordinal) &&
            !e.Key.Contains('/') && e.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToDictionary();
        var inventoryHash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(inventory)));
        var id = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { builtAt = builtAt.ToUniversalTime(), inventoryHash })));
        var release = new BuildAttestationPayload(id, version, commit, hashes, inventoryHash, builtAt.ToUniversalTime());
        if (!release.IsValid()) throw new ArgumentException("Invalid build identity or file hashes.");
        var payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(release, Json));
        if (payload.Length > 65536) throw new ArgumentException("Build attestation payload exceeds 64 KiB.");
        return new(WireFormat, 1, PublisherKeys.EcdsaP256, payload, Convert.ToBase64String(PublisherKeys.Sign(key, SignedBytes(payload)).Signature));
    }

    public string HeaderValue() => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this, Json));

    public bool VerifyIdentity(string verifier)
    {
        if (this.Format != WireFormat || this.FormatVersion != 1 || this.Algorithm != PublisherKeys.EcdsaP256 ||
            this.Payload is not { Length: > 0 and <= 65536 } || this.Signature is not { Length: 88 }) return false;
        try
        {
            var signature = Convert.FromBase64String(this.Signature);
            if (signature.Length != 64 || Convert.ToBase64String(signature) != this.Signature ||
                !PublisherKeys.Verify(PublisherKeys.ParsePublicKey(verifier), this.Algorithm, SignedBytes(this.Payload), signature)) return false;
            var bytes = Convert.FromBase64String(this.Payload);
            return Convert.ToBase64String(bytes) == this.Payload && JsonSerializer.Deserialize<BuildAttestationPayload>(bytes, Json)?.IsValid() == true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    public bool Matches(string folder)
    {
        var release = JsonSerializer.Deserialize<BuildAttestationPayload>(Convert.FromBase64String(this.Payload), Json);
        var inventory = Inventory(folder);
        return release is not null && release.InventoryHash == Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(inventory))) &&
            release.Hashes.All(e => inventory.TryGetValue(e.Key, out var actual) && actual == e.Value);
    }

    private static byte[] SignedBytes(string payload) => Encoding.UTF8.GetBytes(WireFormat + "/1\n" + payload);

    private static SortedDictionary<string, string> Inventory(string folder)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked build asset: " + path);
            using var stream = File.OpenRead(path);
            result.Add(Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/'), Convert.ToHexStringLower(SHA256.HashData(stream)));
        }
        void Tree(string directory)
        {
            if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked build directory: " + directory);
            foreach (var file in Directory.EnumerateFiles(directory)) Add(file);
            foreach (var child in Directory.EnumerateDirectories(directory)) Tree(child);
        }
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(path);
            if (Path.GetExtension(name).ToLowerInvariant() is ".dll" or ".so" or ".dylib" or ".exe" ||
                name is "ContextIndex.Web" or "contextindex" or "createdump" || name.Contains(".so.", StringComparison.Ordinal) ||
                name.EndsWith(".deps.json", StringComparison.Ordinal) || name.EndsWith(".runtimeconfig.json", StringComparison.Ordinal) ||
                name.EndsWith(".staticwebassets.endpoints.json", StringComparison.Ordinal)) Add(path);
        }
        foreach (var name in new[] { "wwwroot", "runtimes" }.Concat(CultureInfo.GetCultures(CultureTypes.AllCultures)
            .Select(c => c.Name).Where(n => n.Length > 0)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var directory = Path.Combine(folder, name);
            if (Directory.Exists(directory)) Tree(directory);
        }
        if (!result.ContainsKey("ContextIndex.Core.dll")) throw new IOException("Missing ContextIndex.Core.dll in publish folder.");
        return result;
    }
}
