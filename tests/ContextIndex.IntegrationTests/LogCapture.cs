// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Captures every log entry of a host (all categories and levels, including scopes and exception text) so tests can
/// assert that secrets never reach the application log.
/// </summary>
public sealed class LogCapture : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<string> entries = new();
    private IExternalScopeProvider? scopes;

    public IReadOnlyCollection<string> Entries => entries.ToArray();

    /// <summary>All captured text in one string (messages, structured values, scopes, exceptions).</summary>
    public string AllText => string.Join("\n", entries);

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class Logger(LogCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => owner.scopes?.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = new System.Text.StringBuilder().Append(logLevel).Append(' ').Append(category).Append(": ").Append(formatter(state, exception));
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
                foreach (var (key, value) in values) text.Append(" [").Append(key).Append('=').Append(value).Append(']');
            owner.scopes?.ForEachScope((scope, sb) => sb.Append(" scope: ").Append(scope), text);
            if (exception is not null) text.Append(' ').Append(exception);
            owner.entries.Enqueue(text.ToString());
        }
    }
}
