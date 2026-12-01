// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Settings;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>
/// Embedding profile prefixes up to 256 characters are stored by PostgreSQL (migration EmbeddingPrefixLength; before it the columns held 64
/// characters, too short for the Qwen3-Embedding instruction and for prompts of models from Hugging Face). Longer prefixes are refused.
/// </summary>
public sealed class PostgresEmbeddingProfileTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [PostgresFact]
    public async Task Long_prefixes_are_stored_and_too_long_ones_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(database.AppliedMigrations, m => m.EndsWith("_EmbeddingPrefixLength", StringComparison.Ordinal));
        var qwen = ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)!;
        Assert.True(qwen.QueryPrefix.Length > 64);
        await using (var db = database.CreateDbContext())
        {
            var store = new EmbeddingProfileStore(db);
            var profile = ModelCatalog.CreateProfile(qwen, "qwen3", qwen.DisplayName);
            profile.PassagePrefix = new string('p', 256);
            await store.SaveAsync(profile, ct);
        }
        await using (var db = database.CreateDbContext())
        {
            var stored = (await new EmbeddingProfileStore(db).GetAsync("qwen3", ct))!;
            Assert.Equal(qwen.QueryPrefix, stored.QueryPrefix);
            Assert.Equal(256, stored.PassagePrefix!.Length);
            stored.QueryPrefix = new string('q', 257);
            var error = await Assert.ThrowsAsync<ArgumentException>(() => new EmbeddingProfileStore(db).SaveAsync(stored, ct));
            Assert.Equal(ServiceMessages.ProfilePrefixTooLong, error.Message);
        }
    }
}
