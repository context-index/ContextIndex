// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// While an answer streams, every prefix of the text is split into blocks, attributed and rendered (Blazor Server renders on the server:
/// a hang here freezes the conversation). Regression: a lone '@' in a code block made the highlighter loop forever.
/// </summary>
public sealed class ChatStreamingRenderTests
{
    private static readonly ChatMarkdownLabels Labels = new("Copy", "Copied", "Copy code", "Source", "Unverified citation");

    private static async Task Within(Action action, string what)
    {
        // Generous: a single render takes milliseconds; the limit only catches endless loops (also on a busy CI machine).
        try { await Task.Run(action, Xunit.TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), Xunit.TestContext.Current.CancellationToken); }
        catch (TimeoutException) { Assert.Fail(what); }
    }

    [Fact]
    public async Task Every_prefix_of_a_streaming_answer_renders_promptly()
    {
        const string text = "The stored procedure `sales.usp_CloseOrder` closes an order by performing the following SQL update:\n\n```sql\nUPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId; -- a lone @ \n```\n\n```csharp\nvar path = @\"C:\\temp\"; var e = @event; // @\n```\n\nIt checks that the order exists [P1].\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n1. one\n2. two [P2]\n   - nested\n\n> quote\n\nTitle\n---\n";
        IReadOnlyList<ChatEvidence> evidence = [new ChatEvidence { Id = "P1", ProjectId = "shop", DocumentId = 1, Source = "code", Path = "a.sql", StartLine = 1, EndLine = 2, Text = "x", MatchedBy = "hybrid" }];
        var sources = new Dictionary<string, string> { ["P1"] = "x" };
        for (var i = 1; i <= text.Length; i++)
        {
            var prefix = text[..i];
            await Within(() => AnswerAttribution.Split(prefix), $"Split hangs at prefix {i}: [{prefix[Math.Max(0, i - 30)..]}]");
            await Within(() => AnswerAttribution.Analyze(prefix, evidence, []), $"Analyze hangs at prefix {i}: [{prefix[Math.Max(0, i - 30)..]}]");
            foreach (var block in AnswerAttribution.Split(prefix))
            {
                await Within(() => ChatMarkdown.ToHtml(block.Text, "/chat#src-0-", sources, Labels), $"ToHtml hangs at prefix {i} block [{block.Text}]");
                await Within(() => ChatMarkdown.AppendToBlock(ChatMarkdown.ToHtml(block.Text, "/chat#src-0-", sources, Labels), "<span>x</span>"), $"AppendToBlock hangs at prefix {i} block [{block.Text}]");
            }
        }
    }
}
