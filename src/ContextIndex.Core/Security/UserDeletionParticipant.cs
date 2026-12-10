// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Security;

/// <summary>
/// A module that holds credentials or data of users and must act when a user is deleted (the client agent revokes the user's devices). Called
/// by the user service before the account is removed, with the administrator who deletes it.
/// </summary>
public interface IUserDeletionParticipant
{
    /// <summary>Revokes or releases what the module holds for <paramref name="userId"/>; returns a short summary for the audit entry, or null.</summary>
    Task<string?> UserDeletingAsync(string userId, AccessScope deletedBy, CancellationToken cancellationToken);
}
