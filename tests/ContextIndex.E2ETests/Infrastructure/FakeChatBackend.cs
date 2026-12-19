// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Deterministic chat provider for browser tests (<c>fake:echo</c>, and <c>fake:second</c> for model selection): a Markdown answer whose lead-in
/// introduces one list item per source (at most two project passages and two web results) that quotes the source's first line and cites it,
/// a highlighted code block and - without sources - a general answer from "model knowledge". "بالعربية" answers in Arabic, "fabricate" adds a citation of a source that was
/// not retrieved, "note" a paragraph without a source, "slow" streams slowly, "long" streams a long answer fast; "my projects" with the projects in scope lists them (cited). <c>fake:thinker</c> can reason: with thinking requested it streams a
/// <c>&lt;think&gt;</c> block before the answer; it answers with the first line of the project data it was given (cited).
/// </summary>
public sealed partial class FakeChatBackend : IChatBackend
{
    public const string Model = "fake:echo";
    public const string Second = "fake:second";
    public const string Thinker = "fake:thinker";
    public string Provider => "fake";
    public bool AcceptsImages => true;

    /// <summary>
    /// Set by a test that checks the thinking phase: <c>fake:thinker</c> stays in it (the reasoning so far is shown) until the task completes,
    /// so the test sees the phase however slowly the page renders on a busy machine (after 30 s without release the answer fails).
    /// </summary>
    public TaskCompletionSource? HoldThinking { get; set; }

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>(
        [
            new ChatModelOption { Ref = Model, DisplayName = "Deterministic test model", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Second, DisplayName = "Second test model", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Thinker, DisplayName = "Reasoning test model", Provider = Provider, Available = true, Reasoning = true },
        ]);

    /// <summary>
    /// Set by a test that acts while an answer is being started: the availability check (part of the start, before the question is stored)
    /// waits until the task completes (after 30 s without release the start fails).
    /// </summary>
    public TaskCompletionSource? HoldStart { get; set; }

    public async Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken)
    {
        if (HoldStart is { } hold) await hold.Task.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        return model.Name is "echo" or "second" or "thinker" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown");
    }

    public ChatModelCapabilities Capabilities(ChatModelRef model) =>
        model.Name == "thinker" ? new ChatModelCapabilities(Reasoning: true, ReasoningSwitch: false, Tools: false) : ChatModelCapabilities.None;

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var turn = request.Messages[^1].Content;
        if (request.Model.Name == "thinker")
        {
            stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
            var data = DataPattern().Match(turn);
            var pieces = new List<string>();
            if (request.Thinking == true)
                pieces.AddRange(["<think>", "First I read the project data. ", "Then I count what was asked. ", "Done thinking.", "</think>\n\n"]);
            pieces.Add(data.Success ? $"According to the project data: {data.Groups["text"].Value.Split('\n')[0].Trim()} [{data.Groups["id"].Value}]." : "A short answer from model knowledge.");
            var hold = HoldThinking;
            foreach (var piece in pieces)
            {
                if (piece.StartsWith("</think>", StringComparison.Ordinal) && hold is not null)
                    await hold.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                await Task.Delay(request.Thinking == true ? 250 : 15, cancellationToken);
                stats.CompletionTokens++;
                yield return piece;
            }
            yield break;
        }
        var marker = turn.LastIndexOf("Question: ", StringComparison.Ordinal);
        var question = marker < 0 ? turn : turn[(marker + 10)..];
        var sources = SourcePattern().Matches(turn).Select(m => (Id: m.Groups["id"].Value, Label: m.Groups["label"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
        var cited = sources.Where(s => s.Id[0] == 'P').Take(2).Concat(sources.Where(s => s.Id[0] == 'W').Take(2)).ToList();
        var slow = question.Contains("slow", StringComparison.OrdinalIgnoreCase);
        var parts = new List<string>();
        if (question.Contains("بالعربية", StringComparison.Ordinal))
        {
            // An answer in Arabic (text direction checks): a paragraph, one that starts with a Latin name and a list item that starts with code.
            foreach (var part in (string[])["يُغلق الطلب بعد الدفع.\n\n", "ContextIndex يقوم بفهرسة الكود البرمجي في المشروع.\n\n", "- `orders.cs` يبدأ بالطلب.\n"])
            {
                await Task.Delay(15, cancellationToken);
                stats.CompletionTokens++;
                yield return part;
            }
            yield break;
        }
        if (question.Contains("long", StringComparison.OrdinalIgnoreCase))
        {
            // A long answer streamed fast, like a local model on a GPU: many small tokens in quick succession.
            foreach (var i in Enumerable.Range(1, 400)) parts.Add(i % 25 == 0 ? $"word{i}.\n\n" : $"word{i} ");
            foreach (var part in parts)
            {
                await Task.Delay(4, cancellationToken);
                stats.CompletionTokens++;
                yield return part;
            }
            yield break;
        }
        var projectList = ProjectListPattern().Match(turn);
        if (projectList.Success && (question.Contains("my projects", StringComparison.OrdinalIgnoreCase) || question.Contains("مشاريعي", StringComparison.Ordinal)))
        {
            // "List my projects" with the projects in scope: one list item per project, cited.
            parts.Add("Your projects:\n\n");
            foreach (var line in projectList.Groups["text"].Value.Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)))
                parts.Add($"- {line[2..].Split(" (id:")[0].Trim()} [{projectList.Groups["id"].Value}]\n");
        }
        else if (cited.Count > 0)
        {
            parts.Add("Here is what the sources say:\n\n");
            if (slow) parts.AddRange(Enumerable.Range(1, 60).Select(i => $"step{i} "));
            foreach (var source in cited)
                parts.Add($"- `{source.Label}` begins with: {Shorten(source.Text.Split('\n')[0].TrimStart('#', ' '))} [{source.Id}]\n");
            parts.Add("\n```sql\n-- Example from the evidence\nSELECT o.id, o.status FROM sales.orders o WHERE o.status = 'open';\n```\n");
        }
        else
        {
            if (slow) parts.AddRange(Enumerable.Range(1, 60).Select(i => $"step{i} "));
            parts.Add($"This is a general answer from model knowledge about: {Shorten(question.Split('\n')[0].Trim())}\n");
        }
        if (question.Contains("note", StringComparison.OrdinalIgnoreCase)) parts.Add("\nA general note without a source.\n");
        if (question.Contains("fabricate", StringComparison.OrdinalIgnoreCase)) parts.Add("\nThis detail is not supported [P42].\n");
        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        foreach (var part in parts)
        {
            await Task.Delay(slow ? 200 : 15, cancellationToken);
            stats.CompletionTokens++;
            yield return part;
        }
    }

    private static string Shorten(string text) => text.Length > 90 ? text[..90] + "…" : text;

    [GeneratedRegex("<source id=\"(?<id>[PSW]\\d+)\" (?:project=\"[^\"]*\" file|site)=\"(?<label>[^\"]*)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();

    /// <summary>The projects in scope (list_projects).</summary>
    [GeneratedRegex("<source id=\"(?<id>D\\d+)\" type=\"project-data\" tool=\"list_projects\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectListPattern();

    /// <summary>The last project data source of a tool other than the projects in scope.</summary>
    [GeneratedRegex("<source id=\"(?<id>D\\d+)\" type=\"project-data\" tool=\"(?!list_projects)[^\"]*\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant | RegexOptions.RightToLeft)]
    private static partial Regex DataPattern();
}
