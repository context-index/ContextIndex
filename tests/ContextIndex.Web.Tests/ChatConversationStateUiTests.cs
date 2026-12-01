// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared.Chat;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The answer states of the conversation list (<see cref="ChatConversationState"/>): generating (animated dots), waiting for a free slot with
/// its position, an unseen answer (accent dot), and unseen failed, interrupted and stopped answers - each with a tooltip and the same text
/// for screen readers, in the UI language; and which state a conversation shows (a running answer first, nothing for the open one).
/// </summary>
public sealed class ChatConversationStateUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ChatConversationStateUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private IRenderedComponent<ChatConversationState> Render(string? kind, int? position = null) =>
        context.Render<ChatConversationState>(p => p.Add(c => c.Kind, kind).Add(c => c.QueuePosition, position));

    [Theory]
    [InlineData(ChatConversationStates.Generating, null, "Answering…", ".ci-typing")]
    [InlineData(ChatConversationStates.Queued, 2, "Waiting for a free slot (position 2)", "svg.ci-icon")]
    [InlineData(ChatConversationStates.Unseen, null, "New answer", ".ci-chat-conv-dot")]
    [InlineData(ChatConversationStates.Failed, null, "Answer failed", "svg.ci-icon")]
    [InlineData(ChatConversationStates.Interrupted, null, "Answer interrupted", "svg.ci-icon")]
    [InlineData(ChatConversationStates.Stopped, null, "Stopped", "svg.ci-icon")]
    public void Each_state_has_its_icon_a_tooltip_and_the_same_text_for_screen_readers(string kind, int? position, string text, string icon)
    {
        var cut = Render(kind, position);
        var state = cut.Find("[data-testid=chat-conversation-state]");
        Assert.Equal(kind, state.GetAttribute("data-state"));
        Assert.Contains("is-" + kind, state.ClassList);
        Assert.Equal(text, state.GetAttribute("title"));
        var spoken = cut.Find("[data-testid=chat-conversation-state-text]");
        Assert.Equal(text, spoken.TextContent);
        Assert.Contains("visually-hidden", spoken.ClassList);
        // The picture is decorative: the words carry the meaning (never color or shape alone).
        var picture = cut.Find(icon);
        Assert.True(picture.GetAttribute("aria-hidden") == "true", "the icon is hidden from assistive technology");
    }

    [Fact]
    public void The_failed_interrupted_and_stopped_icons_differ_from_the_unseen_dot()
    {
        var failed = Render(ChatConversationStates.Failed).Markup;
        var stopped = Render(ChatConversationStates.Stopped).Markup;
        var unseen = Render(ChatConversationStates.Unseen).Markup;
        Assert.NotEqual(PathOf(failed), PathOf(stopped));
        Assert.DoesNotContain("<svg", unseen, StringComparison.Ordinal);
        Assert.Contains("ci-chat-conv-dot", unseen, StringComparison.Ordinal);
    }

    private static string PathOf(string markup)
    {
        var start = markup.IndexOf(" d=\"", StringComparison.Ordinal);
        return markup[start..markup.IndexOf('"', start + 4)];
    }

    [Fact]
    public void Nothing_is_rendered_without_a_state()
    {
        Assert.Empty(Render(null).FindAll("[data-testid=chat-conversation-state]"));
    }

    [Fact]
    public void The_texts_follow_the_ui_language()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
        Assert.Equal("Wartet auf einen freien Platz (Position 3)", Render(ChatConversationStates.Queued, 3).Find("[data-testid=chat-conversation-state]").GetAttribute("title"));
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        Assert.Equal("إجابة جديدة", Render(ChatConversationStates.Unseen).Find("[data-testid=chat-conversation-state-text]").TextContent);
    }

    private static ChatConversationSummary Summary(bool unseen = false, string? last = ChatMessageStatus.Complete, bool generating = false) =>
        new(Guid.NewGuid(), "A conversation", null, ChatScopeModes.All, [], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 2)
        {
            Unseen = unseen, LastAnswerStatus = last, Generating = generating, LastAnswerAt = last is null ? null : DateTimeOffset.UtcNow,
        };

    [Fact]
    public void A_conversation_shows_its_running_answer_first_and_otherwise_its_unseen_result()
    {
        var conversation = Summary(unseen: true);
        Assert.Equal(ChatConversationStates.Generating,
            ChatConversationState.KindOf(conversation, new ChatAnswerActivity(conversation.Id, ChatAnswerPhases.Generating), open: false));
        Assert.Equal(ChatConversationStates.Generating,
            ChatConversationState.KindOf(conversation, new ChatAnswerActivity(conversation.Id, ChatAnswerPhases.Preparing), open: true));
        Assert.Equal(ChatConversationStates.Queued,
            ChatConversationState.KindOf(conversation, new ChatAnswerActivity(conversation.Id, ChatAnswerPhases.Queued, 1), open: false));
        // An answer the server reports as running (an API request) is shown as answering as well.
        Assert.Equal(ChatConversationStates.Generating, ChatConversationState.KindOf(Summary(generating: true), null, open: false));

        Assert.Equal(ChatConversationStates.Unseen, ChatConversationState.KindOf(conversation, null, open: false));
        Assert.Equal(ChatConversationStates.Unseen, ChatConversationState.KindOf(Summary(unseen: true, last: ChatMessageStatus.Consent), null, open: false));
        Assert.Equal(ChatConversationStates.Failed, ChatConversationState.KindOf(Summary(unseen: true, last: ChatMessageStatus.Error), null, open: false));
        Assert.Equal(ChatConversationStates.Interrupted, ChatConversationState.KindOf(Summary(unseen: true, last: ChatMessageStatus.Interrupted), null, open: false));
        Assert.Equal(ChatConversationStates.Stopped, ChatConversationState.KindOf(Summary(unseen: true, last: ChatMessageStatus.Stopped), null, open: false));
        // Seen, or open right now: nothing.
        Assert.Null(ChatConversationState.KindOf(Summary(unseen: false), null, open: false));
        Assert.Null(ChatConversationState.KindOf(conversation, null, open: true));
        Assert.Null(ChatConversationState.KindOf(Summary(unseen: false, last: ChatMessageStatus.Error), null, open: false));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
