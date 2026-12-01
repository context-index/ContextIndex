// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.Infrastructure.Cloud;

public static class DevelopmentCloud
{
    public const string LocalUrl = "https://127.0.0.1:8790";
    public const string StagingVerifier = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEkAMwK+StbtMBOnNToDm9xqls6+fl5kzXCXJkHK9edGBa6QaPzvI0UFdhPOQqkRfMHhBwubzJ3Oq4BLDtJt5JRw==";

    public static string KeyDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_DEV_KEYS")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".contextindex", "dev-keys");

    public static void Apply(CommerceOptions commerce, IConfiguration configuration, string target)
    {
        commerce.CloudUrl = target switch
        {
            "local" => LocalUrl,
            "dev" => "https://account-dev.contextindex.ch",
            "staging" => "https://account-staging.contextindex.ch",
            "off" => "",
            _ => throw new ArgumentException("DevelopmentCloud must be off, local, dev or staging.", nameof(target)),
        };
        commerce.Enabled = target != "off";
        commerce.LicenseKeys.Clear();
        if (!commerce.Enabled) return;
        var key = target == "staging" ? StagingVerifier : configuration[$"DevelopmentCloudKeys:{target}"]
            ?? File.ReadAllText(target == "local" ? Path.Combine(KeyDirectory, "cloud-local", "licence.public.txt")
                : Path.Combine(KeyDirectory, "cloud", target + ".public.txt")).Trim();
        var spki = PublisherKeys.ParsePublicKey(key);
        using var verifier = PublisherKeys.ImportPublicKey(spki);
        commerce.LicenseKeys.Add(Convert.ToBase64String(spki));
    }
}
