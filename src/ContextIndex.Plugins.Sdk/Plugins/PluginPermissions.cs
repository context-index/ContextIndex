// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// The permissions a plugin manifest declares (<c>permissions</c>, plugin API 1.6). An administrator approves or denies each one; the host
/// applies the decisions where that is cheap and honest: the <see cref="IPluginHost.CreateHttpClient">HTTP client of the host</see> only
/// reaches approved hosts, <see cref="IPluginHost.Credentials"/> only hands out approved credentials, and every use is audited. Plugins still
/// run in-process with the permissions of ContextIndex: a plugin that opens its own sockets or reads files directly is not stopped. The
/// declarations are an approval and policy layer, not a sandbox.
/// </summary>
public sealed record PluginPermissionDeclarations
{
    /// <summary>Hosts the plugin connects to (exact host names or <c>*.domain</c>, with schemes and ports).</summary>
    public IReadOnlyList<PluginNetworkPermission> Network { get; init; } = [];

    /// <summary>Named credentials (tokens, passwords) the plugin asks the administrator for.</summary>
    public IReadOnlyList<PluginCredentialPermission> Credentials { get; init; } = [];

    /// <summary>Other sensitive capabilities (<see cref="PluginSensitiveCapabilities"/>, or a custom <c>x-</c> name).</summary>
    public IReadOnlyList<PluginCapabilityPermission> Capabilities { get; init; } = [];

    /// <summary>True when nothing is declared.</summary>
    public bool IsEmpty => Network.Count == 0 && Credentials.Count == 0 && Capabilities.Count == 0;
}

/// <summary>
/// One network permission: a fixed <see cref="Host"/> the plugin always connects to, or a named <see cref="Endpoint"/> whose address the
/// administrator enters when granting it (a server the plugin cannot know in advance, such as a self-hosted Qdrant, Jira or GitLab).
/// </summary>
public sealed record PluginNetworkPermission
{
    /// <summary>
    /// An exact host name (<c>api.github.com</c>), a wildcard for its subdomains (<c>*.atlassian.net</c>: matches <c>acme.atlassian.net</c>
    /// and deeper names, not <c>atlassian.net</c> itself), an IPv4 address or a bracketed IPv6 address. Lower case. Set either this or
    /// <see cref="Endpoint"/>.
    /// </summary>
    public string? Host { get; init; }

    /// <summary>
    /// Instead of <see cref="Host"/>: the stable name of an endpoint the administrator configures (<c>qdrant</c>; lower-case letters and digits
    /// separated by '.' or '-'). The administrator enters its address (<c>http://qdrant.internal:6333</c>) when granting it and can change it
    /// later; the plugin reads it with <see cref="IPluginPermissions.GetEndpoint"/> and the host HTTP client reaches exactly that scheme, host
    /// and port. Permission id: <c>network:@&lt;name&gt;</c>.
    /// </summary>
    public string? Endpoint { get; init; }

    /// <summary>The label of an <see cref="Endpoint"/> shown to the administrator (<c>Qdrant server</c>).</summary>
    public string? DisplayName { get; init; }

    /// <summary>An example address of an <see cref="Endpoint"/> shown as a hint (<c>http://localhost:6333</c>).</summary>
    public string? ExampleAddress { get; init; }

    /// <summary><c>https</c> (the default) and/or <c>http</c>. For an endpoint: the schemes the administrator may enter.</summary>
    public IReadOnlyList<string> Schemes { get; init; } = ["https"];

    /// <summary>
    /// Allowed ports; empty: the default port of each scheme (443 for https, 80 for http). For an endpoint: the ports the administrator may
    /// enter; empty: any port.
    /// </summary>
    public IReadOnlyList<int> Ports { get; init; } = [];

    /// <summary>Why the plugin needs it (shown to the administrator).</summary>
    public string? Purpose { get; init; }

