// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Identity;

public sealed record UserSummary(string Id, string UserName, string DisplayName, string? Email, bool IsEnabled, bool IsLockedOut,
    IReadOnlyList<string> Roles, string? ExternalProvider, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt,
    bool RecoveryCodesRequired = false, int RecoveryCodesLeft = 0);

/// <summary>
/// A project grant as administrators see it. <see cref="Level"/> is what was granted; <see cref="EffectiveLevel"/> is what it gives
/// after the role ceiling (<see cref="Roles.Ceiling(string)"/>): a Manage grant to a Reader, or to the Reader role, reads only.
/// A group's members are only known at sign-in, so a group's Manage grant reports <see cref="GrantCeiling.MemberRole"/>: it manages
/// for members whose role allows it and reads for the others.
/// </summary>
public sealed record PermissionSummary(long Id, string ProjectId, string PrincipalType, string PrincipalId, string? PrincipalName, string Level, DateTimeOffset CreatedAt,
    string EffectiveLevel, GrantCeiling Ceiling, string? CeilingRole);

/// <summary>How the role ceiling limits a grant.</summary>
public enum GrantCeiling
{
    /// <summary>The grant takes effect as granted.</summary>
    None,
    /// <summary>The role of the user (or the role the grant names) allows less than the grant: <see cref="PermissionSummary.CeilingRole"/> caps it.</summary>
    Role,
    /// <summary>A group grant above what some roles allow: each member gets at most what their own role allows.</summary>
    MemberRole,
}

