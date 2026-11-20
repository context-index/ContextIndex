using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Deterministic chat provider for browser tests (<c>fake:echo</c>): a Markdown answer that quotes the first line of the first two sources and
/// cites them, a highlighted code block, "fabricate" adds a citation of a source that was not retrieved, "slow" streams slowly.
/// </summary>
public sealed partial class FakeChatBackend : IChatBackend
{
    public const string Model = "fake:echo";
    public string Provider => "fake";

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>([new ChatModelOption { Ref = Model, DisplayName = "Deterministic test model", Provider = Provider, Available = true }]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name == "echo" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown"));

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var turn = request.Messages[^1].Content;
        var question = turn[(turn.LastIndexOf("Question: ", StringComparison.Ordinal) + 10)..];
        var sources = SourcePattern().Matches(turn).Select(m => (Id: m.Groups["id"].Value, File: m.Groups["file"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
        var slow = question.Contains("slow", StringComparison.OrdinalIgnoreCase);
        var parts = new List<string> { "Here is what the indexed sources say:\n\n" };
        if (slow) parts.AddRange(Enumerable.Range(1, 60).Select(i => $"step{i} "));
        foreach (var source in sources.Take(2))
            parts.Add($"- `{source.File}` begins with: {Shorten(source.Text.Split('\n')[0])} [{source.Id}]\n");
        parts.Add("\n```sql\n-- Example from the evidence\nSELECT o.id, o.status FROM sales.orders o WHERE o.status = 'open';\n```\n");
        if (question.Contains("fabricate", StringComparison.OrdinalIgnoreCase)) parts.Add("\nThis detail is not supported [S42].\n");
        stats.PromptTokens = request.Messages.Sum(m => TokenEstimator.Estimate(m.Content));
        foreach (var part in parts)
        {
            await Task.Delay(slow ? 200 : 15, cancellationToken);
            stats.CompletionTokens++;
            yield return part;
        }
    }

    private static string Shorten(string text) => text.Length > 90 ? text[..90] + "…" : text;

    [GeneratedRegex("<source id=\"(?<id>S\\d+)\" project=\"[^\"]*\" file=\"(?<file>[^\"]*)\"[^>]*>\\n(?<text>[\\s\\S]*?)\\n</source-", RegexOptions.CultureInvariant)]
    private static partial Regex SourcePattern();
}
