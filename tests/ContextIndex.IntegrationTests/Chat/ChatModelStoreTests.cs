// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Offline installation: manually copied GGUF files are listed, verified and removed; names cannot escape the models folder.</summary>
public sealed class ChatModelStoreTests : IAsyncLifetime
{
    private readonly ChatTestFactory factory = new();

    public async ValueTask InitializeAsync() => await factory.EnsureAdminAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Manually_copied_models_are_listed_verified_and_deleted()
    {
        var store = factory.Services.GetRequiredService<ChatModelStore>();
        var downloads = factory.Services.GetRequiredService<ChatModelDownloadService>();
        var folder = Path.Combine(store.ModelsDirectory, "My-Manual Model");
        Directory.CreateDirectory(folder);
        var bytes = new byte[4096];
        "GGUF"u8.CopyTo(bytes);
        await File.WriteAllBytesAsync(Path.Combine(folder, "custom-q4.gguf"), bytes, TestContext.Current.CancellationToken);
        // Leftovers of downloads and hidden folders are not models.
        Directory.CreateDirectory(Path.Combine(store.ModelsDirectory, ".downloads", "x"));

        var model = Assert.Single(store.List());
        Assert.Equal("My-Manual Model", model.Id);
        Assert.Equal(ChatModelSources.Manual, model.Source);
        Assert.False(model.Verified);
        Assert.NotNull(store.Find("My-Manual Model"));
        foreach (var bad in new[] { "../My-Manual Model", "..", ".downloads", "My-Manual Model/../x", "C:\\x", "/etc" })
            Assert.Null(store.Find(bad));

        var (valid, message) = await downloads.VerifyAsync(model.Id, "admin", null, TestContext.Current.CancellationToken);
        Assert.True(valid);
        Assert.Contains("cannot be verified against a known checksum", message, StringComparison.Ordinal);

        var local = factory.Services.GetServices<ContextIndex.Modules.Chat.Runtime.IChatBackend>().Single(b => b.Provider == "local");
        var options = await local.ListModelsAsync(new ContextIndex.Modules.Chat.ChatSettings(), TestContext.Current.CancellationToken);
        Assert.Contains(options, o => o.Ref == "local:My-Manual Model" && o.Message is not null);

        Assert.True(await downloads.DeleteModelAsync(model.Id, "admin", null));
        Assert.False(Directory.Exists(folder));
        Assert.Empty(store.List());
    }
}
