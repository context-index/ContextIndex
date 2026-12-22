// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Images and files of the chat composer in a real browser: the dialog that names the plugin, picking, pasting and dropping with a test-only
/// attachment handler, and sending.
/// </summary>
public sealed class ChatAttachmentsTests(ChatAttachmentsTests.AttachmentServer fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatAttachmentsTests.AttachmentServer>(fixture, playwright), IClassFixture<ChatAttachmentsTests.AttachmentServer>
{
    public sealed class AttachmentServer : SeededServerFixture
    {
        /// <summary>The test plugin is installed.</summary>
        public static volatile bool Installed;

        protected override AppServerOptions Options => new()
        {
            ConfigureServices = services =>
            {
                services.AddSingleton<IChatBackend, FakeChatBackend>();
                services.AddSingleton<IExtensionPointResolver>(sp => new WithHandlers(sp.GetRequiredService<ExtensionPointHost>()));
            },
        };

        protected override async Task SeedAsync(AppServer app)
        {
            await base.SeedAsync(app);
            await ChatServerFixture.EnableAsync(app, true);
        }
    }

    private sealed class WithHandlers(ExtensionPointHost host) : IExtensionPointResolver
    {
        private static readonly Handler[] Handlers =
            [new(ChatAttachmentKinds.Image, ".png"), new(ChatAttachmentKinds.File, ".txt")];

        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => host.Resolve<T>(point, projectId);

        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension =>
            point == PluginExtensionPoints.ChatAttachments && AttachmentServer.Installed
                ? Handlers.OfType<T>().Select(h => new ActiveExtension<T>("e2e.attachments/" + h.Id, "e2e.attachments", "E2E attachments", "1.0.0", h)).ToList()
                : host.ResolveAll<T>(point);

        public void ReportFallback(string point, string key, string reason) => host.ReportFallback(point, key, reason);
    }

    private sealed class Handler(string kind, string extension) : IChatAttachmentHandler
    {
        public string Id => kind;
        public string DisplayName => "E2E " + kind;
        public string Kind => kind;
        public IReadOnlyList<string> Extensions => [extension];

        public Task<ChatAttachmentDecision> AcceptAsync(ChatAttachmentFile file, CancellationToken cancellationToken) => Task.FromResult(new ChatAttachmentDecision());

        public Task<ChatAttachmentInput> PrepareAsync(ChatAttachmentFile file, Func<CancellationToken, Task<string?>> extractTextAsync,
            CancellationToken cancellationToken) => Task.FromResult(new ChatAttachmentInput("attached"));
    }

    /// <summary>A file arriving on the clipboard or by drag and drop.</summary>
    private Task TransferAsync(string selector, string kind, string name, string type, byte[] content) => Page.EvaluateAsync(
        """
        ([selector, kind, name, type, bytes]) => {
            const data = new DataTransfer();
            data.items.add(new File([new Uint8Array(bytes)], name, { type }));
            const event = kind === "paste"
                ? new ClipboardEvent("paste", { clipboardData: data, bubbles: true, cancelable: true })
                : new DragEvent("drop", { dataTransfer: data, bubbles: true, cancelable: true });
            document.querySelector(selector).dispatchEvent(event);
        }
        """, new object[] { selector, kind, name, type, content.Select(b => (int)b).ToArray() });

    [Fact]
    public async Task Without_a_plugin_the_buttons_name_it_and_with_one_files_are_picked_pasted_dropped_and_sent()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];
        AttachmentServer.Installed = false;
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-add-image").ClickAsync();
        var dialog = Page.GetByTestId("chat-attachment-plugin-dialog");
        await Expect(dialog).ToContainTextAsync("Chat attachments");
        await Expect(dialog.GetByTestId("chat-attachment-store")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(dialog).ToBeHiddenAsync();

        AttachmentServer.Installed = true;
        await GotoAsync("/chat");
        var chips = Page.GetByTestId("chat-attachment");
        await Expect(Page.Locator("input[data-ci-attach=file]")).ToHaveCountAsync(1);
        await Page.Locator("input[data-ci-attach=file]").SetInputFilesAsync(
            new Microsoft.Playwright.FilePayload { Name = "notes.txt", MimeType = "text/plain", Buffer = "notes"u8.ToArray() });
        await Expect(chips).ToHaveCountAsync(1);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/chat/[0-9a-f-]{36}"));

        await TransferAsync("#chat-question", "paste", "pasted.png", "image/png", png);
        await Expect(chips).ToHaveCountAsync(2);
        await TransferAsync("[data-testid=chat-page]", "drop", "dropped.txt", "text/plain", "dropped"u8.ToArray());
        await Expect(chips).ToHaveCountAsync(3);
        await chips.Filter(new() { HasText = "dropped.txt" }).GetByTestId("chat-attachment-remove").ClickAsync();
        await Expect(chips).ToHaveCountAsync(2);

        await Page.GetByTestId("chat-input").FillAsync("What is in the files?");
        await Page.GetByTestId("chat-send").ClickAsync();
        await Expect(Page.GetByTestId("chat-answer").Last).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("chat-question-attachments")).ToContainTextAsync("notes.txt");
        await Expect(Page.GetByTestId("chat-question-attachments")).ToContainTextAsync("pasted.png");
        await Expect(chips).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }
}
