// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// Requests the free-plugin licence of a free plugin right after an administrator installed it (owner decision 2026-12-03: no extra click).
/// Implemented by the ContextIndex Cloud client; without it (release switch off) nothing is requested.
/// </summary>
public interface IFreePluginLicenseRequester
{
    /// <summary>
    /// Requests the licence as <paramref name="scope"/> (audited by the cloud client); never throws for a refusal or a missing connection: the
    /// outcome (<c>issued</c>, <c>held</c>, <c>failed</c>, <c>off</c>, or <c>statement-required</c>: no free-licence declaration, nothing requested) is
    /// returned and a failure is retried by the maintenance pass.
    /// </summary>
    Task<string> RequestAfterInstallAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken);
}
