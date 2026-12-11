// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>
/// SSRF protection of webhook targets (docs/NOTIFICATIONS.md#security). A URL must be absolute https (http only when an
/// administrator allows it) without user info. Its host must resolve only to public addresses unless "allow internal webhook
/// targets" is on - which applies to system webhooks only: personal webhooks of users never reach internal addresses. Even then
/// unspecified, link-local (cloud metadata), multicast and broadcast addresses are refused. The check runs when a webhook is saved
/// and again before every request, and the connection itself only reaches allowed addresses (DNS rebinding cannot bypass it).
/// </summary>
public sealed class WebhookTargetGuard(bool allowInternalTargets, bool allowHttp, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
{
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve = resolver ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));

    /// <param name="personal">A user's personal webhook (<c>OwnerUserId</c> set): internal targets are never allowed for it.</param>
    public static WebhookTargetGuard For(WebhookPolicySettings policy, bool personal = false) => new(policy.AllowInternalTargets && !personal, policy.AllowHttp);

    /// <summary>True when a connection to the address is allowed by this policy.</summary>
    public bool IsAllowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (NetworkAddresses.IsNeverAllowed(address)) return false;
        return allowInternalTargets || NetworkAddresses.IsPublic(address);
    }

    /// <summary>Checks the form of a URL; returns the English error (a <see cref="ServiceMessages"/> template) or null.</summary>
    public string? CheckUrl(string? url, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(url) || url.Length > 2048 || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed)
            || parsed.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(parsed.UserInfo) || string.IsNullOrEmpty(parsed.Host))
            return ServiceMessages.NtfWebhookUrlInvalid;
        if (parsed.Scheme == "http" && !allowHttp) return ServiceMessages.NtfWebhookHttpNotAllowed;
        uri = parsed;
        return null;
    }

    /// <summary>Resolves the host and checks every address; returns the English error or null.</summary>
    public async Task<string?> CheckTargetAsync(Uri uri, CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        var host = uri.IdnHost.Trim('[', ']');
        if (IPAddress.TryParse(host, out var literal)) addresses = [literal];
        else
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                addresses = await resolve(host, timeout.Token);
            }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                return ServiceMessages.Format(ServiceMessages.NtfWebhookUnresolvable, uri.Host);
            }
        }
        if (addresses.Length == 0) return ServiceMessages.Format(ServiceMessages.NtfWebhookUnresolvable, uri.Host);
        // Every address must be allowed: a name that also resolves to an internal address could be steered there.
        return addresses.All(IsAllowed) ? null : ServiceMessages.Format(ServiceMessages.NtfWebhookTargetBlocked, uri.Host);
    }

    /// <summary>Scheme, host and port only (what the UI and the delivery log show; paths and queries often carry tokens).</summary>
    public static string Display(Uri uri) => uri.IsDefaultPort ? $"{uri.Scheme}://{uri.Host}" : $"{uri.Scheme}://{uri.Host}:{uri.Port}";
}
