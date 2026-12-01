// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>Publisher keys, the .cipkg archive rules and package signatures (keys are generated per test, never stored).</summary>
public sealed class PackageSigningTests
{
    private const string Manifest = """
        { "schemaVersion": 1, "id": "acme.lines", "name": "Lines", "version": "1.2.0", "publisher": { "name": "Acme" }, "license": "MIT",
          "pluginApiVersion": 1, "host": { "minVersion": "0.9.0" }, "capabilities": ["content-analyzer"] }
        """;

    private static readonly IReadOnlyDictionary<string, string> Files = new Dictionary<string, string>
    {
        ["Acme.Lines.dll"] = Hash("dll"), ["contextindex-plugin.json"] = Hash("manifest"), ["data/words.txt"] = Hash("words"),
    };

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void A_foreign_key_cannot_claim_the_ContextIndex_signer_name()
    {
        var firstParty = PublisherKeys.Generate();
        var foreign = PublisherKeys.Generate();
        var signature = PackageSigner.Sign(Files, "contextindex.test", "1.0.0", "ContextIndex", foreign.PrivateKeyPem);
        var result = PackageSigner.Verify(signature, Files, "contextindex.test", "1.0.0",
            fingerprint => fingerprint == firstParty.Fingerprint
                ? new TrustedPublisherKey("ContextIndex", Convert.FromBase64String(firstParty.PublicKey))
                : null);
        Assert.Equal(PackageSignatureState.Untrusted, result.State);
        Assert.Equal(foreign.Fingerprint, result.Fingerprint);
    }

