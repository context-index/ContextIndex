// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics.Tracing;
using System.Globalization;

namespace ContextIndex.Web.Observability;

/// <summary>
/// Listens to the OTLP exporter's event source and keeps the outcome of the latest exports (time of the last success, the last
/// error). The exporter reports failures only there; the messages name the endpoint and the error, never headers.
/// </summary>
public sealed class OtlpExportHealth : EventListener
{
    public const string ExporterEventSource = "OpenTelemetry-Exporter-OpenTelemetryProtocol";
    private readonly Lock gate = new();
    private readonly List<(DateTimeOffset At, string Message)> errors = [];

    public DateTimeOffset? LastSuccessAt { get; private set; }
    public DateTimeOffset? LastErrorAt { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Errors reported at or after <paramref name="since"/> (newest last).</summary>
    public IReadOnlyList<string> ErrorsSince(DateTimeOffset since)
    {
        lock (gate) return errors.Where(e => e.At >= since).Select(e => e.Message).ToList();
    }

    public void Reset()
    {
        lock (gate)
        {
            errors.Clear();
            LastError = null;
            LastErrorAt = null;
            LastSuccessAt = null;
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == ExporterEventSource) EnableEvents(eventSource, EventLevel.Informational);
        base.OnEventSourceCreated(eventSource);
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventSource.Name != ExporterEventSource || eventData.Message is null) return;
        var now = DateTimeOffset.UtcNow;
        string text;
        try
        {
            text = eventData.Payload is { Count: > 0 } payload
                ? string.Format(CultureInfo.InvariantCulture, eventData.Message, payload.ToArray())
                : eventData.Message;
        }
        catch (FormatException)
        {
            text = eventData.Message;
        }
        if (eventData.Message.StartsWith("Export succeeded", StringComparison.Ordinal))
        {
            LastSuccessAt = now;
            return;
        }
        if (eventData.Level is not (EventLevel.Error or EventLevel.Warning or EventLevel.Critical)) return;
        text = Shorten(text);
        lock (gate)
        {
            errors.Add((now, text));
            if (errors.Count > 50) errors.RemoveRange(0, errors.Count - 50);
            LastError = text;
            LastErrorAt = now;
        }
    }

    /// <summary>The first lines of a message (exception messages, no stack traces).</summary>
    internal static string Shorten(string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.TrimStart().StartsWith("at ", StringComparison.Ordinal)).Take(4);
        var result = string.Join(" ", lines).Trim();
        return result.Length <= 600 ? result : result[..600] + "…";
    }
}
