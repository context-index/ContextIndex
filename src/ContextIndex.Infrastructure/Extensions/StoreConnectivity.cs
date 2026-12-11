// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net.Http;
using System.Security.Authentication;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Why the server could not reach the plugin catalog (the store needs an internet connection on the server where ContextIndex runs, not on
/// the administrator's computer): name resolution, timeout, TLS, refused connection or an HTTP status. Shown to administrators with the
/// "server offline or catalog unreachable" notice of the store.
/// </summary>
public static class StoreConnectivity
{
    public const string Dns = "dns";
    public const string Timeout = "timeout";
    public const string Tls = "tls";
    public const string Connection = "connection";
    public const string TooLarge = "too-large";
    public const string Network = "network";
    /// <summary>The prefix of an HTTP status reason (<c>http-404</c>).</summary>
    public const string HttpPrefix = "http-";

    /// <summary>The reason code of a failed request.</summary>
    public static string Classify(Exception exception) => exception switch
    {
        TaskCanceledException or TimeoutException => Timeout,
        InvalidDataException => TooLarge,
        HttpRequestException { StatusCode: { } status } => HttpPrefix + (int)status,
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => Dns,
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => Tls,
        HttpRequestException { InnerException: AuthenticationException } => Tls,
        HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } => Connection,
        _ => Network,
    };
}
