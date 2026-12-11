// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Web.Components.Shared.Chat;
using Microsoft.AspNetCore.Components.Web;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The access request card: the assistant's turn (assistant mark), a labelled group that takes the focus, what would be read and which
/// projects, Allow (all or the chosen projects), Allow once, Cancel and Esc, the "no projects yet" variant without Allow, and the decided states
/// of the history.
/// </summary>
public sealed class ChatConsentUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public ChatConsentUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static ChatMessageView Request(ChatConsent consent) => new()
    {
        Id = 12, Role = ChatRoles.Assistant, Content = "", Status = ChatMessageStatus.Consent, Consent = consent, CreatedAt = DateTimeOffset.UtcNow,
    };

    private static readonly ChatConsent Open = new()
    {
        State = ChatConsentStates.Pending, Reason = ChatConsentReasons.Question,
        Projects = [new ChatConsentProject("advanced-calculator", "Advanced Calculator"), new ChatConsentProject("legacy", "Legacy docs"), new ChatConsentProject("shop", "Shop system")],
    };

    [Fact]
    public void An_open_request_is_a_labelled_group_that_explains_what_is_read_and_takes_the_focus()
    {
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, true).Add(c => c.AutoFocus, true));
        var article = One(cut, "[data-testid=chat-consent]");
        Assert.Equal("assistant", article.GetAttribute("data-role"));
        Assert.Equal(ChatConsentStates.Pending, article.GetAttribute("data-state"));
        Assert.NotNull(article.QuerySelector("[data-testid=chat-assistant-avatar] svg.ci-assistant-mark"));
        var group = One(cut, "[data-testid=chat-consent-card]");
        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Equal("-1", group.GetAttribute("tabindex"));
        var title = One(cut, "[data-testid=chat-consent-title]");
        Assert.Equal("H3", title.TagName);
        Assert.Equal(title.Id, group.GetAttribute("aria-labelledby"));
        Assert.Equal("Allow access to your projects?", title.TextContent.Trim());
        Assert.Equal(One(cut, "[data-testid=chat-consent-reason]").Id, group.GetAttribute("aria-describedby"));
        var access = One(cut, "[data-testid=chat-consent-access]").TextContent;
        foreach (var item in new[] { "Project names", "Counts and statistics", "Search over the indexed files and documents", "Short read-only excerpts of files" })
            Assert.Contains(item, access, StringComparison.Ordinal);
        Assert.Contains("All your projects (3)", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(["Advanced Calculator", "Legacy docs", "Shop system"], All(cut, "[data-testid=chat-consent-projects] .ci-badge").Select(b => b.TextContent.Trim()));
        Assert.Equal("Nothing is changed. Secret files are never read.", One(cut, "[data-testid=chat-consent-safe]").TextContent.Trim());
        Assert.Equal("Allow for this conversation", One(cut, "[data-testid=chat-consent-allow]").TextContent.Trim());
        var once = One(cut, "[data-testid=chat-consent-allow-once]");
        Assert.Equal("Allow once", once.TextContent.Trim());
        Assert.Equal("Only for this answer. The conversation stays as it is, and I'll ask again next time.", once.GetAttribute("title"));
        Assert.Equal("Cancel", One(cut, "[data-testid=chat-consent-cancel]").TextContent.Trim());
        Assert.Contains(One(cut, "[data-testid=chat-consent-allow]").ClassList, c => c == "ci-btn-primary");
        // The focus moves to the request when it arrives.
        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public void Allow_sends_all_projects_or_the_chosen_ones_and_cancel_or_escape_declines()
    {
        var allowed = new List<IReadOnlyList<string>?>();
        var declined = 0;
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, true)
            .Add(c => c.OnAllow, (IReadOnlyList<string>? ids) => allowed.Add(ids)).Add(c => c.OnDecline, () => declined++));
        One(cut, "[data-testid=chat-consent-allow]").Click();
        Assert.Null(Assert.Single(allowed));

        // Choosing: every project is preselected; unchecking one allows the others only; none disables Allow.
        var choose = One(cut, "[data-testid=chat-consent-choose]");
        Assert.Equal("false", choose.GetAttribute("aria-expanded"));
        choose.Click();
        Assert.Equal("true", One(cut, "[data-testid=chat-consent-choose]").GetAttribute("aria-expanded"));
        var boxes = All(cut, "[data-testid=chat-consent-chooser] input[type=checkbox]");
        Assert.Equal(3, boxes.Count);
        Assert.All(boxes, b => Assert.True(b.HasAttribute("checked")));
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=legacy]").Change(false);
        One(cut, "[data-testid=chat-consent-allow]").Click();
        Assert.Equal(["advanced-calculator", "shop"], allowed[1]);
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=advanced-calculator]").Change(false);
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=shop]").Change(false);
        Assert.True(One(cut, "[data-testid=chat-consent-allow]").HasAttribute("disabled"));
        Assert.NotEmpty(All(cut, "[data-testid=chat-consent-none-chosen]"));

        One(cut, "[data-testid=chat-consent-cancel]").Click();
        One(cut, "[data-testid=chat-consent-card]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal(2, declined);
        One(cut, "[data-testid=chat-consent-card]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Equal(2, declined);
    }

    [Fact]
    public void Allow_once_sends_all_projects_or_the_chosen_ones_without_allowing_for_the_conversation()
    {
        var allowed = new List<IReadOnlyList<string>?>();
        var once = new List<IReadOnlyList<string>?>();
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, true)
            .Add(c => c.OnAllow, (IReadOnlyList<string>? ids) => allowed.Add(ids)).Add(c => c.OnAllowOnce, (IReadOnlyList<string>? ids) => once.Add(ids)));
        One(cut, "[data-testid=chat-consent-allow-once]").Click();
        Assert.Null(Assert.Single(once));
        Assert.Empty(allowed);

        One(cut, "[data-testid=chat-consent-choose]").Click();
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=legacy]").Change(false);
        One(cut, "[data-testid=chat-consent-allow-once]").Click();
        Assert.Equal(["advanced-calculator", "shop"], once[1]);
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=advanced-calculator]").Change(false);
        One(cut, "[data-testid=chat-consent-chooser] input[data-project=shop]").Change(false);
        Assert.True(One(cut, "[data-testid=chat-consent-allow-once]").HasAttribute("disabled"));
        Assert.Empty(allowed);
    }

    [Fact]
    public void A_request_that_cannot_be_decided_now_has_disabled_buttons_and_ignores_escape()
    {
        var declined = 0;
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, false).Add(c => c.OnDecline, () => declined++));
        Assert.True(One(cut, "[data-testid=chat-consent-allow]").HasAttribute("disabled"));
        Assert.True(One(cut, "[data-testid=chat-consent-allow-once]").HasAttribute("disabled"));
        Assert.True(One(cut, "[data-testid=chat-consent-cancel]").HasAttribute("disabled"));
        One(cut, "[data-testid=chat-consent-card]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal(0, declined);
        context.JSInterop.VerifyNotInvoke("Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public void Without_readable_projects_the_request_links_to_the_projects_and_has_no_allow()
    {
        var without = 0;
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(new ChatConsent { State = ChatConsentStates.NoProjects }))
            .Add(c => c.Actionable, true).Add(c => c.AutoFocus, true).Add(c => c.OnAnswerWithout, () => without++));
        Assert.Equal("You don't have access to any project yet", One(cut, "[data-testid=chat-consent-title]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=chat-consent-allow]"));
        Assert.Equal("/projects", One(cut, "[data-testid=chat-consent-projects-link]").GetAttribute("href"));
        One(cut, "[data-testid=chat-consent-answer-without]").Click();
        Assert.Equal(1, without);
        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    [Theory]
    [InlineData(ChatConsentStates.Allowed, "Access allowed · My projects (2)")]
    [InlineData(ChatConsentStates.AllowedOnce, "Access allowed once · Projects (2)")]
    [InlineData(ChatConsentStates.Declined, "Access declined")]
    [InlineData(ChatConsentStates.Skipped, "Not answered")]
    public void Decided_requests_stay_in_the_history_with_their_outcome(string state, string outcome)
    {
        var allowed = state is ChatConsentStates.Allowed or ChatConsentStates.AllowedOnce;
        var consent = Open with { State = state, AllowedProjectIds = allowed ? ["advanced-calculator", "shop"] : [] };
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(consent)).Add(c => c.Actionable, true).Add(c => c.AutoFocus, true));
        Assert.Equal(state, One(cut, "[data-testid=chat-consent]").GetAttribute("data-state"));
        Assert.Equal(outcome, One(cut, "[data-testid=chat-consent-outcome]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=chat-consent-allow]"));
        Assert.Empty(All(cut, "[data-testid=chat-consent-allow-once]"));
        Assert.Empty(All(cut, "[data-testid=chat-consent-cancel]"));
        Assert.Contains("is-decided", One(cut, ".ci-chat-consent-card").ClassList);
        if (allowed)
            Assert.Equal("Advanced Calculator · Shop system", One(cut, "[data-testid=chat-consent-allowed-projects]").TextContent.Trim());
        // A decided request does not take the focus.
        context.JSInterop.VerifyNotInvoke("Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public void The_request_is_shown_in_arabic()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, true));
        Assert.Equal("هل تسمح بالوصول إلى مشاريعك؟", One(cut, "[data-testid=chat-consent-title]").TextContent.Trim());
        Assert.Equal("السماح لهذه المحادثة", One(cut, "[data-testid=chat-consent-allow]").TextContent.Trim());
        Assert.Equal("السماح مرة واحدة", One(cut, "[data-testid=chat-consent-allow-once]").TextContent.Trim());
    }

    [Theory]
    [InlineData("de", "Einmal erlauben")]
    [InlineData("el", "Να επιτραπεί μία φορά")]
    [InlineData("es", "Permitir una vez")]
    [InlineData("fr", "Autoriser une fois")]
    [InlineData("it", "Consenti una volta")]
    [InlineData("pt", "Permitir uma vez")]
    [InlineData("tr", "Bir kez izin ver")]
    public void Allow_once_is_translated(string language, string label)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<ChatConsentCard>(p => p.Add(c => c.Message, Request(Open)).Add(c => c.Actionable, true));
        Assert.Equal(label, One(cut, "[data-testid=chat-consent-allow-once]").TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(One(cut, "[data-testid=chat-consent-allow-once]").GetAttribute("title")));
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
