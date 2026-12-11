// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Security;

/// <summary>
/// A module that reacts when an administrator disables or enables a user (offboarding: the client agent suspends the user's personal area
/// while the user is disabled). Called after the change is saved; the returned summary goes into the audit entry of the change.
/// </summary>
public interface IUserStatusParticipant
{
    /// <summary>The user was enabled (<paramref name="enabled"/> true) or disabled; returns a short summary for the audit entry, or null.</summary>
    Task<string?> UserEnabledChangedAsync(string userId, bool enabled, AccessScope changedBy, CancellationToken cancellationToken);
}

/// <summary>
/// A module that records what a browser sign-in tells about a user: the identity-provider groups of the session (the client agent evaluates a
/// policy that allows groups against them, because requests of a device carry no sign-in claims). Called after a successful external sign-in.
/// </summary>
public interface IUserSignInParticipant
{
    Task UserSignedInAsync(string userId, IReadOnlyCollection<string> groups, CancellationToken cancellationToken);
}
