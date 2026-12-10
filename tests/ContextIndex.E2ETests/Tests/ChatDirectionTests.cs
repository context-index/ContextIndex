// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Text direction of chat answers in the Arabic interface, measured in the browser: an English answer reads left-to-right (the final period
/// at the right end, list markers on the left), an Arabic answer right-to-left (also a sentence that starts with a Latin name), code blocks
/// left-to-right; the question and the conversation's title follow their own words.
/// </summary>
public sealed class ChatDirectionTests(ChatServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatServerFixture>(fixture, playwright), IClassFixture<ChatServerFixture>
{
    /// <summary>The horizontal centres of an element's first and last visible character, and of the element.</summary>
    private const string Ends = """
        element => {
            const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
            const chars = [];
            for (let node = walker.nextNode(); node; node = walker.nextNode())
                for (let i = 0; i < node.length; i++)
                    if (node.data[i].trim()) chars.push([node, i]);
            const centre = ([node, i]) => { const r = document.createRange(); r.setStart(node, i); r.setEnd(node, i + 1); const b = r.getBoundingClientRect(); return b.left + b.width / 2; };
            const box = element.getBoundingClientRect();
            return [centre(chars[0]), centre(chars[chars.length - 1]), box.left + box.width / 2];
        }
        """;

    /// <summary>
    /// Asks in the open conversation and returns the body of the new answer once it is complete. The answer is taken by its position, not as
    /// the last one: until the new answer is on the page, the last answer is the previous one, already complete, and the measurements ran
    /// on it or on the new one while it was still streaming.
    /// </summary>
    private async Task<ILocator> AskAsync(string question)
    {
        var answers = Page.GetByTestId("chat-answer");
        var before = await answers.CountAsync();
        await Page.GetByTestId("chat-input").FillAsync(question);
        await Expect(Page.GetByTestId("chat-send")).ToBeEnabledAsync();
        await Page.GetByTestId("chat-input").PressAsync("Enter");
        await Expect(answers).ToHaveCountAsync(before + 1, new() { Timeout = 30_000 });
        var answer = answers.Nth(before);
        await Expect(answer).ToHaveAttributeAsync("data-status", "complete", new() { Timeout = 30_000 });
        return answer.GetByTestId("chat-answer-body");
    }

    [Fact]
    public async Task In_the_arabic_interface_every_answer_reads_in_its_own_direction()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/culture/set?culture=ar&returnUrl=%2Fchat");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");

        // English, in a general chat: the sentence starts on the left and its period ends it on the right.
        var english = (await AskAsync("Close it.")).Locator("p").First;
        await Expect(english).ToHaveTextAsync("This is a general answer from model knowledge about: Close it.");
        var ends = await english.EvaluateAsync<double[]>(Ends);
        Assert.True(ends[0] < ends[1] && ends[0] < ends[2], $"The English paragraph does not read left-to-right: {string.Join(", ", ends)}");

        // The English question and the conversation's title read left-to-right too (the period after the words).
        foreach (var text in (ILocator[])[Page.GetByTestId("chat-question").Last.Locator("p"), Page.GetByTestId("chat-title")])
        {
            await Expect(text).ToHaveTextAsync("Close it.");
            await Expect(text).ToHaveCSSAsync("direction", "ltr");
        }

        // Arabic: right-to-left, in the paragraphs (also one that starts with a Latin name) and in a list item that starts with code
        // (marker and code on the right). The question starts with a Latin name too.
        var arabic = await AskAsync("ContextIndex أجب بالعربية الآن");
        await Expect(Page.GetByTestId("chat-question").Last.Locator("p")).ToHaveCSSAsync("direction", "rtl");
        foreach (var index in (int[])[0, 1])
        {
            ends = await arabic.Locator("p").Nth(index).EvaluateAsync<double[]>(Ends);
            Assert.True(ends[0] > ends[1] && ends[0] > ends[2], $"Arabic paragraph {index} does not read right-to-left: {string.Join(", ", ends)}");
        }
        await Expect(arabic.Locator("p").Nth(1)).ToContainTextAsync("ContextIndex يقوم");
        await Expect(arabic.Locator("ul")).ToHaveCSSAsync("direction", "rtl");
        ends = await arabic.Locator("li").First.EvaluateAsync<double[]>(Ends);
        Assert.True(ends[0] > ends[1], $"The Arabic list item does not read right-to-left: {string.Join(", ", ends)}");

        // A list and a code block from the project sources, in English.
        await Page.GetByTestId("chat-toggle-projects").ClickAsync();
        // The question goes to the projects only once the server has switched the mode.
        await Expect(Page.GetByTestId("chat-toggle-projects")).ToHaveAttributeAsync("aria-pressed", "true");
        var sources = await AskAsync("How is an order closed?");
        await Expect(sources.Locator("ul").First).ToHaveCSSAsync("direction", "ltr");
        ends = await sources.Locator("li").First.EvaluateAsync<double[]>(Ends);
        Assert.True(ends[0] < ends[1], $"The English list item does not read left-to-right: {string.Join(", ", ends)}");
        await Expect(sources.Locator("pre").First).ToHaveCSSAsync("direction", "ltr");
        await AssertHealthyAsync();
    }
}
