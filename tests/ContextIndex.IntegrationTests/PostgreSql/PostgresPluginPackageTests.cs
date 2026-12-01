// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The plugin package tables on PostgreSQL: publisher keys, license files and protected values (migration and round trip).</summary>
public sealed class PostgresPluginPackageTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [PostgresFact]
    public async Task Publisher_keys_licenses_and_protected_values_are_migrated_and_stored()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(database.AppliedMigrations, m => m.EndsWith("_PluginPackages", StringComparison.Ordinal));
        var at = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        await using (var db = database.CreateDbContext())
        {
            db.PluginPublisherKeys.Add(new PluginPublisherKey
            {
                Name = "Acme", Fingerprint = new string('a', 64), PublicKey = "MFkw", Algorithm = "ECDSA-P256-SHA256", AddedBy = "admin", AddedAt = at,
            });
            db.PluginLicenses.Add(new PluginLicenseFile
            {
                PluginId = "acme.lines", Content = "{\"format\":\"contextindex-license\"}", Sha256 = new string('b', 64), LicenseId = "LIC-1", Licensee = "Example",
                ExpiresAt = at.AddDays(30), UploadedBy = "admin", UploadedAt = at,
            });
            db.PluginProtectedValues.Add(new PluginProtectedEntry { PluginId = "acme.lines", Key = "license.clock", Value = "AAAA", UpdatedAt = at });
            await db.SaveChangesAsync(ct);
        }
        await using var check = database.CreateDbContext();
        Assert.Equal("Acme", (await check.PluginPublisherKeys.SingleAsync(k => k.Fingerprint == new string('a', 64), ct)).Name);
        var license = await check.PluginLicenses.SingleAsync(l => l.PluginId == "acme.lines" && l.RemovedAt == null, ct);
        Assert.Equal(at.AddDays(30), license.ExpiresAt);
        Assert.Equal("AAAA", (await check.PluginProtectedValues.SingleAsync(v => v.PluginId == "acme.lines" && v.Key == "license.clock", ct)).Value);
        // The newest recorded time (clock-rollback evidence) is read by ordering timestamps: works on both providers.
        Assert.Equal(at, await check.PluginProtectedValues.OrderByDescending(v => v.UpdatedAt).Select(v => (DateTimeOffset?)v.UpdatedAt).FirstOrDefaultAsync(ct));
    }
}
