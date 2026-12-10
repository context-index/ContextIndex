// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ContextIndex.Agent;
using ContextIndex.Agent.Protocol;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The agent's HTTP stack: HTTPS only, a private CA as extra root, and an HTTP proxy (CONNECT) in front of the server.</summary>
public sealed class AgentHttpTests : IDisposable
{
    private const string Token = "cid_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-agent-http-" + Guid.NewGuid().ToString("N")[..12]);

    public AgentHttpTests() => Directory.CreateDirectory(directory);

    [Theory]
    [InlineData("https://ci.example.com", true)]
    [InlineData("https://ci.example.com/base/", true)]
    [InlineData("http://localhost:5000", true)]
    [InlineData("http://127.0.0.1:5000", true)]
    [InlineData("http://[::1]:5000", true)]
    [InlineData("http://ci.example.com", false)]
    [InlineData("https://user:pw@ci.example.com", false)]
    [InlineData("https://ci.example.com/?x=1", false)]
    [InlineData("ftp://ci.example.com", false)]
    [InlineData("ci.example.com", false)]
    public void Only_https_or_loopback_http_is_accepted(string server, bool accepted)
    {
        if (accepted) Assert.EndsWith("/", AgentHttp.ParseServer(server).ToString(), StringComparison.Ordinal);
        else Assert.Throws<AgentException>(() => AgentHttp.ParseServer(server));
    }

    [Fact]
    public async Task A_server_certificate_of_a_private_ca_is_trusted_only_with_the_extra_root()
    {
        using var ca = CreateCa();
        using var tls = new TlsServer(CreateLeaf(ca));
        var caFile = Path.Combine(directory, "ca.pem");
        File.WriteAllText(caFile, ca.ExportCertificatePem());
        var server = new Uri($"https://localhost:{tls.Port}/");

        using (var untrusted = new AgentApiClient(server, Token, new AgentSettings()))
        {
            var failure = await Assert.ThrowsAsync<AgentApiException>(() => untrusted.GetSourceStatusAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
            Assert.Equal(AgentExitCodes.Unreachable, failure.ExitCode);
        }
        using (var trusted = new AgentApiClient(server, Token, new AgentSettings { ExtraRootCertificate = caFile }))
        {
            var status = await trusted.GetSourceStatusAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);
            Assert.Equal(3, status.Generation);
        }
        Assert.Contains(tls.Requests, r => r.StartsWith("GET /api/agent/v1/sources/", StringComparison.Ordinal) && r.Contains("Bearer " + Token, StringComparison.Ordinal));

        // Another CA does not help: only the configured root is added.
        using var other = CreateCa();
        var otherFile = Path.Combine(directory, "other.pem");
        File.WriteAllText(otherFile, other.ExportCertificatePem());
        using var wrong = new AgentApiClient(server, Token, new AgentSettings { ExtraRootCertificate = otherFile });
        await Assert.ThrowsAsync<AgentApiException>(() => wrong.GetSourceStatusAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Requests_go_through_the_configured_proxy()
    {
        using var ca = CreateCa();
        using var tls = new TlsServer(CreateLeaf(ca));
        using var proxy = new ConnectProxy();
        var caFile = Path.Combine(directory, "ca.pem");
        File.WriteAllText(caFile, ca.ExportCertificatePem());
        using var client = new AgentApiClient(new Uri($"https://localhost:{tls.Port}/"), Token,
            new AgentSettings { Proxy = $"http://127.0.0.1:{proxy.Port}", ExtraRootCertificate = caFile });
        var status = await client.GetSourceStatusAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);
        Assert.Equal(3, status.Generation);
        Assert.Contains(proxy.Connects, c => c == $"localhost:{tls.Port}");
    }

    private static X509Certificate2 CreateCa()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=ContextIndex Test CA " + Guid.NewGuid().ToString("N")[..8], key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 CreateLeaf(X509Certificate2 ca)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, true, false));
        using var signed = request.Create(ca, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(29), RandomNumberGenerator.GetBytes(8));
        using var withKey = signed.CopyWithPrivateKey(key);
        // Windows SChannel needs a persisted key: round-trip through PKCS#12.
        return X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pfx), null);
    }

    /// <summary>A minimal HTTPS server on loopback that answers every request with a source status.</summary>
    private sealed class TlsServer : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 certificate;
        private readonly CancellationTokenSource stop = new();

        public TlsServer(X509Certificate2 certificate)
        {
            this.certificate = certificate;
            listener.Start();
            _ = AcceptAsync();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public ConcurrentQueue<string> Requests { get; } = new();

        private async Task AcceptAsync()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(stop.Token); }
                catch (Exception) { return; }
                _ = ServeAsync(client);
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    await using var ssl = new SslStream(client.GetStream());
                    await ssl.AuthenticateAsServerAsync(certificate);
                    var head = await ReadHeadAsync(ssl);
                    Requests.Enqueue(head);
                    var body = """{"sourceId":"00000000-0000-0000-0000-000000000001","generation":3,"state":"active"}""";
                    var response = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";
                    await ssl.WriteAsync(Encoding.UTF8.GetBytes(response));
                }
                catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or SocketException)
                {
                    // The client refused the certificate.
                }
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
            certificate.Dispose();
        }
    }

    /// <summary>An HTTP proxy that supports CONNECT tunnels and records their targets.</summary>
    private sealed class ConnectProxy : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();

        public ConnectProxy()
        {
            listener.Start();
            _ = AcceptAsync();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public ConcurrentQueue<string> Connects { get; } = new();

        private async Task AcceptAsync()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(stop.Token); }
                catch (Exception) { return; }
                _ = TunnelAsync(client);
            }
        }

        private async Task TunnelAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    var head = await ReadHeadAsync(stream);
                    var target = head.Split(' ')[1];
                    Connects.Enqueue(target);
                    var colon = target.LastIndexOf(':');
                    using var upstream = new TcpClient();
                    await upstream.ConnectAsync(target[..colon] == "localhost" ? "127.0.0.1" : target[..colon], int.Parse(target[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture));
                    await stream.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray());
                    var up = upstream.GetStream();
                    await Task.WhenAny(stream.CopyToAsync(up), up.CopyToAsync(stream));
                }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
                {
                }
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
        }
    }

    /// <summary>Reads the request line and headers (up to the empty line) byte by byte, so nothing after them is consumed.</summary>
    private static async Task<string> ReadHeadAsync(Stream stream)
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (await stream.ReadAsync(one) == 1)
        {
            bytes.Add(one[0]);
            if (bytes.Count >= 4 && bytes[^4] == '\r' && bytes[^3] == '\n' && bytes[^2] == '\r' && bytes[^1] == '\n') break;
        }
        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
    }
}
