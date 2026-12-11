// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Data.Common;
using System.Net.Http;
using System.Net.Sockets;

namespace ContextIndex.Cli;

/// <summary>
/// Errors of the servers the CLI talks to - the PostgreSQL database and the download hosts of embedding models: one <c>error: </c>
/// line that says what could not be reached and what to check, never an unhandled exception with a stack trace.
/// </summary>
public static class CliErrors
{
    /// <summary>Exit code of a server that could not be reached or did not answer in time (retrying later may help).</summary>
    public const int UnreachableExitCode = 3;

    /// <summary>Exit code of a command that could not run (the same as every other <c>error: </c> line).</summary>
    public const int FailedExitCode = 2;

    /// <summary>The message and exit code for a database or network error anywhere in the exception chain; null for other exceptions.</summary>
    public static (string Message, int ExitCode)? Describe(Exception exception)
    {
        var chain = Chain(exception).ToList();
        var socket = chain.OfType<SocketException>().FirstOrDefault();
        var timedOut = chain.Any(e => e is TimeoutException) || (exception is TaskCanceledException && socket is null);
        var database = chain.OfType<DbException>().FirstOrDefault();
        if (database is not null)
        {
            if (socket is not null || timedOut || database.IsTransient)
                return ($"Cannot reach the database server: {Reason(database, socket, timedOut)}. Check that the server is running and reachable and the " +
                        "connection settings (ContextIndex__Database__ConnectionString, or database.json in the data directory), then try again.",
                    UnreachableExitCode);
            return ("Database error: " + OneLine(database.Message), FailedExitCode);
        }
        var http = chain.OfType<HttpRequestException>().FirstOrDefault();
        if (http is { StatusCode: { } status })
            return ($"The download server answered {(int)status} ({status}): {OneLine(http.Message)}", FailedExitCode);
        if (http is not null || socket is not null)
            return ($"Network error: {Reason(http, socket, timedOut)}. Check the network connection and the proxy settings (HTTPS_PROXY), then try again.",
                UnreachableExitCode);
        if (timedOut)
            return ("The operation timed out: " + OneLine((chain.FirstOrDefault(e => e is TimeoutException) ?? exception).Message) + " Try again later.",
                UnreachableExitCode);
        return null;
    }

    private static string Reason(Exception? outer, SocketException? socket, bool timedOut)
    {
        var text = outer is null ? socket?.Message ?? "" : OneLine(outer.Message).TrimEnd('.');
        if (socket is not null && outer is not null && !text.Contains(socket.Message, StringComparison.Ordinal)) text += $" ({OneLine(socket.Message).TrimEnd('.')})";
        if (timedOut && !text.Contains("time", StringComparison.OrdinalIgnoreCase)) text += " (timed out)";
        return text;
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Chain)) yield return inner;
        }
    }

    private static string OneLine(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>The identity of the command-line tool: the local administrator named after the operating-system user (audited as cli:&lt;user&gt;).</summary>
public static class CliIdentity
{
    public static string ActorName => Core.Auditing.AuditActor.Cli(Environment.UserName).Actor;

    public static Core.Security.AccessScope Administrator => Core.Security.AccessScope.LocalAdministrator("cli") with { DisplayName = ActorName };
}
