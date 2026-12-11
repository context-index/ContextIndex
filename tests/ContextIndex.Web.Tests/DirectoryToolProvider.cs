// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Web.Tests;

internal sealed class DirectoryToolProvider : IExtensionPointResolver, IMcpToolProvider
{
    public string Id => "calculator";
    public string DisplayName => "Calculator";
    public IReadOnlyList<McpToolDefinition> Tools => [new("calculator_total", "Total", """{"type":"object"}""", McpToolEffect.Read)];

    public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => null;

    public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension =>
        point == PluginExtensionPoints.McpTools && this is T provider
            ? [new("advanced-calculator/calculator", "advanced-calculator", "Advanced calculator", "1.0", provider)]
            : [];

    public void ReportFallback(string point, string key, string reason) => throw new InvalidOperationException(reason);

    public Task<McpToolOutcome> InvokeAsync(McpToolCall call, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Listing tools must never call them.");
}
