// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace ContextIndex.Agent.Protocol;

/// <summary>
/// The HTTP stack of the agent: HTTPS only (plain HTTP on loopback only, for development and tests), the system proxy
/// (<see cref="HttpClient.DefaultProxy"/>: WinHTTP/PAC on Windows, <c>HTTPS_PROXY</c>/<c>NO_PROXY</c> elsewhere) with the default credentials
/// (NTLM/Kerberos), or an explicit proxy, the OS trust store plus an optional extra root certificate, no redirects.
/// </summary>
public static class AgentHttp
{
    private static readonly AsyncLocal<Func<HttpMessageHandler>?> handlerFactory = new();

    /// <summary>
    /// Test hook: a handler instead of the network (the tests point it at a fake server), like the CLI's <c>RemoteApi.HandlerFactory</c>. It is
    /// kept per asynchronous flow, so tests that run in parallel each see their own.
    /// </summary>
    public static Func<HttpMessageHandler>? HandlerFactory
    {
        get => handlerFactory.Value;
        set => handlerFactory.Value = value;
    }

    /// <summary>Checks and normalizes a server address: https, or http on a loopback host; no credentials, query or fragment.</summary>
    public static Uri ParseServer(string server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (!Uri.TryCreate(server.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            throw new AgentException($"The server address must be an https address, not '{server}'.");
        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new AgentException("The server address must not contain credentials, a query or a fragment.");
        if (!IsTransportAllowed(uri))
            throw new AgentException($"The agent connects with HTTPS only: use https://{uri.Authority}{uri.AbsolutePath.TrimEnd('/')} (plain http is accepted on this computer's loopback address only).");
        return uri;
    }

    /// <summary>HTTPS, or HTTP to a loopback host (like the server's OAuth transport rule).</summary>
    public static bool IsTransportAllowed(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && IsLoopback(uri.Host));

    private static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    /// <summary>The handler for the given settings (or the test hook's).</summary>
    public static HttpMessageHandler CreateHandler(AgentSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (HandlerFactory?.Invoke() is { } fake) return fake;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(20),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            AutomaticDecompression = DecompressionMethods.Brotli | DecompressionMethods.GZip,
            UseProxy = true,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials,
        };
        if (settings.Proxy is { Length: > 0 } proxy)
            handler.Proxy = new WebProxy(new Uri(proxy)) { BypassProxyOnLocal = false, UseDefaultCredentials = true };
        if (settings.ExtraRootCertificate is { Length: > 0 } file)
        {
            var extra = LoadCertificate(file);
            handler.SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, certificate, chain, errors) => Validate(certificate, chain, errors, extra),
            };
        }
        return handler;
    }

    /// <summary>A PEM or DER certificate file.</summary>
    public static X509Certificate2 LoadCertificate(string file)
    {
        try
        {
            var text = File.ReadAllText(file);
            return text.Contains("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal)
                ? X509Certificate2.CreateFromPem(text)
                : X509CertificateLoader.LoadCertificate(File.ReadAllBytes(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            throw new AgentException($"The extra root certificate {file} cannot be read: {ex.Message}", AgentExitCodes.Failed, ex);
        }
    }

    /// <summary>
    /// Accepts what the OS trusts; otherwise only a chain error (never a name mismatch) that disappears when the extra root is trusted as well.
    /// </summary>
    internal static bool Validate(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors, X509Certificate2 extraRoot)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || certificate is null) return false;
        using var custom = new X509Chain();
        custom.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        custom.ChainPolicy.CustomTrustStore.Add(extraRoot);
        custom.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        if (chain is not null)
            foreach (var element in chain.ChainElements.Skip(1))
                custom.ChainPolicy.ExtraStore.Add(element.Certificate);
        using var leaf = new X509Certificate2(certificate);
        return custom.Build(leaf);
    }
}