    /// <summary>The plugin works without it (limited): denying it keeps the plugin running.</summary>
    public bool Optional { get; init; }
}

/// <summary>One credential the plugin asks the administrator to enter (stored encrypted by the host).</summary>
public sealed record PluginCredentialPermission
{
    /// <summary>Stable name: lower-case letters and digits separated by '.' or '-', at most 64 characters (<c>github-token</c>).</summary>
    public string? Name { get; init; }

    /// <summary>The label shown to the administrator (<c>GitHub personal access token</c>).</summary>
    public string? DisplayName { get; init; }

    public string? Purpose { get; init; }

    public bool Optional { get; init; }
}

/// <summary>One other sensitive capability.</summary>
public sealed record PluginCapabilityPermission
{
    /// <summary>One of <see cref="PluginSensitiveCapabilities.All"/>, or a custom name <c>x-&lt;vendor&gt;.&lt;name&gt;</c>.</summary>
    public string? Name { get; init; }

    public string? Purpose { get; init; }

    public bool Optional { get; init; }
}

/// <summary>
/// The known sensitive capabilities. The list is extensible: a plugin can declare a custom capability <c>x-&lt;vendor&gt;.&lt;name&gt;</c>
/// that the administrator approves like the others; the plugin checks it with <see cref="IPluginPermissions.IsGranted"/> and reports its
/// use with <see cref="IPluginHost.ReportCapabilityUse"/>.
/// </summary>
public static class PluginSensitiveCapabilities
{
    /// <summary>Starts external programs (for example a Git or database client).</summary>
    public const string ProcessStart = "process.start";
    /// <summary>Reads files outside the indexed sources, its own package and its data directory.</summary>
    public const string FileSystemRead = "filesystem.read";
    /// <summary>Writes files outside its data directory.</summary>
    public const string FileSystemWrite = "filesystem.write";
    /// <summary>Reads environment variables of the server.</summary>
    public const string EnvironmentRead = "environment.read";
    /// <summary>Opens its own connections to databases (live database connectors).</summary>
    public const string DatabaseConnect = "database.connect";

    public static IReadOnlyList<string> All { get; } = [ProcessStart, FileSystemRead, FileSystemWrite, EnvironmentRead, DatabaseConnect];
}

/// <summary>The kinds of permissions (the part of a permission id before the colon).</summary>
public static class PluginPermissionKinds
{
    public const string Network = "network";
    public const string Credential = "credential";
    public const string Capability = "capability";
}

/// <summary>The administrator's decision on a permission.</summary>
public static class PluginPermissionStates
{
    public const string Granted = "granted";
    public const string Denied = "denied";
    /// <summary>Not decided yet (a new permission, or an update asks for more than was approved).</summary>
    public const string Pending = "pending";
}

/// <summary>A declared permission with the administrator's decision.</summary>
/// <param name="Id">The permission id: <c>network:&lt;host&gt;</c>, <c>credential:&lt;name&gt;</c> or <c>capability:&lt;name&gt;</c>.</param>
/// <param name="Kind">One of <see cref="PluginPermissionKinds"/>.</param>
/// <param name="Name">The host pattern, credential name or capability name.</param>
/// <param name="Optional">The plugin works without it.</param>
/// <param name="State">One of <see cref="PluginPermissionStates"/>.</param>
/// <param name="Address">A granted network endpoint: the address the administrator entered (<c>http://qdrant.internal:6333</c>); otherwise null.</param>
public sealed record PluginPermissionStatus(string Id, string Kind, string Name, bool Optional, string State, string? Address = null)
{
    public bool IsGranted => State == PluginPermissionStates.Granted;
}

/// <summary>The plugin's declared permissions and the administrator's current decisions (they can change while the plugin runs).</summary>
public interface IPluginPermissions
{
    /// <summary>Every declared permission with its current decision.</summary>
    IReadOnlyList<PluginPermissionStatus> List();

