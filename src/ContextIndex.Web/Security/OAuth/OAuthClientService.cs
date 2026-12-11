// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ContextIndex.Web.Security.OAuth;

public sealed record OAuthClientRequest(string? ClientId, string DisplayName, IReadOnlyList<string> RedirectUris);

public sealed record OAuthClientSummary(string ClientId, string DisplayName, IReadOnlyList<string> RedirectUris, bool Dynamic,
    DateTimeOffset? CreatedAt, string? CreatedBy);

/// <summary>
/// Manages the public OAuth clients (MCP clients, CLI agents, IDE extensions) allowed to request tokens: read-only, and with the user's explicit
/// consent the <c>mcp:write</c> scope for plugin MCP tools that change data. Clients are public (no secret), must use PKCE (S256) and may only
/// use the authorization code and refresh token grants.
/// Loopback redirect URIs registered without a port accept any port (RFC 8252, section 7.3).
/// </summary>
public sealed partial class OAuthClientService(IOpenIddictApplicationManager applications, IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens, IAuditLog audit)
{
    public const int MaxRedirectUris = 10;

    public async Task<IReadOnlyList<OAuthClientSummary>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var list = new List<OAuthClientSummary>();
        await foreach (var application in applications.ListAsync(null, null, cancellationToken))
            list.Add(await ToSummaryAsync(application, cancellationToken));
        return list.OrderBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<OAuthClientSummary?> GetAsync(AccessScope scope, string clientId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken);
        return application is null ? null : await ToSummaryAsync(application, cancellationToken);
    }

    public async Task<OAuthClientSummary> CreateAsync(AccessScope scope, OAuthClientRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var clientId = string.IsNullOrWhiteSpace(request.ClientId) ? NewClientId() : request.ClientId.Trim();
        var summary = await CreateCoreAsync(clientId, request, dynamic: false, scope.DisplayName, allowHttpsOnlyRedirects: false, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "oauth.client-created", Target = clientId,
            Details = "redirect URIs: " + string.Join(" ", summary.RedirectUris),
        }, cancellationToken);
        return summary;
    }

    /// <summary>RFC 7591 dynamic registration (anonymous): public client, loopback or HTTPS redirect URIs only.</summary>
    public async Task<OAuthClientSummary> RegisterDynamicAsync(OAuthClientRequest request, CancellationToken cancellationToken)
    {
        var clientId = NewClientId();
        var summary = await CreateCoreAsync(clientId, request, dynamic: true, "dynamic registration", allowHttpsOnlyRedirects: true, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = "anonymous", Action = "oauth.client-registered", Target = clientId,
            Details = $"name: {summary.DisplayName}; redirect URIs: {string.Join(" ", summary.RedirectUris)}",
        }, cancellationToken);
        return summary;
    }

    /// <summary>
    /// Gives clients registered before a scope existed the scope permissions every client has now (<see cref="OAuthConstants.ClientScopePermissions"/>;
    /// since plugin API 1.3: <c>mcp:write</c>, which still needs the user's consent). Runs at startup; each upgraded client is audited.
    /// </summary>
    public async Task<int> EnsureScopePermissionsAsync(CancellationToken cancellationToken)
    {
        var upgraded = 0;
        var pending = new List<object>();
        await foreach (var application in applications.ListAsync(null, null, cancellationToken)) pending.Add(application);
        foreach (var application in pending)
        {
            var permissions = await applications.GetPermissionsAsync(application, cancellationToken);
            var missing = OAuthConstants.ClientScopePermissions.Where(p => !permissions.Contains(p)).ToList();
            if (missing.Count == 0) continue;
            var descriptor = new OpenIddictApplicationDescriptor();
            await applications.PopulateAsync(descriptor, application, cancellationToken);
            foreach (var permission in missing) descriptor.Permissions.Add(permission);
            await applications.UpdateAsync(application, descriptor, cancellationToken);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = "system", Action = "oauth.client-updated", Target = descriptor.ClientId, Channel = AuditChannels.System,
                Details = AuditChanges.Describe(("Permissions", permissions.Order(StringComparer.Ordinal).ToList(),
                    permissions.Concat(missing).Order(StringComparer.Ordinal).ToList())) ?? "scope permissions added",
            }, cancellationToken);
            upgraded++;
        }
        return upgraded;
    }

    public async Task<OAuthClientSummary> UpdateAsync(AccessScope scope, string clientId, OAuthClientRequest request, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken) ?? throw new NotFoundException("OAuth client not found.");
        var (name, uris) = Validate(request, allowHttpsOnlyRedirects: false);
        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, application, cancellationToken);
        var before = (Name: descriptor.DisplayName, Uris: descriptor.RedirectUris.Select(u => u.ToString()).ToList());
        descriptor.DisplayName = name;
        descriptor.RedirectUris.Clear();
        foreach (var uri in uris) descriptor.RedirectUris.Add(uri);
        await applications.UpdateAsync(application, descriptor, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "oauth.client-updated", Target = clientId,
            Details = AuditChanges.Describe(("DisplayName", before.Name, name), ("RedirectUris", before.Uris, uris.Select(u => u.ToString()).ToList())) ?? "no changes",
        }, cancellationToken);
        return await ToSummaryAsync(application, cancellationToken);
    }

    /// <summary>Deletes a client together with its authorizations (consents) and tokens.</summary>
    public async Task DeleteAsync(AccessScope scope, string clientId, CancellationToken cancellationToken)
    {
        RequireAdmin(scope);
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken) ?? throw new NotFoundException("OAuth client not found.");
        var id = await applications.GetIdAsync(application, cancellationToken);
        if (id is not null)
        {
            // Revoke explicitly first so cached validation results cannot outlive the deletion.
            await tokens.RevokeByApplicationIdAsync(id, cancellationToken);
            await authorizations.RevokeByApplicationIdAsync(id, cancellationToken);
        }
        await applications.DeleteAsync(application, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "oauth.client-deleted", Target = clientId },
            cancellationToken);
    }

    private async Task<OAuthClientSummary> CreateCoreAsync(string clientId, OAuthClientRequest request, bool dynamic, string createdBy,
        bool allowHttpsOnlyRedirects, CancellationToken cancellationToken)
    {
        if (!ClientIdPattern().IsMatch(clientId))
            throw ValidationException.For("clientId", "The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').");
        var (name, uris) = Validate(request, allowHttpsOnlyRedirects);
        if (await applications.FindByClientIdAsync(clientId, cancellationToken) is not null)
            throw new InvalidOperationException($"An OAuth client with ID '{clientId}' already exists.");
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            DisplayName = name,
            ClientType = ClientTypes.Public,
            ApplicationType = ApplicationTypes.Native,
            ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode, Permissions.GrantTypes.RefreshToken, Permissions.ResponseTypes.Code,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var permission in OAuthConstants.ClientScopePermissions) descriptor.Permissions.Add(permission);
        foreach (var uri in uris) descriptor.RedirectUris.Add(uri);
        descriptor.Properties[OAuthConstants.DynamicProperty] = JsonSerializer.SerializeToElement(dynamic);
        descriptor.Properties[OAuthConstants.CreatedAtProperty] = JsonSerializer.SerializeToElement(DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        descriptor.Properties[OAuthConstants.CreatedByProperty] = JsonSerializer.SerializeToElement(createdBy);
        var application = await applications.CreateAsync(descriptor, cancellationToken);
        return await ToSummaryAsync(application, cancellationToken);
    }

    /// <summary>Validates name and redirect URIs (absolute, no fragment/user info; HTTPS, loopback HTTP or a private-use scheme).</summary>
    internal static (string Name, List<Uri> Uris) Validate(OAuthClientRequest request, bool allowHttpsOnlyRedirects)
    {
        var errors = new Dictionary<string, string[]>();
        var name = (request.DisplayName ?? "").Trim();
        if (name.Length is 0 or > 100) errors["displayName"] = ["A display name of 1-100 characters is required."];
        var uris = new List<Uri>();
        var problems = new List<string>();
        var raw = (request.RedirectUris ?? []).Select(u => u?.Trim() ?? "").Where(u => u.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (raw.Count == 0) problems.Add("At least one redirect URI is required.");
        if (raw.Count > MaxRedirectUris) problems.Add($"At most {MaxRedirectUris} redirect URIs are allowed.");
        foreach (var value in raw)
        {
            if (value.Length > 2000 || !Uri.TryCreate(value, UriKind.Absolute, out var uri)) { problems.Add($"'{value}' is not an absolute URI."); continue; }
            if (!string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo)) { problems.Add($"'{value}' must not contain a fragment or user info."); continue; }
            var https = uri.Scheme == Uri.UriSchemeHttps;
            var loopbackHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
            // Private-use URI schemes must be reverse domain names (RFC 8252, section 7.1), e.g. com.example.app:/callback.
            var privateUse = !allowHttpsOnlyRedirects && uri.Scheme.Contains('.', StringComparison.Ordinal)
                             && uri.Scheme is not ("javascript" or "data" or "file" or "vbscript");
            if (!https && !loopbackHttp && !privateUse)
            {
                problems.Add($"'{value}' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost" +
                             (allowHttpsOnlyRedirects ? "." : ", or a reverse-domain private-use scheme."));
                continue;
            }
            uris.Add(uri);
        }
        if (problems.Count > 0) errors["redirectUris"] = [.. problems];
        if (errors.Count > 0) throw new ValidationException(errors);
        return (name, uris);
    }

    private async Task<OAuthClientSummary> ToSummaryAsync(object application, CancellationToken cancellationToken)
    {
        var properties = await applications.GetPropertiesAsync(application, cancellationToken);
        var dynamic = properties.TryGetValue(OAuthConstants.DynamicProperty, out var d) && d.ValueKind == JsonValueKind.True;
        DateTimeOffset? createdAt = properties.TryGetValue(OAuthConstants.CreatedAtProperty, out var c) && c.ValueKind == JsonValueKind.String
                                    && DateTimeOffset.TryParse(c.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed : null;
        var createdBy = properties.TryGetValue(OAuthConstants.CreatedByProperty, out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
        return new OAuthClientSummary(
            await applications.GetClientIdAsync(application, cancellationToken) ?? "",
            await applications.GetDisplayNameAsync(application, cancellationToken) ?? "",
            [.. await applications.GetRedirectUrisAsync(application, cancellationToken)],
            dynamic, createdAt, createdBy);
    }

    private static string NewClientId() => "mcp-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(10));

    private static void RequireAdmin(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException("Administrator access is required.");
    }

    [GeneratedRegex("^[A-Za-z0-9._:-]{3,100}$")]
    private static partial Regex ClientIdPattern();
}
