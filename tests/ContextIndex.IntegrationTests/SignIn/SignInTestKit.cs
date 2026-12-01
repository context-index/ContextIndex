// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.SignIn;

/// <summary>Helpers of the sign-in method tests: scopes, policies, authenticator apps and the two steps of a sign-in over HTTP.</summary>
internal static class SignInTestKit
{
    /// <summary>A confirmation of identity that is always valid in tests (a sign-in a moment ago).</summary>
    public static SignInProof Proof => new(null, DateTimeOffset.UtcNow);

    public static async Task<AccessScope> ScopeAsync(WebTestFactory factory, string userId)
    {
        using var scope = factory.Services.CreateScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!;
        var isAdmin = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().IsInRoleAsync(user, Roles.Administrator);
        return new AccessScope { IsAuthenticated = true, UserId = userId, DisplayName = user.UserName!, IsAdministrator = isAdmin, CanManageAll = isAdmin, Channel = "test" };
    }

    public static async Task SetPolicyAsync(WebTestFactory factory, Action<SignInPolicy> change)
    {
        var store = factory.Services.GetRequiredService<SignInPolicyStore>();
        var policy = (await store.GetAsync()).Clone();
        change(policy);
        await store.SaveAsync(policy, "test", null);
    }

    /// <summary>Adds an authenticator app confirmed with the code of the previous step (so the current step's code still signs in). Returns the key.</summary>
    public static async Task<string> AddAuthenticatorAsync(WebTestFactory factory, string userId, string name = "Phone")
    {
        var scope = await ScopeAsync(factory, userId);
        using var services = factory.Services.CreateScope();
        var methods = services.ServiceProvider.GetRequiredService<SignInMethodService>();
        var setup = await methods.StartAuthenticatorAsync(scope, CancellationToken.None);
        await methods.AddAuthenticatorAsync(scope, Proof, name, AuthenticatorApp.Code(setup.Key, DateTimeOffset.UtcNow.AddSeconds(-30)), CancellationToken.None);
        return setup.Key;
    }

    public static HttpClient Client(WebTestFactory factory, string address = "203.0.113.10") => factory.CreateClientFrom(address);

    /// <summary>Posts the password form; returns the redirect target.</summary>
    public static async Task<string> PasswordAsync(HttpClient client, string userName, string password)
    {
        var response = await WebTestFactory.PostLoginAsync(client, userName, password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }

    /// <summary>Posts a form of the second step page (with its antiforgery token); returns the redirect target.</summary>
    public static async Task<string> PostAsync(HttpClient client, string page, string action, Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = await WebTestFactory.AntiforgeryTokenAsync(client, page);
        var response = await client.PostAsync(action, new FormUrlEncodedContent(form));
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{action}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return response.Headers.Location!.ToString();
    }

    public static Task<string> SecondStepAsync(HttpClient client, string method, string code, string? methodId = null, bool remember = false)
    {
        var form = new Dictionary<string, string> { ["method"] = method, ["code"] = code };
        if (methodId is not null) form["methodId"] = methodId;
        if (remember) form["remember"] = "true";
        return PostAsync(client, "/account/two-factor", "/account/two-factor", form);
    }

    public static async Task<bool> SignedInAsync(HttpClient client)
    {
        var response = await client.GetAsync("/account/profile");
        return response.StatusCode == HttpStatusCode.OK;
    }

    public static async Task<List<AuditEvent>> AuditAsync(WebTestFactory factory, string? action = null)
    {
        using var scope = factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking();
        if (action is not null) query = query.Where(e => e.Action == action);
        return await query.OrderBy(e => e.Id).ToListAsync();
    }

    public static string? Query(string url, string name) =>
        Regex.Match(url, "[?&]" + Regex.Escape(name) + "=([^&]*)") is { Success: true } m ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
}