    /// <summary>True when the permission (<see cref="PluginPermissionStatus.Id"/>, for example <c>capability:process.start</c>) is declared and granted.</summary>
    bool IsGranted(string permissionId);

    /// <summary>True when an optional permission is denied or pending: the plugin runs limited.</summary>
    bool IsLimited { get; }

    /// <summary>
    /// The address the administrator entered for a declared network endpoint (<see cref="PluginNetworkPermission.Endpoint"/>), or null while
    /// it is not granted. It can change while the plugin runs: read it when the work starts.
    /// </summary>
    Uri? GetEndpoint(string name);
}

/// <summary>Credentials an administrator entered for the plugin (encrypted by the host with ASP.NET Core Data Protection).</summary>
public interface IPluginCredentials
{
    /// <summary>
    /// The credential, or null when the administrator has not entered it yet. Throws <see cref="PluginPermissionDeniedException"/> when the
    /// credential is not declared or not granted. Every read is audited (rate-limited, the value never).
    /// </summary>
    ValueTask<PluginSecret?> GetAsync(string name, CancellationToken cancellationToken = default);
}

/// <summary>A credential value. <see cref="ToString"/> masks it, so that logging the object does not reveal it.</summary>
public sealed class PluginSecret(string name, string value)
{
    public string Name { get; } = name;

    /// <summary>The secret itself. Never log it, never return it from an MCP tool or put it in an exception message.</summary>
    public string Value { get; } = value;

    public override string ToString() => Name + ": ***";
}

/// <summary>Thrown when a plugin uses a network host, a credential or a capability that is not declared or not granted.</summary>
public sealed class PluginPermissionDeniedException(string permissionId, string message) : InvalidOperationException(message)
{
    /// <summary>The permission that is missing (for example <c>network:api.github.com</c>).</summary>
    public string PermissionId { get; } = permissionId;
}

/// <summary>Validation, ids and matching of declared permissions (no plugin code involved; host and SDK tools share it).</summary>
public static partial class PluginPermissionRules
{
    public const int MaxNetwork = 50;
    public const int MaxCredentials = 20;
    public const int MaxCapabilities = 20;
    public const int MaxPurposeLength = 500;

    public static string NetworkId(string host) => PluginPermissionKinds.Network + ":" + host;
    /// <summary>The id of a network endpoint the administrator configures: <c>network:@&lt;name&gt;</c>.</summary>
    public static string EndpointId(string name) => PluginPermissionKinds.Network + ":@" + name;
    /// <summary>True when the permission id is a network endpoint (<c>network:@&lt;name&gt;</c>).</summary>
    public static bool IsEndpointId(string? permissionId) => permissionId?.StartsWith(PluginPermissionKinds.Network + ":@", StringComparison.Ordinal) == true;
    /// <summary>The permission id of a network declaration (fixed host or endpoint), or null when it has neither.</summary>
    public static string? IdOf(PluginNetworkPermission permission) =>
        permission.Endpoint is { } endpoint ? EndpointId(endpoint) : permission.Host is { } host ? NetworkId(host) : null;
    /// <summary>The name shown for a network declaration: the host pattern or the endpoint name.</summary>
    public static string? NameOf(PluginNetworkPermission permission) => permission.Endpoint ?? permission.Host;
    public static string CredentialId(string name) => PluginPermissionKinds.Credential + ":" + name;
    public static string CapabilityId(string name) => PluginPermissionKinds.Capability + ":" + name;

