// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// The meters of the client agent (feature usage of the anonymous usage statistics, names of <c>feature-usage-keys.json</c> in the category
/// <c>feature</c>). Counts only: never a user, a device, a folder or a path.
/// </summary>
public static class ClientAgentUsage
{
    /// <summary>An administrator switched the client agent on.</summary>
    public const string PolicyEnabled = "agent.policy.enabled";
    /// <summary>An administrator switched the client agent off.</summary>
    public const string PolicyDisabled = "agent.policy.disabled";

    public static readonly IReadOnlyList<string> All = [PolicyEnabled, PolicyDisabled];
}
