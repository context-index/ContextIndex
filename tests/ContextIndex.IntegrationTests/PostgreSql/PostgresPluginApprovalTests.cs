// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The plugin approval table on PostgreSQL: migration, round trip and the startup read used before services exist.</summary>
public sealed class PostgresPluginApprovalTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [PostgresFact]
    public async Task Plugin_approvals_are_migrated_stored_and_read_at_startup()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(database.AppliedMigrations, m => m.EndsWith("_PluginApprovals", StringComparison.Ordinal));
        var approvedAt = new DateTimeOffset(2026, 11, 18, 10, 30, 0, TimeSpan.Zero);
        await using (var db = database.CreateDbContext())
        {
            db.PluginApprovals.Add(new PluginApproval
            {
                PluginId = "sample-proto", DisplayName = "Protocol Buffers", Version = "1.0.0", AssemblyName = "ContextIndex.Samples.ProtoAnalyzer",
                RelativePath = "proto/ContextIndex.Samples.ProtoAnalyzer.dll", Sha256 = new string('a', 64), ManifestSha256 = new string('b', 64),
                Dependencies = [new PluginFile("proto/ContextIndex.Samples.ProtoAnalyzer.pdb", new string('c', 64), 42)],
                SizeBytes = 1234, ApprovedBy = "admin", ApprovedById = "1", ApprovedAt = approvedAt, Note = "reviewed",
            });
            db.PluginApprovals.Add(new PluginApproval
            {
                PluginId = "old", RelativePath = "old/Old.Plugin.dll", Sha256 = new string('d', 64), ManifestSha256 = new string('e', 64),
                ApprovedBy = "admin", RevokedAt = approvedAt.AddHours(1), RevokedBy = "admin",
            });
            await db.SaveChangesAsync(ct);
        }

        var root = Path.Combine(Path.GetTempPath(), "ci-pg-plugins-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var paths = new DataPaths(root);
            var effective = new EffectiveDatabase(DatabaseProvider.PostgreSql, database.ConnectionString!, "test", true);
            var approvals = PluginApprovalBootstrap.ReadApprovals(new PostgreSqlProviderModule(), effective, paths, NullLogger.Instance);
            var approval = Assert.Single(approvals);
            Assert.Equal("sample-proto", approval.PluginId);
            Assert.Equal(approvedAt, approval.ApprovedAt);
            Assert.Null(approval.RevokedAt);
            var dependency = Assert.Single(approval.Dependencies);
            Assert.Equal(42, dependency.SizeBytes);
            Assert.Equal(new string('c', 64), dependency.Sha256);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        await using var check = database.CreateDbContext();
        Assert.Equal(1, await check.PluginApprovals.CountAsync(a => a.RevokedAt != null, ct));
    }
}
