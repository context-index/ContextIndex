// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Text direction of chat answers: an answer's language is not the interface's, so every block of text follows its own direction (the chat
/// style sheets), lists and quotes carry it as <c>dir</c> for their markers and bar (<see cref="ChatMarkdown"/>), and code stays
/// left-to-right. The browser check is <c>ChatDirectionTests</c> of the end-to-end tests.
/// </summary>
public sealed class ChatAnswerDirectionTests
{
    private static readonly ChatMarkdownLabels Labels = new("Copy", "Copied", "Copy code", "Source", "Unverified citation");

    private static string Css(string file) => File.ReadAllText(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Components", "Shared", "Chat", file));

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
    public void Every_text_block_of_an_answer_follows_its_own_direction(string element)
    {
        var declarations = Declarations(Css("ChatAnswer.razor.css"), ".ci-chat-markdown ::deep " + element);
        Assert.Contains("unicode-bidi: plaintext", declarations, StringComparison.Ordinal);
        Assert.Contains("text-align: start", declarations, StringComparison.Ordinal);
    }

    [Fact]
    public void Code_stays_left_to_right_and_the_reasoning_and_source_titles_follow_their_text()
    {
        var answer = Css("ChatAnswer.razor.css");
        Assert.Contains("direction: ltr", Declarations(answer, ".ci-chat-markdown ::deep pre"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: isolate", Declarations(answer, ".ci-chat-markdown ::deep code"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: isolate", Declarations(answer, ".ci-chat-markdown ::deep .ci-cites"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: plaintext", Declarations(answer, ".ci-chat-reasoning-text"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: plaintext", Declarations(answer, ".ci-chat-source-name"), StringComparison.Ordinal);
        Assert.Contains("unicode-bidi: plaintext", Declarations(Css("ChatSources.razor.css"), ".ci-chat-web-title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("- `orders.cs` begins with: the order. [P1]", "<ul dir=\"ltr\">")]
    [InlineData("1. First step.", "<ol dir=\"ltr\">")]
    [InlineData("- `orders.cs` يبدأ بالطلب. [P1]", "<ul dir=\"rtl\">")]
    [InlineData("- [P1] الطلب مغلق.", "<ul dir=\"rtl\">")]
    [InlineData("> Quoted text.", "<blockquote dir=\"ltr\">")]
    [InlineData("> نص مقتبس.", "<blockquote dir=\"rtl\">")]
    [InlineData("- 42", "<ul>")]
    public void Lists_and_quotes_carry_the_direction_of_their_own_text(string markdown, string opening)
    {
        var html = ChatMarkdown.ToHtml(markdown, "/chat#src-0-", new Dictionary<string, string> { ["P1"] = "shop/a.cs:1" }, Labels);
        Assert.StartsWith(opening, html, StringComparison.Ordinal);
    }
}
