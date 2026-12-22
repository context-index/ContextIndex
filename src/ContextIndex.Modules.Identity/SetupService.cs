// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity;

/// <summary>A newly issued first-run setup token (the plain value exists only here: the store keeps a hash).</summary>
public sealed record IssuedSetupToken(string Value, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

/// <summary>State of the first-run setup token.</summary>
public sealed record SetupTokenState(bool Exists, DateTimeOffset? IssuedAt, DateTimeOffset? ExpiresAt, bool Expired);

public enum SetupTokenCheck { Valid, Invalid, Expired, Missing }

/// <summary>
/// The one-time token that authorizes the first-run setup (docs/SECURITY.md#first-run-setup). Every setup needs it; it expires after a
/// configurable time (default 30 minutes). Only a hash and the expiry are stored, in the data directory, so that the web host and the
/// command-line tool (<c>contextindex setup-token --new</c>) share it; the plain token is printed by whoever issues it.
/// </summary>
public interface ISetupTokenStore
{
    TimeSpan Lifetime { get; }

    /// <summary>Issues a new token (the previous one stops working).</summary>
    IssuedSetupToken Issue();

    SetupTokenState GetState();

    /// <summary>Checks a candidate in constant time.</summary>
    SetupTokenCheck Verify(string? candidate);

    /// <summary>Removes the token (first administrator created).</summary>
    void Revoke();
}

public sealed class SetupService(
    IIdentityDb db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    IAuditLog audit,
    ILogger<SetupService> logger,
    ISetupTokenStore? setupTokens = null)
{
    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken = default) =>
        !await db.Users.AnyAsync(cancellationToken);

    public async Task EnsureRolesAsync()
    {
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                var result = await roles.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded) throw new InvalidOperationException($"Could not create role {role}: {Describe(result)}");
            }
        }
    }

    /// <summary>
    /// Well-known id of the first administrator. The primary key makes first-run setup unique at database level:
    /// concurrent setups (also from several processes sharing a database) cannot create two administrators.
    /// </summary>
    public const string FirstAdministratorId = "00000000-0000-0000-0000-00000000a001";

    /// <summary>Serializes setup within the process (check and create are one critical section).</summary>
    private static readonly SemaphoreSlim SetupGate = new(1, 1);

    /// <summary>Creates the first administrator. Fails with <see cref="SetupCompletedException"/> if any user already exists.</summary>
    public async Task<ApplicationUser> CreateAdministratorAsync(string userName, string displayName, string password, string? email, CancellationToken cancellationToken = default)
    {
        await SetupGate.WaitAsync(cancellationToken);
        try
        {
            return await CreateAdministratorCoreAsync(userName, displayName, password, email, cancellationToken);
        }
        finally
        {
            SetupGate.Release();
        }
    }

    private async Task<ApplicationUser> CreateAdministratorCoreAsync(string userName, string displayName, string password, string? email, CancellationToken cancellationToken)
    {
        await EnsureRolesAsync();
        if (!await IsSetupRequiredAsync(cancellationToken)) throw new SetupCompletedException();
        var user = new ApplicationUser
        {
            Id = FirstAdministratorId,
            UserName = userName.Trim(), DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(), EmailConfirmed = !string.IsNullOrWhiteSpace(email),
        };
        IdentityResult created;
        try
        {
            created = await users.CreateAsync(user, password);
        }
        catch (DbUpdateException)
        {
            // Another process completed setup between the check and the insert.
            throw new SetupCompletedException();
        }
        if (!created.Succeeded) throw new ValidationException(created.Errors.GroupBy(e => e.Code.Contains("Password", StringComparison.Ordinal) ? "password" : "userName")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        var role = await users.AddToRoleAsync(user, Roles.Administrator);
        if (!role.Succeeded) throw new InvalidOperationException(Describe(role));
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "setup.administrator-created", Target = user.UserName }, cancellationToken);
        // The setup token is useless from now on: remove it at once.
        try
        {
            setupTokens?.Revoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The first-run setup token could not be removed (setup is complete, it is no longer accepted)");
        }
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "setup.completed", Target = user.UserName,
            Details = "first administrator created; the setup token is no longer valid" }, cancellationToken);
        logger.LogWarning("First-run setup completed: administrator '{User}' created", LogText.OneLine(user.UserName));
        return user;
    }

    private static string Describe(IdentityResult result) => string.Join("; ", result.Errors.Select(e => e.Description));
}

/// <summary>First-run setup was already completed (possibly concurrently by another request or process).</summary>
public sealed class SetupCompletedException() : InvalidOperationException("Setup has already been completed.");
