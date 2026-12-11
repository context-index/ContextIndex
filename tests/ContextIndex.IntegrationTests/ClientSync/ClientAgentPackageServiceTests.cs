// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Infrastructure.ClientAgents;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// The pieces of the server-hosted downloads (P2-05) without a server: the built-in release key is the pinned one, the owner's signature of
/// SHA256SUMS.txt is verified (a wrong, truncated or foreign signature is refused), and package names map to their platform.
/// </summary>
public sealed class ClientAgentPackageServiceTests
{
    [Fact]
    public void The_built_in_release_key_is_the_pinned_one()
    {
        Assert.Equal(ReleaseSignature.PinnedFingerprint, ReleaseSignature.Fingerprint(ReleaseSignature.PublicKeyPem));
    }

    [Fact]
    public void A_signature_verifies_only_with_its_key_and_its_exact_checksum_list()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = key.ExportSubjectPublicKeyInfoPem();
        var sums = Encoding.UTF8.GetBytes("aa  contextindex-agent-1.0.0-win-x64.msi\n");
        var signature = key.SignData(sums, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        Assert.True(ReleaseSignature.Verify(sums, signature, pem));
        Assert.False(ReleaseSignature.Verify(Encoding.UTF8.GetBytes("ab  contextindex-agent-1.0.0-win-x64.msi\n"), signature, pem));
        Assert.False(ReleaseSignature.Verify(sums, signature[..^1], pem));
        Assert.False(ReleaseSignature.Verify(sums, [], pem));
        Assert.False(ReleaseSignature.Verify(sums, new byte[ReleaseSignature.MaxSignatureBytes + 1], pem));
        // Signed with another key than the owner's: refused by the built-in key.
        Assert.False(ReleaseSignature.Verify(sums, signature));
    }

    [Fact]
    public void The_checksum_list_is_refused_with_a_bad_signature_or_without_entries()
    {
        var sums = Encoding.UTF8.GetBytes(new string('a', 64) + "  contextindex-agent-1.0.0-win-x64.msi\n");
        Assert.Equal(new string('a', 64), ClientAgentPackageService.VerifyChecksumList(sums, null)["contextindex-agent-1.0.0-win-x64.msi"]);
        Assert.Throws<InvalidDataException>(() => ClientAgentPackageService.VerifyChecksumList(sums, new byte[70]));
        Assert.Throws<InvalidDataException>(() => ClientAgentPackageService.VerifyChecksumList(Encoding.UTF8.GetBytes("nothing here\n"), null));
    }

    [Theory]
    [InlineData("contextindex-agent-0.9.0-beta.5-win-x64.msi", "0.9.0-beta.5", "windows", "win-x64", "msi")]
    [InlineData("contextindex-agent-1.2.3-win-x64.zip", "1.2.3", "windows", "win-x64", "archive")]
    [InlineData("contextindex-agent-1.2.3-osx-arm64.pkg", "1.2.3", "macos", "osx-arm64", "pkg")]
    [InlineData("contextindex-agent-1.2.3-osx-arm64.tar.gz", "1.2.3", "macos", "osx-arm64", "archive")]
    [InlineData("contextindex-agent-1.2.3-linux-arm64.rpm", "1.2.3", "linux", "linux-arm64", "rpm")]
    [InlineData("contextindex-agent-1.2.3-linux-x64.deb", "1.2.3", "linux", "linux-x64", "deb")]
    public void Package_names_map_to_their_platform(string name, string version, string os, string rid, string kind)
    {
        Assert.Equal((version, os, rid, kind), ClientAgentPackageService.Parse(name));
    }

    [Theory]
    [InlineData("SHA256SUMS.txt")]
    [InlineData("contextindex-1.2.3-win-x64.zip")]
    [InlineData("contextindex-agent-1.2.3-win-x86.msi")]
    [InlineData("contextindex-agent-1.2.3-win-x64.exe")]
    [InlineData("../contextindex-agent-1.2.3-win-x64.msi")]
    [InlineData("contextindex-agent-1.2.3-win-x64.msi/x")]
    [InlineData(null)]
    public void Other_names_are_not_packages(string? name)
    {
        Assert.Null(ClientAgentPackageService.Parse(name));
    }
}