/// <summary>Administrator user and permission management.</summary>
public sealed class UserService(
    IIdentityDb db,
    UserManager<ApplicationUser> users,
    IAuditLog audit,
    AccessScopeResolver resolver,
    RecoveryCodeGate gate,
    AccountThrottles throttles,
    IEnumerable<IUserDeletionParticipant>? deletionParticipants = null,
    IEnumerable<IUserStatusParticipant>? statusParticipants = null)
{
    public async Task<IReadOnlyList<UserSummary>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var all = await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(cancellationToken);
        var roleMap = await (from ur in db.UserRoles.AsNoTracking() join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id select new { ur.UserId, r.Name })
            .ToListAsync(cancellationToken);
        var codesLeft = await db.RecoveryCodes.AsNoTracking().Where(c => c.UsedAt == null).GroupBy(c => c.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.UserId, g => g.Count, cancellationToken);
        return all.Select(u => new UserSummary(u.Id, u.UserName ?? "", u.DisplayName, u.Email, u.IsEnabled, u.LockoutEnd > DateTimeOffset.UtcNow,
            roleMap.Where(r => r.UserId == u.Id).Select(r => r.Name!).OrderBy(r => r).ToList(), u.ExternalProvider, u.CreatedAt, u.LastLoginAt,
            u.ExternalProvider is null && u.RecoveryCodesRequired, codesLeft.GetValueOrDefault(u.Id))).ToList();
    }

    public async Task<UserSummary> CreateAsync(AccessScope scope, string userName, string displayName, string? email, string password, string role, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        if (!Roles.All.Contains(role)) throw ValidationException.For("role", ServiceMessages.RoleUnknown);
        var user = new ApplicationUser
        {
            UserName = userName.Trim(), DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            // New local users save their recovery codes at their first sign-in.
            RecoveryCodesRequired = true,
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) throw new ValidationException(ErrorsByField(result.Errors));
        await users.AddToRoleAsync(user, role);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.created", Target = user.UserName, Details = "role: " + role }, cancellationToken);
        return (await ListAsync(scope, cancellationToken)).First(u => u.Id == user.Id);
    }

    /// <summary>The signed-in user's own e-mail address (the profile page); null when the account has none.</summary>
    public async Task<string?> GetOwnEmailAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (scope.UserId is null || scope.ApiKeyId is not null) return null;
        var email = await db.Users.AsNoTracking().Where(u => u.Id == scope.UserId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(email) ? null : email;
    }

    /// <summary>
    /// Serializes changes that can remove an administrator, so the "at least one enabled administrator" check and the
    /// change are atomic within the process (two administrators cannot demote each other concurrently).
    /// </summary>
    private static readonly SemaphoreSlim AdministratorChangeGate = new(1, 1);

    public async Task UpdateAsync(AccessScope scope, string userId, string displayName, string? email, bool enabled, string role, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        await AdministratorChangeGate.WaitAsync(cancellationToken);
        try
        {
            await UpdateCoreAsync(scope, userId, displayName, email, enabled, role, cancellationToken);
        }
        finally
        {
            AdministratorChangeGate.Release();
        }
    }

    private async Task UpdateCoreAsync(AccessScope scope, string userId, string displayName, string? email, bool enabled, string role, CancellationToken cancellationToken)
    {
        if (!Roles.All.Contains(role)) throw ValidationException.For("role", ServiceMessages.RoleUnknown);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        var currentRoles = await users.GetRolesAsync(user);
        if (userId == scope.UserId && (!enabled || role != Roles.Administrator))
            throw ValidationException.For("user", ServiceMessages.UserCannotDemoteSelf);
        if (currentRoles.Contains(Roles.Administrator) && (role != Roles.Administrator || !enabled) && await CountAdministratorsAsync(cancellationToken) <= 1)
            throw ValidationException.For("user", ServiceMessages.UserLastEnabledAdministrator);
        var before = (user.DisplayName, user.Email, user.IsEnabled, Role: currentRoles.OrderByDescending(Roles.Ceiling).FirstOrDefault());
        user.DisplayName = displayName.Trim();
        user.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        user.IsEnabled = enabled;
        await users.UpdateAsync(user);
        await users.RemoveFromRolesAsync(user, currentRoles);
        await users.AddToRoleAsync(user, role);
        await users.UpdateSecurityStampAsync(user);
        resolver.Invalidate(userId);
        // The role caps every grant: record when this change turns the user's own Manage grants into read access.
        var cappedManageGrants = Roles.Ceiling(role) < AccessLevel.Manage
            ? await db.ProjectPermissions.CountAsync(p => p.PrincipalType == PrincipalType.User && p.PrincipalId == userId && p.Level == AccessLevel.Manage, cancellationToken)
            : 0;
        // Offboarding: modules act on a disabled (or enabled again) user, e.g. the client agent suspends the user's personal area.
        var released = new List<string>();
        if (before.IsEnabled != enabled)
            foreach (var participant in statusParticipants ?? [])
                if (await participant.UserEnabledChangedAsync(userId, enabled, scope, cancellationToken) is { Length: > 0 } summary) released.Add(summary);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.updated", Target = user.UserName,
            Details = (AuditChanges.Describe(("DisplayName", before.DisplayName, user.DisplayName), ("Email", before.Email, user.Email), ("Enabled", before.IsEnabled, enabled),
                ("Role", before.Role, role)) ?? "no changes") + (cappedManageGrants > 0 ? $"; manage grants capped at read: {cappedManageGrants}" : "")
                + (released.Count > 0 ? "; " + string.Join("; ", released) : "") }, cancellationToken);
    }

    public async Task ResetPasswordAsync(AccessScope scope, string userId, string newPassword, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded) throw new ValidationException(new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
        // A reset also ends a lockout (like `contextindex reset-password`): the administrator has just given the user a new password.
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        // New credentials: the old recovery codes stop working, the user saves a new set at the next sign-in.
        await db.RecoveryCodes.Where(c => c.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        user.RecoveryCodesRequired = user.ExternalProvider is null;
        await users.UpdateAsync(user);
        gate.Invalidate(userId);
        await users.UpdateSecurityStampAsync(user);
        resolver.Invalidate(userId);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.password-reset", Target = user.UserName,
            Details = "new recovery codes at the next sign-in" }, cancellationToken);
    }

    /// <summary>
    /// Ends a lockout after too many failed sign-ins and resets the failed count (like <c>contextindex unlock</c>), without
    /// changing the password or ending sessions. Audited as <c>user.unlocked</c>.
    /// </summary>
    public async Task UnlockAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        var wasLockedOut = user.LockoutEnd > DateTimeOffset.UtcNow;
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.unlocked", Target = user.UserName,
            Details = wasLockedOut ? null : "was not locked out" }, cancellationToken);
    }

    /// <summary>
    /// Identity errors keyed by the field they concern, so that clients can show them there: password rules ("password"),
    /// user name ("userName"), email ("email"); anything else under "user".
    /// </summary>
    internal static Dictionary<string, string[]> ErrorsByField(IEnumerable<IdentityError> errors) => errors
        .GroupBy(e => e.Code switch
        {
            _ when e.Code.StartsWith("Password", StringComparison.Ordinal) => "password",
            nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.InvalidUserName) => "userName",
            nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.InvalidEmail) => "email",
            _ => "user",
        })
        .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());

    /// <summary>
    /// Changes the caller's password. Wrong current passwords are limited per account (<see cref="AccountThrottles.CurrentPassword"/>: 5 in 15 minutes),
    /// so a taken-over session cannot be used to guess the password.
    /// </summary>
    public async Task ChangeOwnPasswordAsync(AccessScope scope, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (scope.UserId is null || scope.ApiKeyId is not null) throw new AccessDeniedException(ServiceMessages.PasswordChangeSignIn);
        var user = await users.FindByIdAsync(scope.UserId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if (!throttles.CurrentPassword.Allows(user.Id, DateTimeOffset.UtcNow))
            throw ValidationException.For("currentPassword", ServiceMessages.PasswordChangeThrottled);
        var result = await users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded && result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            throttles.CurrentPassword.RecordFailure(user.Id, DateTimeOffset.UtcNow);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.password-change-failed", Target = user.UserName, Success = false,
                Details = "wrong current password",
            }, cancellationToken);
        }
        else if (result.Succeeded) throttles.CurrentPassword.Reset(user.Id);
        // A wrong current password is reported on that field, rule violations on the new password.
        if (!result.Succeeded) throw new ValidationException(result.Errors
            .GroupBy(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch) ? "currentPassword" : "password")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.password-changed", Target = user.UserName }, cancellationToken);
    }

    public async Task DeleteAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        await AdministratorChangeGate.WaitAsync(cancellationToken);
        try
        {
            await DeleteCoreAsync(scope, userId, cancellationToken);
        }
        finally
        {
            AdministratorChangeGate.Release();
        }
    }

    private async Task DeleteCoreAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        if (userId == scope.UserId) throw ValidationException.For("user", ServiceMessages.UserCannotDeleteSelf);
        var user = await users.FindByIdAsync(userId) ?? throw new NotFoundException(ServiceMessages.UserNotFound);
        if ((await users.GetRolesAsync(user)).Contains(Roles.Administrator) && await CountAdministratorsAsync(cancellationToken) <= 1)
            throw ValidationException.For("user", ServiceMessages.UserLastAdministrator);
        var keys = await db.ApiKeys.Where(k => k.OwnerUserId == userId && k.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var key in keys) key.RevokedAt = DateTimeOffset.UtcNow;
        db.ProjectPermissions.RemoveRange(db.ProjectPermissions.Where(p => p.PrincipalType == PrincipalType.User && p.PrincipalId == userId));
        db.RecoveryCodes.RemoveRange(db.RecoveryCodes.Where(c => c.UserId == userId));
        db.SignInMethods.RemoveRange(db.SignInMethods.Where(m => m.UserId == userId));
        await db.SaveChangesAsync(cancellationToken);
        // Other modules release what they hold for the user first (the client agent revokes the user's devices).
        var released = new List<string>();
        foreach (var participant in deletionParticipants ?? [])
            if (await participant.UserDeletingAsync(userId, scope, cancellationToken) is { Length: > 0 } summary) released.Add(summary);
        await users.DeleteAsync(user);
        resolver.Invalidate(userId);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "user.deleted", Target = user.UserName,
            Details = string.Join("; ", released.Prepend($"{keys.Count} API key(s) revoked")) }, cancellationToken);
    }

    public async Task<IReadOnlyList<PermissionSummary>> ListPermissionsAsync(AccessScope scope, string? projectId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var query = db.ProjectPermissions.AsNoTracking();
        if (projectId is not null) query = query.Where(p => p.ProjectId == projectId || p.ProjectId == ProjectPermission.AllProjects);
        var list = await query.OrderBy(p => p.ProjectId).ThenBy(p => p.PrincipalType).ToListAsync(cancellationToken);
        var userNames = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Id, cancellationToken);
        var userRoles = (await (from ur in db.UserRoles.AsNoTracking() join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id select new { ur.UserId, r.Name })
                .ToListAsync(cancellationToken))
            .GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Select(r => r.Name!).ToList());
        return list.Select(p =>
        {
            IReadOnlyCollection<string> roles = p.PrincipalType switch
            {
                PrincipalType.User => userRoles.GetValueOrDefault(p.PrincipalId) ?? [],
                PrincipalType.Role => [p.PrincipalId],
                _ => [],
            };
            var (effective, ceiling, ceilingRole) = EffectiveGrant(p.PrincipalType, p.Level, roles);
            return new PermissionSummary(p.Id, p.ProjectId, p.PrincipalType.ToString(), p.PrincipalId,
                p.PrincipalType == PrincipalType.User ? userNames.GetValueOrDefault(p.PrincipalId) : p.PrincipalId, p.Level.ToString(), p.CreatedAt,
                effective.ToString(), ceiling, ceilingRole);
        }).ToList();
    }

    /// <summary>
    /// What a grant gives after the role ceiling, by the rule the access resolver applies (<see cref="Roles.Effective"/>): for a user
    /// grant <paramref name="principalRoles"/> are the user's roles, for a role grant the role itself. A group's members are only known at
    /// sign-in, so a group grant above what a Reader may do reports <see cref="GrantCeiling.MemberRole"/>.
    /// </summary>
    public static (AccessLevel Effective, GrantCeiling Ceiling, string? Role) EffectiveGrant(PrincipalType principalType, AccessLevel level,
        IReadOnlyCollection<string> principalRoles)
    {
        if (principalType == PrincipalType.Group)
            return level > Roles.Ceiling(Roles.Reader) ? (level, GrantCeiling.MemberRole, Roles.Reader) : (level, GrantCeiling.None, null);
        var effective = Roles.Effective(level, Roles.Ceiling(principalRoles));
        return effective < level
            ? (effective, GrantCeiling.Role, principalRoles.OrderByDescending(Roles.Ceiling).FirstOrDefault() ?? Roles.Reader)
            : (effective, GrantCeiling.None, null);
    }

    public async Task<PermissionSummary> GrantAsync(AccessScope scope, string projectId, PrincipalType principalType, string principalId, AccessLevel level, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        if (level == AccessLevel.None) throw ValidationException.For("level", ServiceMessages.PermissionUseRevoke);
        projectId = projectId.Trim().ToLowerInvariant();
        // Personal projects (client agent) are read by their owner only: no grant can add a reader.
        if (PersonalProjectIds.IsReserved(projectId)) throw ValidationException.For("projectId", ServiceMessages.PersonalProjectIdReserved);
        principalId = principalId.Trim();
        if (principalId.Length is 0 or > 256) throw ValidationException.For("principalId", ServiceMessages.PermissionPrincipalRequired);
        if (principalType == PrincipalType.User && !await db.Users.AnyAsync(u => u.Id == principalId, cancellationToken))
            throw ValidationException.For("principalId", ServiceMessages.PermissionUnknownUser);
        if (principalType == PrincipalType.Role && !Roles.All.Contains(principalId)) throw ValidationException.For("principalId", ServiceMessages.RoleUnknown);
        var existing = await db.ProjectPermissions.FirstOrDefaultAsync(p => p.ProjectId == projectId && p.PrincipalType == principalType && p.PrincipalId == principalId, cancellationToken);
        var previousLevel = existing?.Level;
        if (existing is null)
        {
            existing = new ProjectPermission { ProjectId = projectId, PrincipalType = principalType, PrincipalId = principalId, Level = level, CreatedBy = scope.UserId };
            db.ProjectPermissions.Add(existing);
        }
        else existing.Level = level;
        await db.SaveChangesAsync(cancellationToken);
        if (principalType == PrincipalType.User) resolver.Invalidate(principalId);
        else resolver.InvalidateAll();
        var summary = (await ListPermissionsAsync(scope, null, cancellationToken)).First(p => p.Id == existing.Id);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "permission.granted",
            Target = $"{principalType}:{principalId}",
            Details = $"project: {projectId}; " + (previousLevel is { } old ? AuditChanges.Change("Level", old, level) ?? $"Level: {level} (unchanged)" : $"Level: {level}") + (summary.Ceiling == GrantCeiling.Role ? $"; effective={summary.EffectiveLevel} (role {summary.CeilingRole})" : "") },
            cancellationToken);
        return summary;
    }

    public async Task RevokePermissionAsync(AccessScope scope, long permissionId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var permission = await db.ProjectPermissions.FirstOrDefaultAsync(p => p.Id == permissionId, cancellationToken) ?? throw new NotFoundException(ServiceMessages.PermissionNotFound);
        db.ProjectPermissions.Remove(permission);
        await db.SaveChangesAsync(cancellationToken);
        if (permission.PrincipalType == PrincipalType.User) resolver.Invalidate(permission.PrincipalId);
        else resolver.InvalidateAll();
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "permission.revoked",
            Target = $"{permission.PrincipalType}:{permission.PrincipalId}", Details = $"project: {permission.ProjectId}; Level: {permission.Level}" }, cancellationToken);
    }

    private async Task<int> CountAdministratorsAsync(CancellationToken cancellationToken) =>
        await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id join u in db.Users on ur.UserId equals u.Id
               where r.Name == Roles.Administrator && u.IsEnabled select ur.UserId).Distinct().CountAsync(cancellationToken);

    private static void RequireAdmin(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}