    /// <summary>
    /// Every declared permission: (id, kind, name, optional, scope). The scope of a fixed network host is its scheme:port pairs; an endpoint has
    /// none here (the address the administrator enters is its scope).
    /// </summary>
    public static IReadOnlyList<(string Id, string Kind, string Name, bool Optional, string Scope)> Enumerate(PluginPermissionDeclarations? declarations)
    {
        if (declarations is null) return [];
        var list = new List<(string, string, string, bool, string)>();
        foreach (var n in declarations.Network.Where(n => IdOf(n) is not null))
            list.Add((IdOf(n)!, PluginPermissionKinds.Network, NameOf(n)!, n.Optional, n.Endpoint is null ? Scope(n) : ""));
        foreach (var c in declarations.Credentials.Where(c => c.Name is not null))
            list.Add((CredentialId(c.Name!), PluginPermissionKinds.Credential, c.Name!, c.Optional, ""));
        foreach (var c in declarations.Capabilities.Where(c => c.Name is not null))
            list.Add((CapabilityId(c.Name!), PluginPermissionKinds.Capability, c.Name!, c.Optional, ""));
        return list;
    }

    /// <summary>The scheme:port pairs a network permission allows, sorted and comma separated (<c>https:443</c>).</summary>
    public static string Scope(PluginNetworkPermission permission) => string.Join(",", Pairs(permission).Order(StringComparer.Ordinal));

    /// <summary>True when an approved scope covers the requested one (every requested scheme:port pair was approved).</summary>
    public static bool Covers(string? approvedScope, string requestedScope)
    {
        if (requestedScope.Length == 0) return true;
        if (string.IsNullOrEmpty(approvedScope)) return false;
        var approved = approvedScope.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return requestedScope.Split(',', StringSplitOptions.RemoveEmptyEntries).All(approved.Contains);
    }

