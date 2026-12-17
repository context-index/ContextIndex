// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Claims;
using System.Text;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.IntegrationTests.Extensions;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Attachments;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// A real local vision model reads a real attached image through the whole chat (opt-in: it needs the Qwen3-VL 2B catalog files and about 3 GB of
/// memory). CONTEXTINDEX_TEST_VISION_MODELS_DIR: a models folder with qwen3-vl-2b-instruct-q4km/(model and mmproj);
/// CONTEXTINDEX_TEST_VISION_IMAGE: a PNG that shows the number 4417; CONTEXTINDEX_TEST_VISION_CPU=1: without the GPU.
/// </summary>
public sealed class ChatVisionRealTests
{
    private const string Model = "local:qwen3-vl-2b-instruct-q4km";
    private static readonly string? Models = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_VISION_MODELS_DIR");
    private static readonly string? Image = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_VISION_IMAGE");
    private static readonly bool Cpu = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_VISION_CPU") == "1";

    private sealed class Images() : TestExtension("images"), IChatAttachmentHandler
    {
        public string Kind => ChatAttachmentKinds.Image;
        public IReadOnlyList<string> Extensions => [".png"];
        public Task<ChatAttachmentDecision> AcceptAsync(ChatAttachmentFile file, CancellationToken cancellationToken) => Task.FromResult(new ChatAttachmentDecision());
        public Task<ChatAttachmentInput> PrepareAsync(ChatAttachmentFile file, Func<CancellationToken, Task<string?>> extractTextAsync, CancellationToken cancellationToken) =>
            Task.FromResult(new ChatAttachmentInput(Images: [new ChatAttachmentImage(file.MediaType, file.Content.ToArray())]));
    }

    private sealed class Factory : ChatTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = Models };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.AddSingleton<FakeExtensionResolver>();
            services.AddSingleton<IExtensionPointResolver>(sp => sp.GetRequiredService<FakeExtensionResolver>());
        }
    }

    [Fact]
    public async Task A_local_vision_model_reads_the_attached_image()
    {
        Assert.SkipWhen(Models is null || Image is null, "Set CONTEXTINDEX_TEST_VISION_MODELS_DIR and CONTEXTINDEX_TEST_VISION_IMAGE.");
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var userId = await factory.CreateUserAsync("alice", Roles.Reader);
        await factory.ConfigureChatAsync(s => s with { DefaultModel = Model, ActiveModels = [Model], GenerationTimeoutSeconds = 900, GpuAcceleration = Cpu ? "off" : "auto" });
        factory.Services.GetRequiredService<FakeExtensionResolver>().Add(PluginExtensionPoints.ChatAttachments, new Images());

        using var scope = factory.Services.CreateScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ContextIndexClaims.AuthMethod, "cookie")], "test"));
        var alice = await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(principal, CancellationToken.None);
        var chat = scope.ServiceProvider.GetRequiredService<ChatService>();
        var conversation = (await chat.CreateAsync(alice, new CreateConversationRequest(), CancellationToken.None)).Conversation.Id;
        var attachments = scope.ServiceProvider.GetRequiredService<ChatAttachmentService>();
        await attachments.AddAsync(alice, conversation, "shapes.png", await File.ReadAllBytesAsync(Image!, TestContext.Current.CancellationToken), CancellationToken.None);

        var answer = new StringBuilder();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await foreach (var item in chat.AskAsync(alice, conversation,
                           new AskRequest { Question = "Which number is written in the image, and which two shapes and colours does it show?" }, CancellationToken.None))
        {
            if (item.Type == ChatStreamEventTypes.Token) answer.Append(item.Text);
            else if (item.Error is { Length: > 0 } error) TestContext.Current.TestOutputHelper!.WriteLine(item.Type + ": " + error);
        }
        TestContext.Current.TestOutputHelper!.WriteLine($"{watch.Elapsed.TotalSeconds:0} s: {answer}");
        Console.WriteLine($"VISION {watch.Elapsed.TotalSeconds:0} s: {answer}");
        Assert.Contains("4417", answer.ToString(), StringComparison.Ordinal);
    }
}
