// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;

namespace ContextIndex.Infrastructure.Cloud;

public interface ICloudOverviewReader
{
    Task<CloudOverview> GetAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken);
}

/// <summary>The state of one free plugin's free licence (<see cref="CloudService.GetFreeLicenseStatusAsync"/>; the same data as the overview and the store).</summary>
public interface ICloudFreeLicenseReader
{
    Task<CloudFreeLicenseStatus> GetFreeLicenseStatusAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken);
}

/// <summary>
/// The free-licence declaration of this installation (<see cref="CloudService.GetFreeLicenseDeclarationAsync"/>,
/// <see cref="CloudService.SetFreeLicenseDeclarationAsync"/>) and the free-plugin licence request that follows it (the dialogs that ask for it).
/// </summary>
public interface ICloudFreeLicenseDeclarations
{
    Task<CloudFreeLicenseDeclaration> GetFreeLicenseDeclarationAsync(AccessScope scope, CancellationToken cancellationToken);
    Task<CloudFreeLicenseDeclaration> SetFreeLicenseDeclarationAsync(AccessScope scope, CloudFreeLicenseDeclarationRequest request, CancellationToken cancellationToken);
    Task<CloudLicenseResult> RequestFreePluginLicenseAsync(AccessScope scope, string pluginId, CloudFreeLicenseDeclarationRequest? declaration, CancellationToken cancellationToken);
}

/// <summary>The licence terms the cloud has published now (<see cref="CloudService.FindTermsAsync"/>); null when there are none or the cloud is off or unreachable.</summary>
public interface ICloudTermsReader
{
    Task<CloudTerms?> FindTermsAsync(AccessScope scope, CancellationToken cancellationToken);
}
