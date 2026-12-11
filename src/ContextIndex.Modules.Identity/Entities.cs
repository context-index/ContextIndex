// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
    /// <summary>External identity provider scheme (null for local accounts).</summary>
    public string? ExternalProvider { get; set; }
    public string? ExternalSubject { get; set; }
    /// <summary>
    /// The user has to save a new set of recovery codes before using the application (new users, codes regenerated or credentials reset
    /// by an administrator, local accounts that existed before recovery codes). Only for local accounts.
    /// </summary>
    public bool RecoveryCodesRequired { get; set; }
    /// <summary>
    /// Devices remembered for the second sign-in step before this time are no longer trusted (set when the user forgets their remembered
    /// devices or removes a second factor, and when an administrator resets the sign-in methods). Null: every remembered device within the
    /// administrator's period is trusted.
    /// </summary>
    public DateTimeOffset? RememberedDevicesValidFrom { get; set; }
}

/// <summary>
/// A sign-in method of a local account other than its password and its passkeys (passkeys are Identity's <c>AspNetUserPasskeys</c>): an
/// authenticator app (<see cref="SignInMethodKinds.Totp"/>, the key encrypted with Data Protection), e-mail codes or SMS codes (the verified
/// address or phone number in <see cref="Target"/>).
/// </summary>
public sealed class UserSignInMethod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    /// <summary><see cref="SignInMethodKinds.Totp"/>, <see cref="SignInMethodKinds.Email"/> or <see cref="SignInMethodKinds.Sms"/>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Name the user gave the method ("Phone", "Work laptop"), at most 64 characters.</summary>
    public string Name { get; set; } = "";
    /// <summary>The authenticator key, encrypted with the installation's Data Protection key ring (TOTP only).</summary>
    public string? ProtectedSecret { get; set; }
    /// <summary>The verified e-mail address or phone number (E.164) the codes are sent to.</summary>
    public string? Target { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
    /// <summary>The last accepted TOTP time step: a code is accepted once (no replay within its validity).</summary>
    public long LastTimeStep { get; set; }
}

/// <summary>
/// One-time recovery code of a local account (resets a forgotten password offline). Only a password hash of the code is stored; the
/// codes of one set share <see cref="BatchId"/>.
/// </summary>
public sealed class RecoveryCode
{
    public long Id { get; set; }
    public string UserId { get; set; } = "";
    public string Hash { get; set; } = "";
    public string BatchId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UsedAt { get; set; }
}

public enum PrincipalType { User = 0, Role = 1, Group = 2 }

/// <summary>Grants access to one project (or "*" for all projects) to a user, role or external group.</summary>
public sealed class ProjectPermission
{
    public const string AllProjects = "*";
    public long Id { get; set; }
    public string ProjectId { get; set; } = AllProjects;
    public PrincipalType PrincipalType { get; set; }
    public string PrincipalId { get; set; } = "";
    public AccessLevel Level { get; set; } = AccessLevel.Read;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
}

/// <summary>
/// Hashed, revocable API key for developer tools and MCP clients. Keys are retrieval-only and can never perform
/// administration, regardless of the owner's role.
/// </summary>
public sealed class ApiKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Non-secret identifier shown in the UI ("cix_ab12cd34").</summary>
    public string Prefix { get; set; } = "";
    /// <summary>SHA-256 of the full key (keys have 256 bits of entropy, so a fast hash is appropriate).</summary>
    public string Hash { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    /// <summary>Restricts the key to these projects (intersected with the owner's access). Empty = owner's projects.</summary>
    public List<string> ProjectIds { get; set; } = [];
    /// <summary>
    /// Scopes beyond reading (<see cref="ContextIndex.Core.Security.ApiKeyScopes"/>: "write", "admin"). Empty = read-only, as every key
    /// created before scopes existed.
    /// </summary>
    public List<string> Scopes { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? CreatedBy { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && (ExpiresAt is null || ExpiresAt > now);
}

/// <summary>Persistence surface owned by the Identity module.</summary>
public interface IIdentityDb
{
    DbSet<ApplicationUser> Users { get; }
    DbSet<IdentityRole> Roles { get; }
    DbSet<IdentityUserRole<string>> UserRoles { get; }
    DbSet<ProjectPermission> ProjectPermissions { get; }
    DbSet<ApiKey> ApiKeys { get; }
    DbSet<RecoveryCode> RecoveryCodes { get; }
    DbSet<UserSignInMethod> SignInMethods { get; }
    DbSet<IdentityUserPasskey<string>> UserPasskeys { get; }
    DbSet<ContextIndex.Core.Settings.SettingEntry> Settings { get; }
    DbSet<AuditEvent> AuditEvents { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
