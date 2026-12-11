// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase;

/// <summary>
/// Chat provider for the showcase screenshots, so that no language model has to be downloaded. It is not a model: the answer to the demo
/// question is a fixed text (written for the demo corpus) whose citations point at the passages the real retrieval returned, so the
/// citation chips and source list in the screenshot are genuine. Other questions get a short extractive answer from the retrieved passages.
/// The model chip names it "Scripted demo answers".
/// </summary>
public sealed partial class ShowcaseChatBackend : IChatBackend
{
    public const string ModelRef = "showcase:scripted";
    public string Provider => "showcase";

    public static Task EnableAsync(DemoHost host) =>
        host.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings
        {
            Enabled = true, DefaultModel = ModelRef, DefaultProjectSearch = true,
        }, "showcase", null);

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>(
            [new ChatModelOption { Ref = ModelRef, DisplayName = "Scripted demo answers", Provider = Provider, Available = true }]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(ModelAvailability.Yes);

    public ChatModelCapabilities Capabilities(ChatModelRef model) => ChatModelCapabilities.None;

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var turn = request.Messages[^1].Content;
        var sources = SourcePattern().Matches(turn).Select(m => (Id: m.Groups["id"].Value, Label: m.Groups["label"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
        string Cite(string fileName) => sources.FirstOrDefault(s => s.Label.Contains(fileName, StringComparison.OrdinalIgnoreCase)) is { Id.Length: > 0 } s ? $" [{s.Id}]" : "";

        string answer;
        if (turn.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
        {
            // ADR-0007 states every point of the answer; code passages are cited in addition when the retrieval returned them.
            var adr = Cite("0007-idempotency-keys");
            var store = Cite("IdempotencyKeyStore");
            var service = Cite("PaymentIntentService");
            var schema = Cite("idempotency_keys");
            var closing = service.Length > 0 ? $"`PaymentIntentService.CreateAsync` checks the store before it creates a payment intent{service}." : "";
            answer = $"""
                Every mutating request carries an **`Idempotency-Key`** header. The gateway stores the first response per merchant and key for 24 hours{adr}.

                - A retry with the same key and body gets the stored response; no second call reaches the card network{adr}.
                - Reusing a key with a *different* body is rejected with `422`, because requests are fingerprinted with SHA-256{(store.Length > 0 ? store : adr)}.
                - Concurrent duplicates are serialized by the primary key `(merchant_id, key)`{(schema.Length > 0 ? schema : adr)}.

                {closing}
                """;
        }
        else if (sources.Count > 0)
        {
            answer = "The indexed sources say:\n\n" + string.Concat(sources.Take(3).Select(s => $"- `{s.Label}`: {FirstLine(s.Text)} [{s.Id}]\n"));
        }
        else
        {
            answer = "No indexed source answers this question.";
        }

        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        foreach (var word in Regex.Split(answer, "(?<=\\s)"))
        {
            await Task.Delay(4, cancellationToken);
            stats.CompletionTokens++;
            yield return word;
        }
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n').Select(l => l.Trim().TrimStart('#', '-', ' ')).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 110 ? line[..110] + "…" : line;
    }

    [GeneratedRegex("<source id=\"(?<id>[PSW]\\d+)\" (?:project=\"[^\"]*\" file|site)=\"(?<label>[^\"]*)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();
}