    private static byte[] Zip(params (string Name, byte[] Content, int Attributes)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content, attributes) in entries)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                if (attributes != 0) entry.ExternalAttributes = attributes;
                using var target = entry.Open();
                target.Write(content);
            }
        }
        return stream.ToArray();
    }

    private static (string, byte[], int) File(string name, string content = "x") => (name, Encoding.UTF8.GetBytes(content), 0);

    private static string Reject(byte[] package, PackageLimits? limits = null) =>
        Assert.Throws<PluginPackageException>(() => PluginPackageArchive.Read(new MemoryStream(package), null, limits)).Message;

    [Theory]
    [InlineData(PublisherKeys.EcdsaP256)]
    [InlineData(PublisherKeys.EcdsaP384)]
    public void Generated_keys_have_stable_fingerprints_and_parse_from_pem_and_base64(string algorithm)
    {
        var pair = PublisherKeys.Generate(algorithm);
        Assert.Equal(algorithm, pair.Algorithm);
        Assert.Equal(64, pair.Fingerprint.Length);
        Assert.Equal(pair.Fingerprint, PublisherKeys.Fingerprint(pair.PublicKey));
        var pem = "-----BEGIN PUBLIC KEY-----\n" + pair.PublicKey + "\n-----END PUBLIC KEY-----";
        Assert.Equal(pair.Fingerprint, PublisherKeys.Fingerprint(pem));
        Assert.Equal(pair.Fingerprint, PublisherKeys.NormalizeFingerprint(PublisherKeys.FormatFingerprint(pair.Fingerprint).ToUpperInvariant()));
        Assert.Null(PublisherKeys.NormalizeFingerprint("abc"));
        using var rsa = RSA.Create(2048);
        Assert.Throws<FormatException>(() => PublisherKeys.ParsePublicKey(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
        Assert.Throws<FormatException>(() => PublisherKeys.ParsePublicKey("not a key"));
    }

    [Fact]
    public void Encrypted_private_keys_need_their_password()
    {
        var pair = PublisherKeys.Generate(password: "correct horse");
        Assert.Contains("ENCRYPTED PRIVATE KEY", pair.PrivateKeyPem, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => PublisherKeys.ImportPrivateKey(pair.PrivateKeyPem));
        Assert.Throws<FormatException>(() => PublisherKeys.ImportPrivateKey(pair.PrivateKeyPem, "wrong"));
        using var key = PublisherKeys.ImportPrivateKey(pair.PrivateKeyPem, "correct horse");
        Assert.Equal(pair.Fingerprint, PublisherKeys.Fingerprint(key.ExportSubjectPublicKeyInfo()));
    }

    [Theory]
    [InlineData("../evil.dll", "relative path segment")]
    [InlineData("lib/../../evil.dll", "relative path segment")]
    [InlineData("/etc/evil.dll", "absolute path")]
    [InlineData("C:/Windows/evil.dll", "drive letter")]
    [InlineData("lib\\evil.dll", "backslash")]
    [InlineData("evil.dll:stream", "not allowed")]
    [InlineData("CON.dll", "reserved device name")]
    [InlineData("lib/nul.txt", "reserved device name")]
    [InlineData("lib/COM1", "reserved device name")]
    [InlineData(".hidden.dll", "hidden")]
    [InlineData("lib/.git/config.txt", "hidden")]
    [InlineData("tool.exe", "file type")]
    [InlineData("script.ps1", "file type")]
    [InlineData("trailing.dll.", "ends with a dot")]
    [InlineData("./a.dll", "relative path segment")]
    [InlineData("a//b.dll", "empty path segment")]
    public void Dangerous_or_unexpected_entry_names_are_rejected(string name, string reason)
    {
        var message = Reject(Zip(File("contextindex-plugin.json", Manifest), File(name)));
        Assert.Contains(reason, message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_name_with_an_inner_space_is_allowed()
    {
        var contents = PluginPackageArchive.Read(new MemoryStream(Zip(File("contextindex-plugin.json", Manifest), File("my data.txt"))));
        Assert.Contains(contents.Files, f => f.Path == "my data.txt");
    }

    [Fact]
    public void Symbolic_links_special_files_duplicates_and_missing_manifests_are_rejected()
    {
        var link = unchecked((int)(0xA1FFu << 16));
        Assert.Contains("symbolic link", Reject(Zip(File("contextindex-plugin.json", Manifest), ("lib.dll", "/etc/passwd"u8.ToArray(), link))));
        var device = unchecked((int)(0x21B6u << 16));
        Assert.Contains("special file", Reject(Zip(File("contextindex-plugin.json", Manifest), ("dev.txt", [], device))));
        Assert.Contains("reparse point", Reject(Zip(File("contextindex-plugin.json", Manifest), ("junction.dll", [1], 0x400))));
        Assert.Contains("more than once", Reject(Zip(File("contextindex-plugin.json", Manifest), File("A.dll"), File("a.DLL"))));
        Assert.Contains("no manifest", Reject(Zip(File("Acme.dll"))));
        Assert.Contains("root of the package", Reject(Zip(File("contextindex-plugin.json", Manifest), File("lib/signature"))));
        Assert.Contains("not a valid ZIP", Reject("this is not a zip"u8.ToArray()));
        Assert.Contains("empty", Reject(Zip()));
    }

    [Fact]
    public void Size_count_and_compression_limits_are_enforced()
    {
        var big = new byte[3 * 1024 * 1024];
        RandomNumberGenerator.Fill(big);
        Assert.Contains("larger than", Reject(Zip(File("contextindex-plugin.json", Manifest), ("big.dll", big, 0)), new PackageLimits { MaxFileBytes = 1024 * 1024 }));
        Assert.Contains("expands to more than", Reject(Zip(File("contextindex-plugin.json", Manifest), ("big.dll", big, 0)),
            new PackageLimits { MaxTotalBytes = 2 * 1024 * 1024 }));
        Assert.Contains("more than 3 entries", Reject(Zip(File("contextindex-plugin.json", Manifest), File("a.txt"), File("b.txt"), File("c.txt")),
            new PackageLimits { MaxEntries = 3 }));
        // A zip bomb: 20 MB of zeros compress to a few KB.
        Assert.Contains("compression ratio", Reject(Zip(File("contextindex-plugin.json", Manifest), ("zeros.txt", new byte[20 * 1024 * 1024], 0))));
    }

    [Fact]
    public void A_valid_package_is_extracted_with_the_hashes_of_the_written_bytes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "cipkg-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Zip(File("contextindex-plugin.json", Manifest), File("Acme.Lines.dll", "dll"), File("runtimes/linux-x64/native/libacme.so", "so"),
                File("de/Acme.Lines.resources.dll", "res"), ("signature", "{}"u8.ToArray(), 0));
            var contents = PluginPackageArchive.Read(new MemoryStream(package), directory);
            Assert.Equal(["Acme.Lines.dll", "contextindex-plugin.json", "de/Acme.Lines.resources.dll", "runtimes/linux-x64/native/libacme.so"], contents.Files.Select(f => f.Path));
            Assert.Equal("{}"u8.ToArray(), contents.Signature);
            Assert.Equal(Hash("dll"), contents.Hashes["Acme.Lines.dll"]);
            Assert.True(System.IO.File.Exists(Path.Combine(directory, "runtimes", "linux-x64", "native", "libacme.so")));
            Assert.Equal(contents.Files, PluginPackageArchive.HashDirectory(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static TrustedPublisherKey Trusted(PublisherKeyPair pair, string name = "Acme") => new(name, Convert.FromBase64String(pair.PublicKey));

    [Fact]
    public void Signatures_are_trusted_untrusted_unsigned_or_invalid()
    {
        var acme = PublisherKeys.Generate();
        var other = PublisherKeys.Generate(PublisherKeys.EcdsaP384);
        var signature = PackageSigner.Sign(Files, "acme.lines", "1.2.0", "Acme Ltd", acme.PrivateKeyPem);
        Func<string, TrustedPublisherKey?> trustAcme = f => f == acme.Fingerprint ? Trusted(acme) : null;

        var trusted = PackageSigner.Verify(signature, Files, "acme.lines", "1.2.0", trustAcme);
        Assert.Equal(PackageSignatureState.Trusted, trusted.State);
        Assert.Equal("Acme", trusted.Publisher); // the trust store's name, not the self-declared one
        Assert.Equal(acme.Fingerprint, trusted.Fingerprint);

        var untrusted = PackageSigner.Verify(signature, Files, "acme.lines", "1.2.0", _ => null);
        Assert.Equal(PackageSignatureState.Untrusted, untrusted.State);
        Assert.Equal("Acme Ltd", untrusted.Publisher);

        Assert.Equal(PackageSignatureState.Unsigned, PackageSigner.Verify(null, Files, "acme.lines", "1.2.0", trustAcme).State);

        // A different key cannot sign in the name of a trusted fingerprint.
        var forged = PackageSigner.Sign(Files, "acme.lines", "1.2.0", "Acme Ltd", other.PrivateKeyPem);
        var forgedJson = Encoding.UTF8.GetString(forged).Replace(other.Fingerprint, acme.Fingerprint, StringComparison.Ordinal);
        Assert.Equal(PackageSignatureState.Invalid, PackageSigner.Verify(Encoding.UTF8.GetBytes(forgedJson), Files, "acme.lines", "1.2.0", trustAcme).State);
        var swapped = System.Text.Json.Nodes.JsonNode.Parse(forged)!.AsObject();
        swapped["publicKey"] = acme.PublicKey;
        swapped["keyFingerprint"] = acme.Fingerprint;
        Assert.Equal(PackageSignatureState.Invalid, PackageSigner.Verify(Encoding.UTF8.GetBytes(swapped.ToJsonString()), Files, "acme.lines", "1.2.0", trustAcme).State);
        Assert.Equal(PackageSignatureState.Invalid, PackageSigner.Verify(Encoding.UTF8.GetBytes(swapped.ToJsonString()), Files, "acme.lines", "1.2.0", _ => null).State);
    }

    [Fact]
    public void Any_change_to_the_package_or_the_signature_invalidates_it()
    {
        var acme = PublisherKeys.Generate();
        var signature = PackageSigner.Sign(Files, "acme.lines", "1.2.0", "Acme Ltd", acme.PrivateKeyPem);
        Func<string, TrustedPublisherKey?> trust = f => f == acme.Fingerprint ? Trusted(acme) : null;
        PackageSignatureVerification Check(IReadOnlyDictionary<string, string> files, byte[]? sig = null, string id = "acme.lines", string version = "1.2.0") =>
            PackageSigner.Verify(sig ?? signature, files, id, version, trust);

        var changed = new Dictionary<string, string>(Files) { ["Acme.Lines.dll"] = Hash("patched") };
        Assert.Contains("changed Acme.Lines.dll", Check(changed).Detail, StringComparison.Ordinal);
        var added = new Dictionary<string, string>(Files) { ["Extra.dll"] = Hash("extra") };
        Assert.Contains("added Extra.dll", Check(added).Detail, StringComparison.Ordinal);
        var removed = Files.Where(f => f.Key != "data/words.txt").ToDictionary();
        Assert.Contains("missing data/words.txt", Check(removed).Detail, StringComparison.Ordinal);
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, id: "acme.other").State);
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, version: "1.3.0").State);
        Assert.Equal(PackageSignatureState.Invalid, Check(changed).State);

        var json = Encoding.UTF8.GetString(signature);
        var tamperedPublisher = Encoding.UTF8.GetBytes(json.Replace("Acme Ltd", "Evil Ltd", StringComparison.Ordinal));
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, tamperedPublisher).State);
        var node = System.Text.Json.Nodes.JsonNode.Parse(signature)!.AsObject();
        var bytes = Convert.FromBase64String(node["signature"]!.GetValue<string>());
        bytes[5] ^= 0x01;
        node["signature"] = Convert.ToBase64String(bytes);
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, Encoding.UTF8.GetBytes(node.ToJsonString())).State);
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, "{ not json"u8.ToArray()).State);
        Assert.Equal(PackageSignatureState.Invalid, Check(Files, "{\"format\":\"other\"}"u8.ToArray()).State);
    }

    [Fact]
    public void The_builder_packs_and_signs_folders_deterministically()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cipkg-src-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "data"));
        try
        {
            System.IO.File.WriteAllText(Path.Combine(folder, "contextindex-plugin.json"), Manifest);
            System.IO.File.WriteAllText(Path.Combine(folder, "Acme.Lines.dll"), "dll");
            System.IO.File.WriteAllText(Path.Combine(folder, "data", "words.txt"), "words");
            var key = PublisherKeys.Generate();
            var signedAt = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
            using var first = new MemoryStream();
            using var second = new MemoryStream();
            PluginPackageBuilder.Create(folder, first, new PackageSigningKey(key.PrivateKeyPem, "Acme"), signedAt);
            PluginPackageBuilder.Create(folder, second, new PackageSigningKey(key.PrivateKeyPem, "Acme"), signedAt);
            var contents = PluginPackageArchive.Read(new MemoryStream(first.ToArray()));
            var verification = PackageSigner.Verify(contents.Signature, contents.Hashes, "acme.lines", "1.2.0", f => f == key.Fingerprint ? Trusted(key) : null);
            Assert.Equal(PackageSignatureState.Trusted, verification.State);
            Assert.Equal(signedAt, verification.SignedAt);
            // ECDSA signatures are randomized; everything but the signature entry is byte-identical.
            Assert.Equal(contents.Files, PluginPackageArchive.Read(new MemoryStream(second.ToArray())).Files);

            using var unsigned = new MemoryStream();
            PluginPackageBuilder.Create(folder, unsigned);
            Assert.Null(PluginPackageArchive.Read(new MemoryStream(unsigned.ToArray())).Signature);
            using var resigned = new MemoryStream();
            var other = PublisherKeys.Generate();
            PluginPackageBuilder.Sign(new MemoryStream(unsigned.ToArray()), resigned, new PackageSigningKey(other.PrivateKeyPem, "Other"));
            var again = PluginPackageArchive.Read(new MemoryStream(resigned.ToArray()));
            Assert.Equal(PackageSignatureState.Untrusted, PackageSigner.Verify(again.Signature, again.Hashes, "acme.lines", "1.2.0", _ => null).State);

            System.IO.File.WriteAllText(Path.Combine(folder, "run.exe"), "nope");
            Assert.Throws<PluginPackageException>(() => PluginPackageBuilder.Create(folder, new MemoryStream()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
