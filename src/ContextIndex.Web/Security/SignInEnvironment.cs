// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Web.Security;

/// <summary>Where the sign-in methods run: the issuer shown by authenticator apps, and (passkeys) the relying party.</summary>
public static class SignInEnvironment
{
    /// <summary>
    /// The issuer of authenticator app entries: "ContextIndex", followed by the host of the public address (or the request) unless it is this
    /// machine, so that entries of several installations can be told apart.
    /// </summary>
    public static string AuthenticatorIssuer(HttpContext http, ContextIndexOptions options)
    {
        var host = Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var configured) ? configured.Host : http.Request.Host.Host;
        return string.IsNullOrWhiteSpace(host) || AccountEndpoints.IsLoopbackHost(host) ? "ContextIndex" : $"ContextIndex ({host})";
    }
}
