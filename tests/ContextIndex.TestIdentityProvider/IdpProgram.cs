// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.TestIdentityProvider;

/// <summary>
/// Runs the simulated provider for manual trials:
/// <c>dotnet run --project tests/ContextIndex.TestIdentityProvider -- [url] [redirect-uri]</c>
/// (defaults: http://127.0.0.1:5199 and http://127.0.0.1:5184/signin-oidc). Users: alice/alice (contextindex-admins),
/// bob/bob (team-alpha), carol/carol (no groups), dave/dave (groups only via userinfo).
/// </summary>
public static class IdpProgram
{
    public static async Task Main(string[] args)
    {
        var url = args.Length > 0 ? args[0] : "http://127.0.0.1:5199";
        var options = new TestIdpOptions();
        if (args.Length > 1) options.RedirectUris = [.. args[1..]];
        await using var idp = await TestIdentityProvider.StartAsync(options, url);
        Console.WriteLine($"Test identity provider (NOT for production) listening on {idp.Issuer}");
        Console.WriteLine($"ContextIndex settings: ContextIndex__Oidc__Enabled=true ContextIndex__Oidc__Authority={idp.Issuer} " +
                          $"ContextIndex__Oidc__ClientId={options.ClientId} ContextIndex__Oidc__ClientSecret={options.ClientSecret}");
        Console.WriteLine("Registered redirect URIs: " + string.Join(", ", options.RedirectUris));
        await idp.WaitForShutdownAsync();
    }
}
