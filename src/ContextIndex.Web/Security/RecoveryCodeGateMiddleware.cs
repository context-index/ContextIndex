// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Claims;
using ContextIndex.Modules.Identity;

namespace ContextIndex.Web.Security;

/// <summary>
/// Browser sessions of local accounts that have to save recovery codes (new users, codes regenerated or credentials reset by an
/// administrator, accounts from before recovery codes) can only open the recovery codes page or sign out: other pages redirect there,
/// the HTTP API, MCP and the interactive circuit answer 403 for the session. API keys and OAuth tokens are not affected (they are not a
/// browser session; creating a key needs the UI).
/// </summary>
public sealed class RecoveryCodeGateMiddleware(RequestDelegate next, RecoveryCodeGate gate)
{
    public const string PagePath = "/account/recovery-codes";

    private static readonly string[] Allowed =
    [
        PagePath, "/account/logout", "/account/login", "/account/denied", "/culture", "/error", "/health", "/_framework", "/_content", "/css", "/js",
        "/lib", "/fonts", "/img", "/favicon",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        var user = context.User;
        if (!SessionSecurity.IsCookieSession(user) || user.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId
            || IsAllowed(context.Request) || !await gate.IsRequiredAsync(userId, context.RequestAborted))
        {
            await next(context);
            return;
        }
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/connect")
            || !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp"))
                await Results.Problem("Save your recovery codes first: sign in to the web interface and follow the instructions.",
                    statusCode: StatusCodes.Status403Forbidden, title: "Recovery codes required").ExecuteAsync(context);
            return;
        }
        var target = path.Value + context.Request.QueryString.Value;
        context.Response.Redirect(PagePath + "?returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(target)));
    }

    private static bool IsAllowed(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        if (Allowed.Any(a => path.Equals(a, StringComparison.OrdinalIgnoreCase) || path.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase))) return true;
        // Static files (style sheets, scripts, fonts, icons) of the recovery codes page.
        return HttpMethods.IsGet(request.Method) && Path.HasExtension(path) && !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase);
    }
}
