// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;

namespace ContextIndex.Infrastructure.Cloud;

public interface ICloudOverviewReader
{
    Task<CloudOverview> GetAsync(AccessScope scope, bool refresh, CancellationToken cancellationToken);
}
