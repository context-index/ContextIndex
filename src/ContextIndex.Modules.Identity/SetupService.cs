using System.Security.Cryptography;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Identity;

/// <summary>
/// One-time setup token for first-run administration from non-loopback clients (e.g. Docker).
/// Printed to the server log only while no user exists.
/// </summary>
public sealed class SetupToken
{
    public string Value { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public bool Matches(string? candidate) =>
        candidate is not null && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(candidate.Trim()), System.Text.Encoding.UTF8.GetBytes(Value));
}

public sealed class SetupService(
    IIdentityDb db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    IAuditLog audit,
    ILogger<SetupService> logger)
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
        logger.LogWarning("First-run setup completed: administrator '{User}' created", user.UserName);
        return user;
    }

    private static string Describe(IdentityResult result) => string.Join("; ", result.Errors.Select(e => e.Description));
}

/// <summary>First-run setup was already completed (possibly concurrently by another request or process).</summary>
public sealed class SetupCompletedException() : InvalidOperationException("Setup has already been completed.");
