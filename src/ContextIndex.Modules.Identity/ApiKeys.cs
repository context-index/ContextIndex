// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextIndex.Modules.Identity;

public sealed record CreatedApiKey(ApiKey Key, string Secret);

/// <summary>Creates, lists, validates and revokes API keys. The secret is only ever shown once at creation.</summary>
public sealed class ApiKeyService(IIdentityDb db, IProjectsDb projects, IAuditLog audit, Core.Usage.FeatureUsageCounters? featureUsage = null)
{
    public const string SecretPrefix = "cix_";
    private static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(5);

    public Task<CreatedApiKey> CreateAsync(AccessScope scope, string name, IReadOnlyCollection<string>? projectIds, int? expiresInDays,
        string? ownerUserId, CancellationToken cancellationToken) =>
        CreateAsync(scope, name, projectIds, expiresInDays, ownerUserId, null, cancellationToken);

    /// <summary>
    /// Creates a key. <paramref name="scopes"/> (<see cref="ApiKeyScopes"/>; null or empty: read-only) adds write or admin rights over the
    /// HTTP API; admin needs an administrator owner and no project list. An API key may create keys only with the admin scope, and
    /// never with more scopes than it has itself.
    /// </summary>
    public async Task<CreatedApiKey> CreateAsync(AccessScope scope, string name, IReadOnlyCollection<string>? projectIds, int? expiresInDays,
        string? ownerUserId, IReadOnlyCollection<string>? scopes, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || scope.UserId is null || (scope.ApiKeyId is not null && !scope.ApiKeyScopes.Contains(ApiKeyScopes.Admin)))
            throw new AccessDeniedException(ServiceMessages.ApiKeySignInRequired);
        var owner = ownerUserId ?? scope.UserId;
        if (owner != scope.UserId && !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ApiKeyOtherUsersAdminOnly);
        IReadOnlyList<string> normalized;
        try { normalized = ApiKeyScopes.Normalize(scopes); }
        catch (ArgumentException) { throw ValidationException.For("scopes", ServiceMessages.ApiKeyScopeUnknown); }
        if (scope.ApiKeyId is not null && normalized.Any(s => !scope.ApiKeyScopes.Contains(s)))
            throw new AccessDeniedException(ServiceMessages.ApiKeyScopeExceedsCaller);
        if (normalized.Contains(ApiKeyScopes.Admin))
        {
            if (!await IsAdministratorAsync(owner, cancellationToken)) throw ValidationException.For("scopes", ServiceMessages.ApiKeyAdminScopeNeedsAdministrator);
            if ((projectIds ?? []).Any(p => !string.IsNullOrWhiteSpace(p))) throw ValidationException.For("projectIds", ServiceMessages.ApiKeyAdminScopeAllProjects);
        }
        if (normalized.Contains(ApiKeyScopes.Write) && owner != scope.UserId && !await ExistsAsync(owner, cancellationToken))
            throw new NotFoundException(ServiceMessages.UserNotFound);
        name = name.Trim();
        if (name.Length is 0 or > 100) throw ValidationException.For("name", ServiceMessages.ApiKeyNameRequired);
        if (expiresInDays is < 1 or > 3650) throw ValidationException.For("expiresInDays", ServiceMessages.ApiKeyExpiryRange);
        var requested = (projectIds ?? []).Select(p => p.Trim().ToLowerInvariant()).Where(p => p.Length > 0).Distinct().ToList();
        if (requested.Count > 0)
        {
            var known = await projects.Projects.AsNoTracking().Where(p => requested.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
            var missing = requested.Except(known).ToList();
            if (missing.Count > 0) throw ValidationException.For("projectIds", ServiceMessages.Format(ServiceMessages.ApiKeyUnknownProjects, string.Join(", ", missing)));
            if (owner == scope.UserId && requested.Any(p => !scope.CanRead(p)))
                throw new AccessDeniedException(ServiceMessages.ApiKeyProjectsNotReadable);
        }
        var secret = SecretPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        var key = new ApiKey
        {
            Name = name, Prefix = secret[..12], Hash = HashSecret(secret), OwnerUserId = owner, ProjectIds = requested, Scopes = ApiKeyScopes.ForStorage(normalized),
            ExpiresAt = expiresInDays is null ? null : DateTimeOffset.UtcNow.AddDays(expiresInDays.Value), CreatedBy = scope.UserId,
        };
        db.ApiKeys.Add(key);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "apikey.created", Target = $"{key.Prefix} ({key.Name})",
            Details = (owner != scope.UserId ? $"owner: {owner}; " : "") + "scopes: " + string.Join(",", normalized) + "; " +
                      (requested.Count > 0 ? "projects: " + string.Join(",", requested) : "projects: owner's access") +
                      $"; expires: {(key.ExpiresAt is { } expires ? expires.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "never")}; key id: {key.Id}",
        }, cancellationToken);
        // Feature usage: which access new keys get (feature:api-key.read|write|admin, and api-key.mcp-write for the MCP write scope), nothing else.
        featureUsage?.Count(Core.Usage.FeatureUsageKeys.Feature, "api-key." + normalized.Last(s => s != ApiKeyScopes.McpWrite));
        if (normalized.Contains(ApiKeyScopes.McpWrite)) featureUsage?.Count(Core.Usage.FeatureUsageKeys.Feature, "api-key.mcp-write");
        return new CreatedApiKey(key, secret);
    }

    private async Task<bool> IsAdministratorAsync(string userId, CancellationToken cancellationToken) =>
        await (from ur in db.UserRoles.AsNoTracking()
               join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
               where ur.UserId == userId && r.Name == Roles.Administrator
               select ur.UserId).AnyAsync(cancellationToken);

    private Task<bool> ExistsAsync(string userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().AnyAsync(u => u.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<ApiKey>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || scope.UserId is null) throw new AccessDeniedException(ServiceMessages.ApiKeyManageSignIn);
        var query = db.ApiKeys.AsNoTracking();
        if (!(all && scope.IsAdministrator)) query = query.Where(k => k.OwnerUserId == scope.UserId);
        return await query.OrderByDescending(k => k.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task RevokeAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.Id == id, cancellationToken) ?? throw new NotFoundException(ServiceMessages.ApiKeyNotFound);
        if (key.OwnerUserId != scope.UserId && !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.ApiKeyCannotRevoke);
        if (key.RevokedAt is not null) return;
        key.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "apikey.revoked", Target = $"{key.Prefix} ({key.Name})" }, cancellationToken);
    }

    /// <summary>
    /// Revokes a key and issues its replacement in one operation: same name, project restriction, scopes and expiry (the exact
    /// <see cref="ApiKey.ExpiresAt"/> of the old key, never extended or reset), new random secret. The new secret is returned once.
    /// Owner only (never an administrator rotating another user's key over the HTTP API or a remote API key: unlike Revoke, Rotate hands
    /// the caller a live secret, so letting an administrator rotate someone else's key would be a silent impersonation; administrators keep
    /// using Revoke on other users' keys). <paramref name="allowOtherOwner"/> is for the local command-line tool only (the trust boundary of
    /// the data directory, like <see cref="CreateAsync(AccessScope,string,IReadOnlyCollection{string}?,int?,string?,CancellationToken)"/>'s
    /// <c>ownerUserId</c>): the HTTP endpoint never sets it. A caller authenticated with an API key may rotate only the exact key that
    /// authenticated it (never a sibling key of the same owner with broader scopes or projects): the replacement is then always identical
    /// in privilege to the caller itself, so no separate scope or project subset check is needed.
    /// </summary>
    public async Task<CreatedApiKey> RotateAsync(AccessScope scope, Guid id, bool allowOtherOwner, CancellationToken cancellationToken)
    {
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.Id == id, cancellationToken) ?? throw new NotFoundException(ServiceMessages.ApiKeyNotFound);
        if (key.OwnerUserId != scope.UserId && !(allowOtherOwner && scope.IsAdministrator)) throw new AccessDeniedException(ServiceMessages.ApiKeyCannotRotate);
        if (scope.ApiKeyId is not null && scope.ApiKeyId != key.Id.ToString()) throw new AccessDeniedException(ServiceMessages.ApiKeyCannotRotate);
        if (key.RevokedAt is not null) throw ValidationException.For("id", ServiceMessages.ApiKeyAlreadyRevoked);
        var secret = SecretPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        var replacement = new ApiKey
        {
            Name = key.Name, Prefix = secret[..12], Hash = HashSecret(secret), OwnerUserId = key.OwnerUserId, ProjectIds = [.. key.ProjectIds],
            Scopes = [.. key.Scopes], ExpiresAt = key.ExpiresAt, CreatedBy = scope.UserId,
        };
        // Atomic revoke, conditioned on still being active: of two concurrent rotations of the same key, exactly one wins (the other sees
        // 0 rows affected and fails as "already revoked"), so at most one replacement is ever issued.
        var revoked = await db.ApiKeys.Where(k => k.Id == id && k.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.RevokedAt, DateTimeOffset.UtcNow), cancellationToken);
        if (revoked == 0) throw ValidationException.For("id", ServiceMessages.ApiKeyAlreadyRevoked);
        db.ApiKeys.Add(replacement);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "apikey.rotated", Target = $"{key.Prefix} ({key.Name})",
            Details = $"old key id: {key.Id}; new key id: {replacement.Id} ({replacement.Prefix})",
        }, cancellationToken);
        return new CreatedApiKey(replacement, secret);
    }

    /// <summary>Validates a presented secret. Returns null for unknown, revoked or expired keys.</summary>
    public async Task<ApiKey?> ValidateAsync(string secret, CancellationToken cancellationToken)
    {
        if (!secret.StartsWith(SecretPrefix, StringComparison.Ordinal) || secret.Length is < 20 or > 200) return null;
        var prefix = secret[..12];
        var candidates = await db.ApiKeys.Where(k => k.Prefix == prefix).ToListAsync(cancellationToken);
        var hash = Convert.FromHexString(HashSecret(secret));
        var now = DateTimeOffset.UtcNow;
        foreach (var candidate in candidates)
        {
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(candidate.Hash), hash)) continue;
            if (!candidate.IsActive(now)) return null;
            if (candidate.LastUsedAt is null || now - candidate.LastUsedAt > LastUsedResolution)
            {
                candidate.LastUsedAt = now;
                await db.SaveChangesAsync(cancellationToken);
            }
            return candidate;
        }
        return null;
    }

    public static string HashSecret(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class ApiKeyAuthentication
{
    public const string Scheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    /// <summary>
    /// <c>WWW-Authenticate</c> of a 401 for a request without usable credentials (RFC 9110 requires the header on every 401): the
    /// Bearer scheme, which carries API keys (<c>cix_...</c>) and OAuth access tokens.
    /// </summary>
    public const string MissingCredentialsChallenge =
        "Bearer realm=\"ContextIndex\", error=\"invalid_token\", error_description=\"Use an API key (X-Api-Key or Authorization: Bearer cix_...)\"";

    /// <summary><c>WWW-Authenticate</c> of a 401 for an API key that is unknown, expired or revoked, or whose owner is disabled.</summary>
    public const string InvalidKeyChallenge =
        "Bearer realm=\"ContextIndex\", error=\"invalid_token\", error_description=\"The API key is invalid, expired or revoked.\"";
}

/// <summary>Authenticates <c>X-Api-Key: cix_...</c> or <c>Authorization: Bearer cix_...</c>.</summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiKeyService keys,
    IIdentityDb db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var secret = ExtractSecret(Request.Headers);
        if (secret is null) return AuthenticateResult.NoResult();
        var key = await keys.ValidateAsync(secret, Context.RequestAborted);
        if (key is null) return AuthenticateResult.Fail("Invalid, expired or revoked API key.");
        var owner = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == key.OwnerUserId, Context.RequestAborted);
        if (owner is null || !owner.IsEnabled) return AuthenticateResult.Fail("The API key owner is disabled.");
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, owner.Id),
            new(ClaimTypes.Name, owner.UserName ?? owner.Id),
            new(ContextIndexClaims.AuthMethod, "api_key"),
            new(ContextIndexClaims.ApiKeyId, key.Id.ToString()),
            new(ContextIndexClaims.Channel, Request.Path.StartsWithSegments("/mcp") ? "mcp" : "api"),
        };
        claims.AddRange(key.ProjectIds.Select(p => new Claim(ContextIndexClaims.ProjectScope, p)));
        claims.AddRange(ApiKeyScopes.Normalize(key.Scopes).Select(s => new Claim(ContextIndexClaims.ApiKeyScope, s)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    /// <summary>401 with a <c>WWW-Authenticate</c> challenge (the default challenge of an authentication handler sends none).</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized;
        Response.Headers["WWW-Authenticate"] = ApiKeyAuthentication.InvalidKeyChallenge;
        return Task.CompletedTask;
    }

    public static string? ExtractSecret(Microsoft.AspNetCore.Http.IHeaderDictionary headers)
    {
        if (headers.TryGetValue(ApiKeyAuthentication.HeaderName, out var header) && header.ToString() is { Length: > 0 } direct)
            return direct.Trim();
        var authorization = headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer " + ApiKeyService.SecretPrefix, StringComparison.Ordinal))
            return authorization["Bearer ".Length..].Trim();
        return null;
    }
}
