// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A local mail server for the documentation screenshots, in the role of MailDev: a minimal SMTP server on a loopback port (plain
/// connection, ESMTP with AUTH PLAIN/LOGIN) that keeps the messages it receives in memory, so e-mail can be set up and tested, password
/// links and codes can be sent, and a received notification can be shown as the recipient sees it (<see cref="HtmlOf"/>). Nothing leaves
/// the machine. (The same server as the integration tests' FakeSmtpServer.)
/// </summary>
public sealed class LocalMailbox : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private int temporaryFailures;

    public sealed record Received(string From, IReadOnlyList<string> To, string Data, string? User, string? Password);

    public LocalMailbox()
    {
        listener.Start();
        loop = Task.Run(AcceptAsync);
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public ConcurrentQueue<Received> Messages { get; } = new();
    public bool RejectRecipients { get; set; }
    /// <summary>Answers MAIL with "530 Authentication required" until the client authenticated.</summary>
    public bool RequireAuthentication { get; set; }
    public int TemporaryFailures { get => temporaryFailures; set => temporaryFailures = value; }

    private async Task AcceptAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop.Token); }
            catch (Exception) { return; }
            _ = Task.Run(() => SessionAsync(client));
        }
    }

    private async Task SessionAsync(TcpClient client)
    {
        using var _ = client;
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 fake.test ESMTP");
        string? from = null, user = null, password = null;
        var to = new List<string>();
        try
        {
            while (await reader.ReadLineAsync(stop.Token) is { } line)
            {
                var command = line.Length >= 4 ? line[..4].ToUpperInvariant() : line.ToUpperInvariant();
                switch (command)
                {
                    case "EHLO":
                        await writer.WriteLineAsync("250-fake.test");
                        await writer.WriteLineAsync("250-AUTH PLAIN LOGIN");
                        await writer.WriteLineAsync("250-8BITMIME");
                        await writer.WriteLineAsync("250 SMTPUTF8");
                        break;
                    case "HELO":
                        await writer.WriteLineAsync("250 fake.test");
                        break;
                    case "AUTH":
                        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (parts[1].Equals("PLAIN", StringComparison.OrdinalIgnoreCase))
                        {
                            var payload = parts.Length > 2 ? parts[2] : await PromptAsync(writer, reader, "");
                            var fields = Encoding.UTF8.GetString(Convert.FromBase64String(payload)).Split('\0');
                            (user, password) = (fields[1], fields[2]);
                        }
                        else
                        {
                            user = Encoding.UTF8.GetString(Convert.FromBase64String(await PromptAsync(writer, reader, "VXNlcm5hbWU6")));
                            password = Encoding.UTF8.GetString(Convert.FromBase64String(await PromptAsync(writer, reader, "UGFzc3dvcmQ6")));
                        }
                        await writer.WriteLineAsync("235 2.7.0 Authentication successful");
                        break;
                    case "MAIL":
                        if (RequireAuthentication && user is null)
                        {
                            await writer.WriteLineAsync("530 5.7.0 Authentication required");
                            break;
                        }
                        from = line[(line.IndexOf(':') + 1)..].Trim();
                        to.Clear();
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "RCPT":
                        if (RejectRecipients) await writer.WriteLineAsync("550 5.1.1 Mailbox unavailable");
                        else
                        {
                            to.Add(line[(line.IndexOf(':') + 1)..].Trim());
                            await writer.WriteLineAsync("250 OK");
                        }
                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(stop.Token) is { } dataLine && dataLine != ".") data.Append(dataLine).Append("\r\n");
                        if (Interlocked.Decrement(ref temporaryFailures) >= 0) await writer.WriteLineAsync("451 4.3.0 Try again later");
                        else
                        {
                            Messages.Enqueue(new Received(from ?? "", to.ToList(), data.ToString(), user, password));
                            await writer.WriteLineAsync("250 OK queued");
                        }
                        break;
                    case "RSET":
                    case "NOOP":
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 Bye");
                        return;
                    default:
                        await writer.WriteLineAsync("502 Command not implemented");
                        break;
                }
            }
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
    }

    private async Task<string> PromptAsync(StreamWriter writer, StreamReader reader, string challenge)
    {
        await writer.WriteLineAsync("334 " + challenge);
        return await reader.ReadLineAsync(stop.Token) ?? "";
    }

    /// <summary>The HTML body of a received message (its text body as preformatted HTML when it has none).</summary>
    public static string HtmlOf(Received message)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(message.Data));
        var mime = MimeMessage.Load(stream);
        return mime.HtmlBody ?? "<pre>" + System.Net.WebUtility.HtmlEncode(mime.TextBody ?? "") + "</pre>";
    }

    /// <summary>The subject of a received message.</summary>
    public static string SubjectOf(Received message)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(message.Data));
        return MimeMessage.Load(stream).Subject ?? "";
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        try { await loop; }
        catch (Exception) { }
        stop.Dispose();
    }
}
