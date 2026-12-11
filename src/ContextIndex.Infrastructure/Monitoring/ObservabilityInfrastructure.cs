// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Observability;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.Infrastructure.Monitoring;

/// <summary>Encrypts the OTLP headers with the installation's Data Protection key ring (same in every host).</summary>
public sealed class ObservabilitySecretProtector(DataPaths paths, ContextIndexOptions options) : IObservabilitySecretProtector
{
    private const string Purpose = "ContextIndex.Observability.Secrets.v1";
    private readonly Lazy<IDataProtector> protector = new(() =>
        DatabaseBootstrap.CreateProtectionProvider(paths, options.DataProtection).CreateProtector(Purpose));

    public string Protect(string value) => protector.Value.Protect(value);

    public string? Unprotect(string protectedValue)
    {
        try { return protector.Value.Unprotect(protectedValue); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}

/// <summary>Reads the observability configuration: <c>ContextIndex:Observability</c> and the standard OpenTelemetry variables.</summary>
public static class ObservabilityConfigurationReader
{
    public const string SectionName = "ContextIndex:Observability";

    public static ObservabilityConfiguration Read(IConfiguration configuration, DataPaths paths)
    {
        var section = configuration.GetSection(SectionName);
        ObservabilitySettings? configured = null;
        if (section.Exists())
        {
            configured = section.Get<ObservabilitySettings>() ?? new ObservabilitySettings();
            configured.Metrics = new Dictionary<string, bool>(configured.Metrics ?? [], StringComparer.Ordinal);
            configured.HeaderNames = [];
            configured.LocalLogs ??= new LocalLogSettings();
            configured.Validate();
        }
        return new ObservabilityConfiguration
        {
            Configured = configured,
            OtlpEndpoint = Value(configuration, "OTEL_EXPORTER_OTLP_ENDPOINT"),
            OtlpProtocol = Value(configuration, "OTEL_EXPORTER_OTLP_PROTOCOL"),
            OtlpHeaders = Value(configuration, "OTEL_EXPORTER_OTLP_HEADERS"),
            OtlpMetricExportIntervalMs = int.TryParse(Value(configuration, "OTEL_METRIC_EXPORT_INTERVAL"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) && ms > 0 ? ms : null,
            ServiceName = Value(configuration, "OTEL_SERVICE_NAME") ?? "contextindex",
            ResourceAttributes = Value(configuration, "OTEL_RESOURCE_ATTRIBUTES"),
            DefaultLogDirectory = Path.Combine(paths.DataDirectory, "logs"),
        };
    }

    private static string? Value(IConfiguration configuration, string key) => configuration[key] is { Length: > 0 } value ? value.Trim() : null;
}
