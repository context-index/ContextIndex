// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>A GPU neighbor (like the local embedding models) whose models the test places; it records what the runtime asked it to release.</summary>
public sealed class FakeGpuNeighbor : IGpuMemoryNeighbor
{
    private readonly Lock sync = new();
    public List<GpuNeighborModel> Models { get; } = [];
    public List<(string DeviceId, string ForModel)> Requests { get; } = [];

    public IReadOnlyList<GpuNeighborModel> Resident()
    {
        lock (sync) return Models.ToList();
    }

    public Task<IReadOnlyList<GpuNeighborRelease>> ReleaseIdleAsync(string deviceId, string forModel, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            Requests.Add((deviceId, forModel));
            var released = Models.Where(m => m.DeviceId == deviceId && m.Idle).ToList();
            Models.RemoveAll(released.Contains);
            return Task.FromResult<IReadOnlyList<GpuNeighborRelease>>(released.Select(m => new GpuNeighborRelease(m.Id, m.Name, m.DeviceId, m.Bytes, "DirectML (GPU 0)")).ToList());
        }
    }
}

/// <summary>
/// The chat runtime shares its GPUs with the local embedding models (<see cref="IGpuMemoryNeighbor"/>): before a chat model loads on a GPU
/// whose free memory is too small for it, the idle embedding models there are released first (pinned, and the automatic choice); a model in
/// use, another GPU, a model that fits, and GPU acceleration off release nothing. The release is in the chat model's events; the reservations
/// tell the embedding models what the chat models hold per GPU. Whatever "unload idle models for room" says.
/// </summary>
public sealed class GpuNeighborTests
{
    private const long Gb = 1L << 30;
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");

    private readonly FakeResidentBackend backend = new();
    private readonly FakeGpuNeighbor neighbor = new();
    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
    private readonly ChatModelRuntime runtime;
    private readonly GpuDevice rtx = ModelPlacementTests.Gpu(0, "RTX", "11111111111111111111111111111111");
    private readonly GpuDevice other = ModelPlacementTests.Gpu(1, "Other", "22222222222222222222222222222222");

