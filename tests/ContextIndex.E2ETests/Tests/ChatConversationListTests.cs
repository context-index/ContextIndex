// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A long conversation list (45 entries) in the chat sidebar: only the list scrolls, the footer (delete all, the retention note) stays below it
/// and never covers an entry, the last entry scrolls fully into view, and an entry's title ends with an ellipsis before its rename and
/// delete buttons - on the desktop, right to left in Arabic and in the phone's side sheet (390 px). The colours are design tokens only, so
/// the same layout holds in a plugin's dark theme.
/// </summary>
public sealed class ChatConversationListTests(ChatServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ChatServerFixture>(fixture, playwright), IClassFixture<ChatServerFixture>
{
    private const int Count = 45;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // The retention note shows only when an administrator turned on the automatic deletion (off by default).
        await ChatServerFixture.EnableAsync(Server, true, s => s with { RetentionDays = 90 });
        await Server.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            var users = sp.GetRequiredService<UserService>();
            var admin = (await users.ListAsync(AppServer.AdminScope, CancellationToken.None)).Single(u => u.UserName == AppServer.AdminUser);
            if (db.ChatConversations.Count(c => c.UserId == admin.Id) >= Count) return;
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < Count; i++)
            {
                db.ChatConversations.Add(new ChatConversation
                {
                    UserId = admin.Id,
                    Title = $"Explain async and await in C# with a long example, part {i + 1}",
                    CreatedAt = now.AddHours(-i * 20.0),
                    UpdatedAt = now.AddHours(-i * 20.0),
                });
            }
            await db.SaveChangesAsync();
        });
    }

    /// <summary>
    /// The geometry of the sidebar in <paramref name="root"/>: the footer lies below the list's scroll area, every point of the footer shows
    /// the footer and the centre of every entry inside the scroll area shows that entry (nothing is drawn over anything).
    /// </summary>
    private async Task AssertNothingOverlapsAsync(string root, string where)
    {
        var result = await Page.EvaluateAsync<JsonElement>("""
            root => {
                const side = document.querySelector(root);
                const list = side.querySelector('.ci-chat-history');
                const foot = side.querySelector('[data-testid=chat-sidebar-foot]');
                const l = list.getBoundingClientRect(), f = foot.getBoundingClientRect();
                const problems = [];
                if (f.top < l.bottom - 0.5) problems.push(`footer top ${f.top} above the list bottom ${l.bottom}`);
                if (!(list.scrollHeight > list.clientHeight)) problems.push('the list does not scroll');
                const inside = (el, x, y) => { const hit = document.elementFromPoint(x, y); return !!hit && el.contains(hit); };
                for (const part of foot.querySelectorAll('button, p')) {
                    const r = part.getBoundingClientRect();
                    for (const x of [r.left + 4, (r.left + r.right) / 2, r.right - 4])
                        if (!inside(foot, x, (r.top + r.bottom) / 2)) problems.push(`footer covered at ${x}: ${document.elementFromPoint(x, (r.top + r.bottom) / 2)?.outerHTML.slice(0, 80)}`);
                }
                let visible = 0;
                for (const item of side.querySelectorAll('[data-testid=chat-conversation]')) {
                    const r = item.getBoundingClientRect();
                    const y = (r.top + r.bottom) / 2;
                    if (y <= l.top + 1 || y >= l.bottom - 1) continue;
                    visible++;
                    if (r.bottom > f.top + 0.5 && r.top < f.bottom - 0.5 && y > f.top) problems.push(`entry ${item.dataset.conversationId} under the footer`);
                    if (!inside(item, (r.left + r.right) / 2, y)) problems.push(`entry covered: ${document.elementFromPoint((r.left + r.right) / 2, y)?.outerHTML.slice(0, 80)}`);
                }
                if (visible === 0) problems.push('no entry visible');
                return { problems, visible };
            }
            """, root);
        var problems = result.GetProperty("problems").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.True(problems.Count == 0, where + ": " + string.Join("; ", problems));
    }

    /// <summary>Scrolls the list to its end: the last entry is fully inside the scroll area, above the footer, and not covered.</summary>
    private async Task AssertLastEntryReachableAsync(string root, string where)
    {
        var problems = await Page.EvaluateAsync<string[]>("""
            async root => {
                const side = document.querySelector(root);
                const list = side.querySelector('.ci-chat-history');
                const foot = side.querySelector('[data-testid=chat-sidebar-foot]');
                const items = side.querySelectorAll('[data-testid=chat-conversation]');
                const last = items[items.length - 1];
                list.scrollTop = list.scrollHeight;
                await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
                const l = list.getBoundingClientRect(), f = foot.getBoundingClientRect(), r = last.getBoundingClientRect();
                const problems = [];
                if (r.top < l.top - 0.5 || r.bottom > l.bottom + 0.5) problems.push(`last entry ${r.top}-${r.bottom} outside the list ${l.top}-${l.bottom}`);
                if (r.bottom > f.top + 0.5) problems.push(`last entry bottom ${r.bottom} below the footer top ${f.top}`);
                const hit = document.elementFromPoint((r.left + r.right) / 2, (r.top + r.bottom) / 2);
                if (!hit || !last.contains(hit)) problems.push('last entry covered');
                return problems;
            }
            """, root);
        Assert.True(problems.Length == 0, where + ": " + string.Join("; ", problems));
    }

    /// <summary>Hovering an entry shows its buttons after the title, which ends with an ellipsis (it is never drawn under them).</summary>
    private async Task AssertTitleEndsBeforeTheButtonsAsync(ILocator entry, string where)
    {
        await entry.HoverAsync();
        await Expect(entry.GetByTestId("chat-delete")).ToBeVisibleAsync();
        var result = await entry.EvaluateAsync<JsonElement>("""
            item => {
                const title = item.querySelector('.ci-chat-conversation-title').getBoundingClientRect();
                const actions = item.querySelector('.ci-chat-conversation-actions').getBoundingClientRect();
                const span = item.querySelector('.ci-chat-conversation-title');
                const overlap = Math.min(title.right, actions.right) - Math.max(title.left, actions.left);
                return { overlap, truncated: span.scrollWidth > span.clientWidth, opacity: getComputedStyle(item.querySelector('.ci-chat-conversation-actions')).opacity };
            }
            """);
        Assert.True(result.GetProperty("overlap").GetDouble() <= 0.5, $"{where}: the title runs {result.GetProperty("overlap").GetDouble()} px under the buttons");
        Assert.True(result.GetProperty("truncated").GetBoolean(), where + ": the long title is not cut with an ellipsis");
    }

    private async Task CheckAsync(string root, ILocator scope, string where)
    {
        await Expect(scope.GetByTestId("chat-conversation")).ToHaveCountAsync(Count);
        await Expect(scope.GetByTestId("chat-delete-all")).ToBeVisibleAsync();
        await Expect(scope.Locator(".ci-chat-retention")).ToBeVisibleAsync();
        await AssertNothingOverlapsAsync(root, where + ", top");
        // Half way down (where the owner saw the footer drawn over the entries) and at the end.
        await Page.EvaluateAsync("root => { const l = document.querySelector(root).querySelector('.ci-chat-history'); l.scrollTop = l.scrollHeight / 2; }", root);
        await AssertNothingOverlapsAsync(root, where + ", middle");
        await AssertLastEntryReachableAsync(root, where);
        await AssertNothingOverlapsAsync(root, where + ", end");
        await AssertTitleEndsBeforeTheButtonsAsync(scope.GetByTestId("chat-conversation").Last, where);
    }

    [Fact]
    public async Task A_long_list_scrolls_under_nothing_and_the_footer_stays_below_it()
    {
        await Page.SetViewportSizeAsync(1440, 900);
        await GotoAsync("/chat");
        await CheckAsync("[data-testid=chat-conversations]", Page.GetByTestId("chat-conversations"), "desktop");

        // Right to left (Arabic): the same, mirrored.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await CheckAsync("[data-testid=chat-conversations]", Page.GetByTestId("chat-conversations"), "Arabic");
        await SwitchLanguageAsync("en");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task On_a_phone_the_side_sheet_keeps_the_footer_below_the_list()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await GotoAsync("/chat");
        await Page.GetByTestId("chat-sidebar-toggle").ClickAsync();
        var sheet = Page.GetByTestId("chat-sidebar-drawer");
        await Expect(sheet).ToBeVisibleAsync();
        await CheckAsync("[data-testid=chat-sidebar-drawer]", sheet, "phone");
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The chat page scrolls horizontally at 390 px.");
        await AssertHealthyAsync();
    }
}
