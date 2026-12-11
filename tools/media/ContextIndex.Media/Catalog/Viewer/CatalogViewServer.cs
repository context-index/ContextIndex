// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ContextIndex.Media.Catalog.Viewer;

/// <summary>
/// A minimal read-only HTTP server for the catalog viewer, bound to the loopback address only (never another interface): <c>GET /</c>
/// (the page), <c>GET /data/&lt;part&gt;.json</c> (a part of the data) and <c>GET /media/&lt;path&gt;</c> (a screenshot image, from a
/// checkout of the screenshot branch or the branch itself). Nothing else; every other method is refused. A plain socket server instead
/// of HttpListener: it needs no URL reservation on Windows and no ASP.NET dependency.
/// </summary>
public sealed class CatalogViewServer : IDisposable
{
    public const string ImagePrefix = "/media/";

    private readonly Func<CatalogViewData> data;
    private readonly Func<string, byte[]?>? images;
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly Lock pageLock = new();
    private (CatalogViewData? Data, byte[] Page) page = (null, []);
    private Task? loop;

    /// <param name="data">The data to serve; called for every page request, so it can reload a database that changed.</param>
    /// <param name="images">Reads an image by its registry path (<c>img/docs/…webp</c>); null when no images are available.</param>
    public CatalogViewServer(Func<CatalogViewData> data, Func<string, byte[]?>? images, int port)
    {
        this.data = data;
        this.images = images;
        listener = new TcpListener(IPAddress.Loopback, port);
    }

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");

    public void Start()
    {
        listener.Start();
        loop = Task.Run(AcceptAsync);
    }

    public Task Completion => loop ?? Task.CompletedTask;

    private async Task AcceptAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            client.ReceiveTimeout = 10_000;
            var stream = client.GetStream();
            var (method, target, host, gzip) = await ReadRequestAsync(stream);
            if (method is null || target is null) return;
            // Another site's page that resolves its own name to 127.0.0.1 (DNS rebinding) sends its own host name: refused.
            var response = IsLoopbackHost(host) ? Respond(method, target) : Text(403, "Forbidden", "the viewer answers requests for 127.0.0.1 and localhost only");
            await WriteAsync(stream, response, gzip && !response.ContentType.StartsWith("image/", StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The browser closed the connection.
        }
    }

    /// <summary>The response to one request (separate from the socket for the tests).</summary>
    public Response Respond(string method, string target)
    {
        if (method != "GET") return Text(405, "Method Not Allowed", "only GET");
        var path = Uri.UnescapeDataString(target.Split('?', 2)[0]);
        if (path is "/" or "/index.html")
            return new Response(200, "OK", "text/html; charset=utf-8", Page());
        if (path.StartsWith("/data/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.Ordinal))
        {
            var name = path["/data/".Length..^".json".Length];
            var current = data();
            return CatalogViewData.PartNames.Contains(name) && current.Parts.ContainsKey(name)
                ? new Response(200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(current.PartJson(name)))
                : Text(404, "Not Found", "no such part");
        }
        if (path.StartsWith(ImagePrefix, StringComparison.Ordinal) && images is not null)
        {
            var file = path[ImagePrefix.Length..];
            // Only images of the registry's layout, no way out of the image folder.
            if (!file.StartsWith("img/", StringComparison.Ordinal) || file.Contains("..", StringComparison.Ordinal) || file.Contains('\\', StringComparison.Ordinal)
                || Path.GetExtension(file) is not (".webp" or ".png" or ".jpg"))
                return Text(404, "Not Found", "not an image path");
            return images(file) is { } bytes
                ? new Response(200, "OK", Path.GetExtension(file) switch { ".png" => "image/png", ".jpg" => "image/jpeg", _ => "image/webp" }, bytes, Cache: true)
                : Text(404, "Not Found", "image not found");
        }
        return Text(404, "Not Found", "not found");
    }

    /// <summary>The page of the current data (rendered once per data snapshot).</summary>
    private byte[] Page()
    {
        var current = data();
        lock (pageLock)
        {
            if (!ReferenceEquals(page.Data, current)) page = (current, Encoding.UTF8.GetBytes(CatalogViewPage.Render(current, served: true)));
            return page.Page;
        }
    }

    private static Response Text(int status, string reason, string text) => new(status, reason, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));

    /// <summary>Whether a Host header names the loopback interface (<c>127.0.0.1</c>, <c>localhost</c>, <c>[::1]</c>, with any port).</summary>
    public static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var name = host.Trim();
        if (name.StartsWith('['))
            name = name[..(name.IndexOf(']', StringComparison.Ordinal) + 1)];
        else if (name.Contains(':', StringComparison.Ordinal))
            name = name[..name.IndexOf(':', StringComparison.Ordinal)];
        return name.Equals("127.0.0.1", StringComparison.Ordinal) || name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name.Equals("[::1]", StringComparison.Ordinal);
    }

    private static async Task<(string? Method, string? Target, string? Host, bool Gzip)> ReadRequestAsync(NetworkStream stream)
    {
        // The request line and headers (a GET has no body); 16 KB at most.
        var buffer = new byte[16 * 1024];
        var length = 0;
        while (length < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(length));
            if (n == 0) break;
            length += n;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
        }
        var lines = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n");
        var request = lines[0].Split(' ');
        string? Header(string name) => lines.Skip(1).FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();
        var gzip = Header("Accept-Encoding")?.Contains("gzip", StringComparison.OrdinalIgnoreCase) == true;
        return request.Length >= 2 ? (request[0], request[1], Header("Host"), gzip) : (null, null, null, false);
    }

    private static async Task WriteAsync(NetworkStream stream, Response r, bool gzip)
    {
        var body = r.Body;
        if (gzip && body.Length > 1024)
        {
            using var compressed = new MemoryStream();
            using (var zip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) zip.Write(body);
            body = compressed.ToArray();
        }
        else gzip = false;
        var header = new StringBuilder()
            .Append("HTTP/1.1 ").Append(r.Status).Append(' ').Append(r.Reason).Append("\r\n")
            .Append("Content-Type: ").Append(r.ContentType).Append("\r\n")
            .Append(gzip ? "Content-Encoding: gzip\r\n" : "")
            .Append("Content-Length: ").Append(body.Length).Append("\r\n")
            .Append("Cache-Control: ").Append(r.Cache ? "max-age=300" : "no-store").Append("\r\n")
            .Append("X-Content-Type-Options: nosniff\r\n")
            .Append("Referrer-Policy: no-referrer\r\n")
            .Append("Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n")
            .Append("Connection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header.ToString()));
        await stream.WriteAsync(body);
        await stream.FlushAsync();
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        listener.Dispose();
        stop.Dispose();
    }

    public sealed record Response(int Status, string Reason, string ContentType, byte[] Body, bool Cache = false);
}