    public GpuNeighborTests()
    {
        var services = new ServiceCollection().AddSingleton<IAuditLog>(new CapturingAuditLog()).BuildServiceProvider();
        runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock, services.GetRequiredService<IServiceScopeFactory>(), neighbors: [neighbor]);
        backend.Gpus.AddRange([rtx, other]);
        backend.VramBytes = 9 * Gb;
    }

    private ChatSettings Settings(ModelRuntimeOverride? own = null, string acceleration = GpuAccelerationModes.Auto) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), MaxConcurrentGenerations = 4, MaxQueueLength = 4, GpuAcceleration = acceleration,
        Runtime = own is null ? new ChatRuntimeSettings() : new ChatRuntimeSettings { Models = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [Alpha.ToString()] = own } },
    };

    private ModelRuntimeOverride Pinned(GpuDevice device) => new() { Device = ModelDevicePins.Gpu(device), DeviceName = device.Name };

    private async Task RunAsync(ChatSettings settings)
    {
        await foreach (var _ in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = Alpha, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")],
                       }, new GenerationStats(), new GenerationProgress(), CancellationToken.None))
        {
        }
    }

    private ModelRuntimeStatus Status(ChatSettings settings) => Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == Alpha.ToString());

    [Fact]
    public async Task An_idle_embedding_model_on_the_pinned_gpu_is_released_when_the_chat_model_does_not_fit_next_to_it()
    {
        // 15 GB free on the RTX; the chat model needs about 14.4 GB with its cache and buffers: it does not fit into what is usable.
        backend.Shape = new ModelShape(36, 13 * Gb, Gb);
        neighbor.Models.Add(new GpuNeighborModel("emb", "multilingual-e5-small-fp16", rtx.StableId, 2 * Gb, true, null));
        neighbor.Models.Add(new GpuNeighborModel("emb2", "bge-m3", other.StableId, 2 * Gb, true, null));
        var settings = Settings(Pinned(rtx));
        Assert.False(settings.Runtime.UnloadIdleForRoom);
        await RunAsync(settings);

        Assert.Equal([(rtx.StableId, Alpha.ToString())], neighbor.Requests);
        Assert.Equal(["emb2"], neighbor.Models.Select(m => m.Id));
        var shared = Assert.Single(Status(settings).Events, e => e.Kind == ModelRuntimeEventKinds.GpuShared);
        Assert.Equal("multilingual-e5-small-fp16", shared.ForModel);
        Assert.Contains("RTX", shared.Reason, StringComparison.Ordinal);
        Assert.Contains("→ not loaded", shared.Detail, StringComparison.Ordinal);

        // The reservations the embedding models read: the chat model holds its video memory on the RTX.
        var reservation = Assert.Single(runtime.GpuReservations());
        Assert.Equal((rtx.StableId, 9 * Gb, Alpha.ToString()), (reservation.DeviceId, reservation.Bytes, Assert.Single(reservation.Models)));
    }

    [Fact]
    public async Task Nothing_is_released_when_the_model_fits_when_the_neighbor_is_busy_or_when_gpu_acceleration_is_off()
    {
        backend.Shape = new ModelShape(36, 4 * Gb, Gb / 2);
        neighbor.Models.Add(new GpuNeighborModel("emb", "e5", rtx.StableId, 2 * Gb, true, null));
        await RunAsync(Settings(Pinned(rtx)));
        Assert.Empty(neighbor.Requests);

        await runtime.EjectAsync(Alpha, force: false, "test", null);
        backend.Shape = new ModelShape(36, 13 * Gb, Gb);
        neighbor.Models[0] = neighbor.Models[0] with { Idle = false };
        await RunAsync(Settings(Pinned(rtx)));
        Assert.Empty(neighbor.Requests);

        await runtime.EjectAsync(Alpha, force: false, "test", null);
        neighbor.Models[0] = neighbor.Models[0] with { Idle = true };
        await RunAsync(Settings(Pinned(rtx), GpuAccelerationModes.Off));
        Assert.Empty(neighbor.Requests);
        Assert.Single(neighbor.Models);
    }

    [Fact]
    public async Task The_automatic_placement_releases_the_neighbor_on_the_gpu_it_will_use()
    {
        // The automatic choice is the discrete GPU with the most free memory: the RTX (15 GB) before "Other" (7 GB).
        backend.Gpus[1] = other with { FreeMemoryBytes = 7 * Gb };
        backend.Shape = new ModelShape(36, 13 * Gb, Gb);
        neighbor.Models.Add(new GpuNeighborModel("emb", "e5", rtx.StableId, 2 * Gb, true, null));
        neighbor.Models.Add(new GpuNeighborModel("emb-other", "bge", other.StableId, 2 * Gb, true, null));
        await RunAsync(Settings());
        Assert.Equal([(rtx.StableId, Alpha.ToString())], neighbor.Requests);
        Assert.Equal(["emb-other"], neighbor.Models.Select(m => m.Id));
    }

    [Fact]
    public async Task Cpu_only_machines_and_cpu_pins_never_ask_the_neighbor()
    {
        backend.Gpus.Clear();
        backend.Shape = new ModelShape(36, 13 * Gb, Gb);
        neighbor.Models.Add(new GpuNeighborModel("emb", "e5", rtx.StableId, 2 * Gb, true, null));
        await RunAsync(Settings());
        await runtime.EjectAsync(Alpha, force: false, "test", null);
        backend.Gpus.AddRange([rtx, other]);
        await RunAsync(Settings(new ModelRuntimeOverride { Device = ModelDevicePins.Cpu }));
        Assert.Empty(neighbor.Requests);
        Assert.Empty(runtime.GpuReservations());
    }
}
