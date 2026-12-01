// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Infrastructure.Logging;

namespace ContextIndex.Web.Observability;

/// <summary>
/// The logging provider of the OTLP log export. It is registered once at startup and forwards to an OpenTelemetry logger factory
/// that <see cref="TelemetryExportManager"/> builds, replaces and disposes at runtime (no restart). Without an active export every
/// call is a cheap no-op. Messages and string values are redacted (<see cref="LogRedactor"/>); categories that log full URLs are
/// never exported. The configured log levels (<c>Logging:LogLevel</c>) apply first; the minimum level of the settings on top.
/// </summary>
[ProviderAlias("OpenTelemetry")]
public sealed class OtlpLogForwarder : ILoggerProvider
{
    private volatile Target? target;
    private readonly ConcurrentDictionary<string, ForwardingLogger> loggers = new(StringComparer.Ordinal);

    public ILogger CreateLogger(string categoryName) => loggers.GetOrAdd(categoryName, name => new ForwardingLogger(this, name));

    /// <summary>Switches to <paramref name="factory"/> (null: off) and returns the previous factory (the caller disposes it, which flushes).</summary>
    public ILoggerFactory? Swap(ILoggerFactory? factory, LogLevel minimum)
    {
        var previous = target;
        target = factory is null ? null : new Target(factory, minimum);
        return previous?.Factory;
    }

    public bool Active => target is not null;

    public void Dispose() => Swap(null, LogLevel.None)?.Dispose();

    private sealed record Target(ILoggerFactory Factory, LogLevel Minimum)
    {
        private readonly ConcurrentDictionary<string, ILogger> inner = new(StringComparer.Ordinal);
        public ILogger For(string category) => inner.GetOrAdd(category, Factory.CreateLogger);
    }

    private sealed class ForwardingLogger(OtlpLogForwarder owner, string category) : ILogger
    {
        private readonly bool excluded = LogRedactor.IsExcluded(category) || category.StartsWith("ContextIndex.Web.Observability", StringComparison.Ordinal);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => !excluded && owner.target is { } t && logLevel != LogLevel.None && logLevel >= t.Minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (excluded || owner.target is not { } t || logLevel == LogLevel.None || logLevel < t.Minimum) return;
            string message;
            try { message = LogRedactor.Redact(formatter(state, exception)); }
            catch (Exception) { return; }
            var attributes = new List<KeyValuePair<string, object?>>();
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
            {
                foreach (var (key, value) in values)
                {
                    if (key == "{OriginalFormat}") { attributes.Add(new(key, value)); continue; }
                    attributes.Add(new(key, value switch
                    {
                        null => null,
                        string s => LogRedactor.RedactValue(key, s),
                        bool or int or long or double or float or decimal or short or byte or Guid or DateTime or DateTimeOffset or TimeSpan => value,
                        _ => LogRedactor.RedactValue(key, value.ToString()),
                    }));
                }
            }
            t.For(category).Log(logLevel, eventId, new RedactedState(message, attributes), exception is null ? null : new RedactedException(exception),
                static (s, _) => s.Message);
        }
    }

    /// <summary>The redacted message with its structured values (attributes of the exported record).</summary>
    private sealed class RedactedState(string message, IReadOnlyList<KeyValuePair<string, object?>> values) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        public string Message { get; } = message;
        public KeyValuePair<string, object?> this[int index] => values[index];
        public int Count => values.Count;
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => values.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        public override string ToString() => Message;
    }

    /// <summary>An exception whose message and stack trace are redacted (the exporter writes exception.message and exception.stacktrace).</summary>
    internal sealed class RedactedException(Exception original)
        : Exception((original.GetType().FullName ?? original.GetType().Name) + ": " + LogRedactor.Redact(original.Message))
    {
        public override string? StackTrace { get; } = LogRedactor.Redact(original.ToString());
        public override string ToString() => StackTrace ?? Message;
    }
}
