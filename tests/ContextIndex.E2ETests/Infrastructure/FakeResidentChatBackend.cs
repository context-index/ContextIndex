using System.Runtime.CompilerServices;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Browser-test models that occupy memory (<c>mem:alpha</c>, <c>mem:beta</c>), loaded and unloaded by the shared runtime like local GGUF models.
/// A question containing "hold" streams its first words and then waits until <see cref="Release"/>, so tests can look at running answers.
/// </summary>
public sealed class FakeResidentChatBackend : IChatBackend, IResidentModelBackend
{
    public const string Alpha = "mem:alpha";
    public const string Beta = "mem:beta";
    private readonly Lock sync = new();
    private readonly HashSet<string> loaded = new(StringComparer.Ordinal);
    private readonly HashSet<string> cpuPinned = new(StringComparer.Ordinal);
    private TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Provider => "mem";

    public void Release()
    {
        TaskCompletionSource previous;
        lock (sync)
        {
            previous = hold;
            hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        previous.TrySetResult();
    }

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>(
        [
            new ChatModelOption { Ref = Alpha, DisplayName = "Alpha 4B", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Beta, DisplayName = "Beta 3B", Provider = Provider, Available = true },
        ]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name is "alpha" or "beta" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown"));

    public ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings settings, int slots) =>
        new((model.Name == "alpha" ? 2_600L : 1_900L) * 1024 * 1024 + slots * 750L * 1024 * 1024, 0, 750L * 1024 * 1024, slots);

    public Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken) =>
        LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, slots, InstanceTarget.Automatic), cancellationToken);

    /// <summary>A model pinned to the CPU runs there (the placement says it is the pin); other targets use the model's usual device.</summary>
    public async Task<ModelPlacement> LoadInstanceAsync(ModelInstanceLoad load, CancellationToken cancellationToken)
    {
        await Task.Delay(150, cancellationToken);
        lock (sync)
        {
            loaded.Add(load.Model.Name);
            cpuPinned.Remove(load.Model.Name);
            if (load.Target.Kind == ContextIndex.Core.Plugins.PlacementKinds.Cpu) cpuPinned.Add(load.Model.Name);
        }
        return Placement(load.Model)! with { Slots = load.Slots };
    }

    public Task UnloadModelAsync(ChatModelRef model)
    {
        lock (sync) loaded.Remove(model.Name);
        return Task.CompletedTask;
    }

    public ModelPlacement? Placement(ChatModelRef model)
    {
        lock (sync)
        {
            if (!loaded.Contains(model.Name)) return null;
            if (cpuPinned.Contains(model.Name))
                return new ModelPlacement { Backend = GpuBackends.Cpu, RamBytes = 2_650L << 20, Threads = 8, ContextLength = 8192, Reason = GpuFallbackReasons.PinnedCpu, Pinned = true };
            return model.Name == "alpha"
                ? new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Test GPU 8 GB", LayersOffloaded = 37, TotalLayers = 37, VramBytes = 3_100L << 20, VramMeasured = true, Threads = 4, ContextLength = 8192 }
                : new ModelPlacement { Backend = GpuBackends.Cpu, RamBytes = 2_650L << 20, Threads = 8, ContextLength = 8192, Reason = GpuFallbackReasons.FewLayers };
        }
    }

    public SystemMemory Memory() => new(32L << 30, 20L << 30);

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Task wait;
        lock (sync) wait = hold.Task;
        var text = request.Messages[^1].Content;
        foreach (var word in new[] { "Working ", "on ", "it: " })
        {
            await Task.Delay(40, cancellationToken);
            stats.CompletionTokens++;
            yield return word;
        }
        if (text.Contains("hold", StringComparison.Ordinal)) await wait.WaitAsync(cancellationToken);
        foreach (var word in $"an answer from {request.Model.Name} in three short sentences. It is complete. Done.".Split(' '))
        {
            await Task.Delay(30, cancellationToken);
            stats.CompletionTokens++;
            yield return word + " ";
        }
    }
}
