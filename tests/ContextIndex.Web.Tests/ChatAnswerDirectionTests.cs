// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.Shared.Chat;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Text direction of chat answers: an answer's language is not the interface's, so every block of text carries the direction of its own words
/// as <c>dir</c> (<see cref="ChatMarkdown"/> with <see cref="TextDirection"/>), and code stays left-to-right. The browser check is
/// <c>ChatDirectionTests</c> of the end-to-end tests.
/// </summary>
public sealed class ChatAnswerDirectionTests : IAsyncDisposable
{
    private static readonly ChatMarkdownLabels Labels = new("Copy", "Copied", "Copy code", "Source", "Unverified citation");
    private readonly BunitContext context = TestHost.Create();

    private static string Css(string file) => File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Shared", "Chat", file));

    private static string Html(string markdown) =>
        ChatMarkdown.ToHtml(markdown, "/chat#src-0-", new Dictionary<string, string> { ["P1"] = "shop/a.cs:1" }, Labels);

    private static AngleSharp.Dom.IElement Body(string markdown) =>
        new AngleSharp.Html.Parser.HtmlParser().ParseDocument("<body>" + Html(markdown) + "</body>").Body!;

    /// <summary>The declarations of every rule whose selector list names the selector.</summary>
    private static string Declarations(string css, string selector) => string.Join(" ", Regex.Matches(Regex.Replace(css, @"/\*[\s\S]*?\*/", ""), @"([^{}]+)\{([^{}]*)\}")
        .Where(rule => rule.Groups[1].Value.Split(',').Any(s => s.Trim() == selector)).Select(rule => rule.Groups[2].Value));

    [Theory]
    [InlineData("p")]
    [InlineData("li")]
    [InlineData("h3")]
    [InlineData("h4")]
    [InlineData("h5")]
    [InlineData("h6")]
    [InlineData("blockquote")]
    [InlineData("th")]
    [InlineData("td")]
    public void Text_blocks_align_at_their_start_and_never_guess_by_the_first_letter(string element)
    {
        var declarations = Declarations(Css("ChatAnswer.razor.css"), ".ci-chat-markdown ::deep " + element);
        Assert.Contains("text-align: start", declarations, StringComparison.Ordinal);
        Assert.DoesNotContain("plaintext", declarations, StringComparison.Ordinal);
    }

    [Fact]
    public void Code_stays_left_to_right_and_citations_are_isolated()
    {
        var answer = Css("ChatAnswer.razor.css");
        Assert.Contains("direction: ltr", Declarations(answer, ".ci-chat-markdown ::deep pre"), StringComparison.Ordinal);
        Assert.Contains("direction: ltr", Declarations(answer, ".ci-chat-markdown ::deep code"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: isolate", Declarations(answer, ".ci-chat-markdown ::deep code"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: isolate", Declarations(answer, ".ci-chat-markdown ::deep .ci-cites"), StringComparison.Ordinal);
        Assert.DoesNotContain("unicode-bidi: plaintext;", answer + Css("ChatSources.razor.css"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ContextIndex يقوم بفهرسة الكود البرمجي في المشروع.", "p", "rtl")]
    [InlineData("استخدم الدالة getUserById في الملف UserService.", "p", "rtl")]
    [InlineData("Use the parameter from the URL.", "p", "ltr")]
    [InlineData("The Arabic word مرحبا means hello.", "p", "ltr")]
    [InlineData("`src/app.ts`: الملف الرئيسي", "p", "rtl")]
    [InlineData("**ContextIndex**\nيقوم بفهرسة [الملفات](https://example.org/a/long/path).", "p", "rtl")]
    [InlineData("## Docker في المشروع", "h4", "rtl")]
    [InlineData("- `orders.cs` begins with: the order. [P1]", "ul", "ltr")]
    [InlineData("1. First step.", "ol", "ltr")]
    [InlineData("- `orders.cs` يبدأ بالطلب. [P1]", "ul", "rtl")]
    [InlineData("- [P1] الطلب مغلق.", "ul", "rtl")]
    [InlineData("- Docker هو منصة.\n- Git هو أداة.", "ul", "rtl")]
    [InlineData("> Quoted text.", "blockquote", "ltr")]
    [InlineData("> Docker نص مقتبس.", "blockquote", "rtl")]
    [InlineData("> Docker نص مقتبس.", "blockquote > p", "rtl")]
    [InlineData("- Docker هو منصة.\n\n- The second item.", "li:last-child > p", "ltr")]
    [InlineData("| Docker هو منصة | The name |\n|---|---|\n| a | b |", "th:first-child", "rtl")]
    [InlineData("| Docker هو منصة | The name |\n|---|---|\n| a | b |", "th:last-child", "ltr")]
    [InlineData("| الاسم الكامل | الوصف |\n|---|---|\n| 1 | 2 |", "table", "rtl")]
    public void Every_text_block_carries_the_direction_of_most_of_its_words(string markdown, string selector, string direction) =>
        Assert.Equal(direction, Body(markdown).QuerySelector(selector)!.GetAttribute("dir"));

    [Theory]
    [InlineData("- 42", "ul")]
    [InlineData("`orders.cs`", "p")]
    [InlineData("| a | 2 |\n|---|---|\n| 3 | 4 |", "td")]
    public void A_block_without_words_keeps_the_surrounding_direction(string markdown, string selector) =>
        Assert.False(Body(markdown).QuerySelector(selector)!.HasAttribute("dir"));

    [Fact]
    public void An_item_of_a_tight_list_that_reads_the_other_way_wraps_its_text_and_keeps_the_markers_side()
    {
        var list = Body("- الطلب مغلق بعد الدفع ولا يمكن تعديله مرة أخرى في هذا النظام.\n- The order is closed. [P1]\n- [x] The task is done.").QuerySelector("ul")!;
        Assert.Equal("rtl", list.GetAttribute("dir"));
        var items = list.QuerySelectorAll("li");
        Assert.All(items, item => Assert.False(item.HasAttribute("dir")));
        Assert.Null(items[0].QuerySelector("span[dir]"));
        var other = items[1].QuerySelector("span[dir=ltr]")!;
        Assert.StartsWith("The order is closed.", other.TextContent, StringComparison.Ordinal);
        Assert.NotNull(other.QuerySelector(".ci-cites a"));
        // A task list's checkbox stays outside, at the list's side.
        Assert.Null(items[2].QuerySelector("span[dir] input"));
        Assert.NotNull(items[2].QuerySelector("input + span[dir=ltr]"));
    }

    [Fact]
    public void Code_blocks_get_no_direction_of_their_own_and_do_not_count()
    {
        var body = Body("> نص مقتبس.\n>\n> ```\n> one two three four five\n> ```");
        Assert.Equal("rtl", body.QuerySelector("blockquote")!.GetAttribute("dir"));
        Assert.Null(body.QuerySelector("pre[dir]"));
    }

    [Fact]
    public void The_reasoning_and_web_source_titles_follow_the_words_of_their_text()
    {
        var message = new ChatMessageView
        {
            Id = 1, Role = ChatRoles.Assistant, Content = "ok", Status = ChatMessageStatus.Complete, Model = "fake:echo",
            Reasoning = "Docker هو منصة للحاويات.",
        };
        var cut = context.Render<ChatAnswer>(p => p.Add(a => a.Message, message).Add(a => a.BasePath, "/chat/a"));
        Assert.Equal("rtl", cut.Find("[data-testid=chat-reasoning-text]").GetAttribute("dir"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
