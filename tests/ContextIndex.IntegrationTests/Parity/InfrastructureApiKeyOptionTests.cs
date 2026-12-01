// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Parity;

/// <summary>
/// ContextIndex:Api:AllowInfrastructureWithApiKeys=true lets admin keys change database infrastructure, and turning it on is recorded in the
/// audit log when the server starts.
/// </summary>
public sealed class InfrastructureApiKeyOptionTests(InfrastructureApiKeyOptionTests.Fixture fixture) : IClassFixture<InfrastructureApiKeyOptionTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminKey { get; private set; } = "";

        protected override IReadOnlyDictionary<string, string?> Settings =>
            new Dictionary<string, string?> { ["ContextIndex:Api:AllowInfrastructureWithApiKeys"] = "true" };

        public async ValueTask InitializeAsync() => AdminKey = await CreateScopedKeyAsync(await EnsureAdminAsync(), [ApiKeyScopes.Admin]);
    }

    [Fact]
    public async Task Admin_keys_change_infrastructure_when_the_server_allows_it_and_the_option_is_audited()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = fixture.CreateKeyClient(fixture.AdminKey);
        var saved = await admin.PutAsJsonAsync("/api/v1/admin/storage/defaults", new { defaultProvider = "sqlite" }, ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var scope = fixture.Services.CreateScope();
        var events = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .Where(e => e.Action == "settings.infrastructure-api-keys-changed").ToListAsync(ct);
        var entry = Assert.Single(events);
        Assert.Equal("AllowInfrastructureWithApiKeys: false → true (configuration, read at startup)", entry.Details);
    }
}