    private static IEnumerable<string> Pairs(PluginNetworkPermission permission)
    {
        var schemes = permission.Schemes.Count == 0 ? ["https"] : permission.Schemes;
        foreach (var scheme in schemes.Select(s => s.ToLowerInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (permission.Ports.Count == 0) yield return $"{scheme}:{DefaultPort(scheme).ToString(CultureInfo.InvariantCulture)}";
            else foreach (var port in permission.Ports.Distinct()) yield return $"{scheme}:{port.ToString(CultureInfo.InvariantCulture)}";
        }
    }

    private static int DefaultPort(string scheme) => scheme == "http" ? 80 : 443;

    /// <summary>
    /// True when the URI is allowed by the network permission: its scheme and port are among the declared ones and its host equals the
    /// declared host (or is a subdomain of a <c>*.domain</c> pattern). Host names are compared in their IDN (punycode) form, without a trailing dot.
    /// </summary>
    public static bool Matches(PluginNetworkPermission permission, Uri uri)
    {
        if (permission.Host is not { } pattern || !uri.IsAbsoluteUri) return false;
        var scheme = uri.Scheme.ToLowerInvariant();
        if (scheme is not ("https" or "http")) return false;
        var pair = $"{scheme}:{uri.Port.ToString(CultureInfo.InvariantCulture)}";
        if (!Pairs(permission).Contains(pair, StringComparer.Ordinal)) return false;
        var host = NormalizeHost(uri);
        if (pattern.StartsWith("*.", StringComparison.Ordinal))
            return host.EndsWith(pattern[1..], StringComparison.Ordinal) && host.Length > pattern.Length - 1;
        return string.Equals(host, pattern, StringComparison.Ordinal);
    }

    /// <summary>
    /// Checks and normalizes an address an administrator enters for a network endpoint: an absolute http(s) URL with a scheme and port the
    /// declaration allows, without user name, password, query or fragment. Returns <c>scheme://host:port[/path]</c> (lower-case host, explicit
    /// port, no trailing slash), or null with the problem.
    /// </summary>
    public static string? NormalizeEndpointAddress(PluginNetworkPermission permission, string? address, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(address) || address.Length > 400 || !Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
        {
            problem = "Enter the address as an absolute http or https URL (for example http://localhost:6333).";
            return null;
        }
        var schemes = permission.Schemes.Count == 0 ? ["https"] : permission.Schemes;
        if (!schemes.Contains(uri.Scheme, StringComparer.Ordinal))
            problem = $"The plugin allows only {string.Join(" or ", schemes)} for this endpoint.";
        else if (permission.Ports.Count > 0 && !permission.Ports.Contains(uri.Port))
            problem = $"The plugin allows only the ports {string.Join(", ", permission.Ports)} for this endpoint.";
        else if (uri.UserInfo.Length > 0) problem = "The address must not contain a user name or password (enter credentials separately).";
        else if (uri.Query.Length > 0 || uri.Fragment.Length > 0) problem = "The address must not contain a query or fragment.";
        if (problem is not null) return null;
        var path = uri.AbsolutePath.TrimEnd('/');
        return $"{uri.Scheme}://{NormalizeHost(uri)}:{uri.Port.ToString(CultureInfo.InvariantCulture)}{path}";
    }

    /// <summary>True when the stored address of an endpoint is still allowed by its (possibly updated) declaration.</summary>
    public static bool EndpointAddressAllowed(PluginNetworkPermission permission, string? address) =>
        !string.IsNullOrEmpty(address) && NormalizeEndpointAddress(permission, address, out _) == address;

    /// <summary>True when the URI goes to the scheme, host and port of an endpoint's granted address.</summary>
    public static bool MatchesEndpoint(string address, Uri uri)
    {
        if (!uri.IsAbsoluteUri || !Uri.TryCreate(address, UriKind.Absolute, out var granted)) return false;
        return string.Equals(uri.Scheme, granted.Scheme, StringComparison.OrdinalIgnoreCase) && uri.Port == granted.Port
               && string.Equals(NormalizeHost(uri), NormalizeHost(granted), StringComparison.Ordinal);
    }

    /// <summary>The host of a URI as permissions compare it: lower-case IDN form without a trailing dot; IPv6 in brackets.</summary>
    public static string NormalizeHost(Uri uri) => uri.HostNameType switch
    {
        UriHostNameType.IPv6 => "[" + uri.Host.Trim('[', ']').ToLowerInvariant() + "]",
        UriHostNameType.IPv4 => uri.Host,
        _ => uri.IdnHost.TrimEnd('.').ToLowerInvariant(),
    };

    /// <summary>Validates the declarations; returns human-readable problems.</summary>
    public static IReadOnlyList<string> Validate(PluginPermissionDeclarations permissions)
    {
        var errors = new List<string>();
        if (permissions.Network.Count > MaxNetwork) errors.Add($"permissions.network lists more than {MaxNetwork} hosts.");
        if (permissions.Credentials.Count > MaxCredentials) errors.Add($"permissions.credentials lists more than {MaxCredentials} credentials.");
        if (permissions.Capabilities.Count > MaxCapabilities) errors.Add($"permissions.capabilities lists more than {MaxCapabilities} capabilities.");
        var hosts = new HashSet<string>(StringComparer.Ordinal);
        var endpoints = new HashSet<string>(StringComparer.Ordinal);
        foreach (var network in permissions.Network)
        {
            if (network.Host is not null && network.Endpoint is not null)
                errors.Add($"permissions.network[] sets both host '{Clip(network.Host)}' and endpoint '{Clip(network.Endpoint)}': set one of them.");
            else if (network.Endpoint is { } endpoint)
            {
                if (endpoint.Length > 64 || !NamePattern().IsMatch(endpoint))
                    errors.Add($"permissions.network[].endpoint '{Clip(endpoint)}' must be 1-64 lower-case letters and digits separated by '.' or '-'.");
                else if (!endpoints.Add(endpoint)) errors.Add($"permissions.network lists the endpoint '{endpoint}' twice.");
                if (network.DisplayName is { Length: > 100 }) errors.Add("permissions.network[].displayName is limited to 100 characters.");
                if (network.ExampleAddress is { Length: > 200 }) errors.Add("permissions.network[].exampleAddress is limited to 200 characters.");
            }
            else if (network.Host is null || !IsValidHostPattern(network.Host))
                errors.Add($"permissions.network[].host '{Clip(network.Host)}' must be a lower-case host name, '*.domain' (at least two labels after '*.'), an IPv4 address or a bracketed IPv6 address.");
            else if (!hosts.Add(network.Host)) errors.Add($"permissions.network lists the host '{network.Host}' twice.");
            if (network.Schemes.Count == 0 || network.Schemes.Any(s => s is not ("https" or "http")) || network.Schemes.Distinct(StringComparer.Ordinal).Count() != network.Schemes.Count)
                errors.Add("permissions.network[].schemes must list 'https' and/or 'http' (once each).");
            if (network.Ports.Count > 10 || network.Ports.Any(p => p is < 1 or > 65535))
                errors.Add("permissions.network[].ports must list at most 10 ports from 1 to 65535.");
            CheckPurpose(network.Purpose, "permissions.network[].purpose", errors);
        }
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var credential in permissions.Credentials)
        {
            if (credential.Name is null || credential.Name.Length > 64 || !NamePattern().IsMatch(credential.Name))
                errors.Add($"permissions.credentials[].name '{Clip(credential.Name)}' must be 1-64 lower-case letters and digits separated by '.' or '-'.");
            else if (!names.Add(credential.Name)) errors.Add($"permissions.credentials lists the credential '{credential.Name}' twice.");
            if (string.IsNullOrWhiteSpace(credential.DisplayName) || credential.DisplayName.Length > 100)
                errors.Add("permissions.credentials[].displayName is required (at most 100 characters).");
            CheckPurpose(credential.Purpose, "permissions.credentials[].purpose", errors);
        }
        var capabilities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var capability in permissions.Capabilities)
        {
            if (capability.Name is null || !IsKnownOrCustomCapability(capability.Name))
                errors.Add($"Unknown sensitive capability '{Clip(capability.Name)}' (known: {string.Join(", ", PluginSensitiveCapabilities.All)}; custom names start with 'x-').");
            else if (!capabilities.Add(capability.Name)) errors.Add($"permissions.capabilities lists '{capability.Name}' twice.");
            CheckPurpose(capability.Purpose, "permissions.capabilities[].purpose", errors);
        }
        return errors;
    }

    /// <summary>A known sensitive capability or a custom <c>x-&lt;vendor&gt;.&lt;name&gt;</c> one.</summary>
    public static bool IsKnownOrCustomCapability(string name) =>
        PluginSensitiveCapabilities.All.Contains(name) || (name.Length <= 80 && CustomCapabilityPattern().IsMatch(name));

    /// <summary>An exact host, <c>*.domain</c> with at least two labels after the wildcard, an IPv4 address or a bracketed IPv6 address.</summary>
    public static bool IsValidHostPattern(string host)
    {
        if (host.Length is 0 or > 253) return false;
        if (host.StartsWith('[') && host.EndsWith(']'))
            return IPAddress.TryParse(host[1..^1], out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6 && host == host.ToLowerInvariant();
        if (Ipv4Pattern().IsMatch(host)) return IPAddress.TryParse(host, out _);
        var name = host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;
        if (!HostPattern().IsMatch(name)) return false;
        return !host.StartsWith("*.", StringComparison.Ordinal) || name.Contains('.', StringComparison.Ordinal);
    }

    private static void CheckPurpose(string? purpose, string field, List<string> errors)
    {
        if (purpose is { Length: > MaxPurposeLength }) errors.Add($"{field} is limited to {MaxPurposeLength} characters.");
    }

    private static string Clip(string? value) => value is null ? "" : value.Length > 60 ? value[..60] : value;

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex NamePattern();

    [GeneratedRegex("^x-[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex CustomCapabilityPattern();

    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*$")]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"^\d{1,3}(\.\d{1,3}){3}$")]
    private static partial Regex Ipv4Pattern();
}
