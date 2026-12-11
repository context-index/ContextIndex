// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Setup;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace ContextIndex.Web.Security;

/// <summary>
/// Shows the first-run setup token while no user exists: once the server listens (a new token, or after the in-process restart of the
/// first-run database choice the token this process already showed) and whenever the setup page requests a new one. The token goes to
/// the console banner and the log, never to a web page. Issuing is audited (<c>setup.token-issued</c>, without the value).
/// </summary>
public sealed class SetupTokenAnnouncer(
    ISetupTokenStore store,
    IServiceScopeFactory scopes,
    IServer server,
    ContextIndexOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<SetupTokenAnnouncer> logger) : IHostedService
{
    /// <summary>Requests for a new token from the setup page: at most one per minute.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(1);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Synchronously while the host starts: the token exists before the host reports that it has started (tests issue their own afterwards).
        lifetime.ApplicationStarted.Register(() => AnnounceAtStartAsync().GetAwaiter().GetResult());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task AnnounceAtStartAsync()
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync(lifetime.ApplicationStopping)) return;
            var token = (store as SetupTokenFile)?.ReusableFromThisProcess();
            if (token is null)
            {
                token = store.Issue();
                await AuditAsync(scope.ServiceProvider, "issued at server start; channel=system");
            }
            SetupTokenBanner.Show(token, SetupUrl(null), logger, Console.Out, SetupTokenBanner.ConsoleSupportsColors());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError(ex, "The first-run setup token could not be issued. Run 'contextindex setup-token --new' to issue one");
        }
    }

    /// <summary>Issues a new token for the setup page's request (refused within <see cref="MinimumInterval"/> of the last one).</summary>
    public async Task<bool> IssueOnRequestAsync(HttpContext http)
    {
        var state = store.GetState();
        if (state is { Exists: true, IssuedAt: { } issued } && DateTimeOffset.UtcNow - issued < MinimumInterval)
        {
            await http.RequestServices.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
            {
                Actor = "?", Action = "setup.token-issue-refused", Success = false,
                Details = "a new token was requested on the setup page less than a minute after the last one; channel=ui",
            });
            return false;
        }
        var token = store.Issue();
        await AuditAsync(http.RequestServices, (state.Exists ? "renewed" : "issued") + " on request of the setup page (previous token " +
                                               (state.Exists ? state.Expired ? "expired" : "replaced" : "none") + "); channel=ui");
        SetupTokenBanner.Show(token, SetupUrl(http), logger, Console.Out, SetupTokenBanner.ConsoleSupportsColors());
        return true;
    }

    private static Task AuditAsync(IServiceProvider services, string reason) =>
        services.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = "system", Action = "setup.token-issued", Details = reason + "; shown in the console and the log (the value is not recorded)",
        });

    /// <summary>The setup page's address: the public address, the requesting origin, or the first listening address.</summary>
    private string? SetupUrl(HttpContext? http)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicBaseUrl)) return options.PublicBaseUrl.TrimEnd('/') + "/account/setup";
        if (http is not null) return $"{http.Request.Scheme}://{http.Request.Host}/account/setup";
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        if (address is null) return null;
        return address.Replace("://0.0.0.0", "://localhost", StringComparison.Ordinal).Replace("://[::]", "://localhost", StringComparison.Ordinal)
            .Replace("://+", "://localhost", StringComparison.Ordinal).Replace("://*", "://localhost", StringComparison.Ordinal).TrimEnd('/') + "/account/setup";
    }
}
