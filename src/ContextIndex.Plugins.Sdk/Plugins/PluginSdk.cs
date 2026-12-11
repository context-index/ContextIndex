// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Reflection;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Version information of the plugin SDK and the plugin API it implements. The <see cref="ApiVersion"/> is the compatibility
/// contract: a host loads plugins whose manifest declares the same plugin API major version. It only changes when a contract
/// changes incompatibly; additions keep the version (see docs/PLUGINS.md).
/// </summary>
public static class PluginSdk
{
    /// <summary>Major version of the plugin API (contracts in <c>ContextIndex.Core.Plugins</c> and the analysis model).</summary>
    public const int ApiVersion = 1;

    /// <summary>
    /// Additive revision of the plugin API within <see cref="ApiVersion"/>: <c>1.0</c> (analyzers, connectors, embedding providers, host
    /// services), <c>1.1</c> (the <c>model-placement</c> capability), <c>1.2</c> (the <c>embedding-placement</c> capability), <c>1.3</c>
    /// (license format 2: the license bundle handed to plugins with seats and the account confirmation, and the license states
    /// <c>seat-not-activated</c>, <c>email-mismatch</c> and <c>signature-invalid</c>; the <c>indexing-engine</c> capability; the generic extension points of <see cref="PluginApiRevisions"/> share this revision). A
    /// manifest declares the revision it needs (<c>pluginApiMinorVersion</c>); a host refuses plugins that need a newer revision than it
    /// offers. Plugins built for an older revision keep loading.
    /// </summary>
    public const int ApiMinorVersion = PluginApiRevisions.Current;

    /// <summary>"1.3".</summary>
    public static string ApiVersionText => $"{ApiVersion}.{ApiMinorVersion}";

    /// <summary>Version of the plugin manifest format (<c>contextindex-plugin.json</c>, property <c>schemaVersion</c>).</summary>
    public const int ManifestSchemaVersion = 1;

    /// <summary>File name of the plugin manifest inside a plugin package folder.</summary>
    public const string ManifestFileName = "contextindex-plugin.json";

    /// <summary>The SDK package version (SemVer, the ContextIndex release it was built with).</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var informational = typeof(PluginSdk).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? informational : informational[..plus];
    }
}
