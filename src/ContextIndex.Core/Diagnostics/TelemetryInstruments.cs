// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ContextIndex.Core.Diagnostics;

/// <summary>An instrument of a meter the OpenTelemetry export subscribes, as the process registered it.</summary>
/// <param name="Meter">The meter name (<c>ContextIndex</c> or a framework meter of <see cref="TelemetryCatalog.FrameworkMeters"/>).</param>
/// <param name="Name">The instrument name (the metric name in the backend).</param>
/// <param name="Type">counter, up-down-counter, histogram, gauge, observable-counter, observable-up-down-counter or observable-gauge.</param>
/// <param name="Unit">The UCUM unit (<c>s</c>, <c>By</c>, <c>{request}</c>, …) or null.</param>
/// <param name="Description">The instrument's own description (English, from the code), or null.</param>
/// <param name="Set">The metric set of <see cref="TelemetryCatalog"/> it belongs to.</param>
public sealed record TelemetryInstrument(string Meter, string Name, string Type, string? Unit, string? Description, string Set);

/// <summary>
/// The live meter registry: the instruments of every meter the export subscribes (the <c>ContextIndex</c> meter and the framework meters of
/// <see cref="TelemetryCatalog.FrameworkMeters"/>), read with a <see cref="MeterListener"/> the way the OpenTelemetry SDK sees them. A listener
/// that never enables measurements costs nothing and changes nothing (instruments stay disabled). Instruments held in static fields are created
/// by their type initializer, so the first snapshot runs the type initializers of the ContextIndex types that declare one: an instrument that
/// is defined in the code appears even before its first measurement, and a new meter appears without a list to maintain.
/// </summary>
public static class TelemetryInstruments
{
    private static readonly HashSet<string> Scanned = new(StringComparer.Ordinal);

    /// <summary>The meters whose instruments the export can send.</summary>
    public static IReadOnlySet<string> ExportedMeters { get; } =
        new HashSet<string>(TelemetryCatalog.FrameworkMeters.Keys.Append(ContextIndexTelemetry.MeterName), StringComparer.Ordinal);

    /// <summary>The registered instruments of the exported meters, ordered by meter and name; one entry per meter and name.</summary>
    public static IReadOnlyList<TelemetryInstrument> Snapshot()
    {
        RegisterDefinedInstruments();
        var found = new Dictionary<(string Meter, string Name), TelemetryInstrument>();
        using (var listener = new MeterListener())
        {
            // Start() publishes every instrument that exists now; measurements are never enabled.
            listener.InstrumentPublished = (instrument, _) =>
            {
                var meter = instrument.Meter.Name;
                if (!ExportedMeters.Contains(meter)) return;
                lock (found)
                    found.TryAdd((meter, instrument.Name), new TelemetryInstrument(meter, instrument.Name, TypeOf(instrument),
                        string.IsNullOrWhiteSpace(instrument.Unit) ? null : instrument.Unit,
                        string.IsNullOrWhiteSpace(instrument.Description) ? null : instrument.Description, TelemetryCatalog.SetOf(meter, instrument.Name)));
            };
            listener.Start();
        }
        lock (found)
            return found.Values.OrderBy(i => i.Meter == ContextIndexTelemetry.MeterName ? 0 : 1).ThenBy(i => i.Meter, StringComparer.Ordinal)
                .ThenBy(i => i.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>The OpenTelemetry instrument kind of <paramref name="instrument"/>.</summary>
    public static string TypeOf(Instrument instrument)
    {
        var type = instrument.GetType();
        while (type is not null && !(type.IsGenericType && type.Namespace == typeof(Counter<>).Namespace)) type = type.BaseType;
        return type?.GetGenericTypeDefinition() switch
        {
            { } t when t == typeof(Counter<>) => "counter",
            { } t when t == typeof(UpDownCounter<>) => "up-down-counter",
            { } t when t == typeof(Histogram<>) => "histogram",
            { } t when t == typeof(Gauge<>) => "gauge",
            { } t when t == typeof(ObservableCounter<>) => "observable-counter",
            { } t when t == typeof(ObservableUpDownCounter<>) => "observable-up-down-counter",
            { } t when t == typeof(ObservableGauge<>) => "observable-gauge",
            _ => "other",
        };
    }

    /// <summary>The instrument kinds <see cref="TypeOf"/> returns (resource keys <c>ObsInstrument_&lt;kind&gt;</c>).</summary>
    public static readonly IReadOnlyList<string> Types =
        ["counter", "up-down-counter", "histogram", "gauge", "observable-counter", "observable-up-down-counter", "observable-gauge", "other"];

    /// <summary>
    /// Runs the type initializers of the loaded ContextIndex types that keep an instrument in a static field (so they are registered without
    /// waiting for their first use) and creates the product gauges. Each assembly is scanned once (assemblies loaded later on the next call).
    /// </summary>
    private static void RegisterDefinedInstruments()
    {
        ProductMetrics.EnsureGauges();
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var name = assembly.GetName().Name ?? "";
            if (assembly.IsDynamic || !name.StartsWith("ContextIndex", StringComparison.Ordinal) || name.EndsWith("Tests", StringComparison.Ordinal)) continue;
            lock (Scanned)
                if (!Scanned.Add(assembly.FullName ?? name)) continue;
            Type?[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            foreach (var type in types)
            {
                if (type is null || type.ContainsGenericParameters) continue;
                try
                {
                    var fields = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (fields.Any(f => typeof(Instrument).IsAssignableFrom(f.FieldType)))
                        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                }
                catch (Exception ex) when (ex is TypeInitializationException or TypeLoadException or FileNotFoundException or BadImageFormatException) { }
            }
        }
    }
}
