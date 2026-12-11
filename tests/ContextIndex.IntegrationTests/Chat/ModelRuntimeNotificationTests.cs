// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Notifications;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Records the notification events the AI model notifications publish (the real <see cref="AiModelNotifications"/> builds them).</summary>
public sealed class CapturingPublisher : INotificationPublisher
{
    public ConcurrentQueue<NotificationEvent> Events { get; } = new();

    public Task PublishAsync(NotificationEvent notification, CancellationToken cancellationToken = default)
    {
        Events.Enqueue(notification);
        return Task.CompletedTask;
    }

    /// <summary>Waits until an event of the type arrived (they are published in the background) and returns the events of that type.</summary>
    public async Task<List<NotificationEvent>> WaitForAsync(string type, int count = 1)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (Events.Count(e => e.Type == type) < count)
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"No {type} notification; got: {string.Join(", ", Events.Select(e => e.Type))}");
            await Task.Delay(10);
        }
        return Events.Where(e => e.Type == type).ToList();
    }
}

/// <summary>Notifications that always fail (slowly): the runtime must neither wait for them nor fail.</summary>
public sealed class FailingNotifications : IAiModelNotifications
{
    public int Calls;

    private async Task FailAsync()
    {
        Interlocked.Increment(ref Calls);
        await Task.Delay(TimeSpan.FromSeconds(30));
        throw new InvalidOperationException("the notification store is down");
    }

    public Task ModelLoadedAsync(string model, string device, CancellationToken cancellationToken = default) => FailAsync();
    public Task ModelUnloadedAsync(string model, string? reason = null, CancellationToken cancellationToken = default) => throw new InvalidOperationException("sync failure");
    public Task ModelLoadFailedAsync(string model, string reason, CancellationToken cancellationToken = default) => FailAsync();
    public Task OutOfMemoryAsync(string model, string device, long? requiredBytes = null, long? availableBytes = null, CancellationToken cancellationToken = default) => FailAsync();
    public Task EnergySaveUnloadAsync(string model, TimeSpan idle, CancellationToken cancellationToken = default) => FailAsync();
    public Task DownloadFinishedAsync(string model, long bytes, string? userId = null, CancellationToken cancellationToken = default) => FailAsync();
    public Task DownloadFailedAsync(string model, string reason, string? userId = null, CancellationToken cancellationToken = default) => FailAsync();
}

/// <summary>
/// The model runtime notifies the AI model events (loaded, unloaded by an eject or to make room, load failed, out of memory / no room, energy-saving
/// unload by idle time and by schedule) with short, user-safe texts, in the background (a failing notification never blocks or fails the runtime);
/// waiting questions hear their position whenever the queue moves; a model that energy saving unloaded says so when it loads again.
/// </summary>
public sealed class ModelRuntimeNotificationTests
{
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly ChatModelRef Beta = new(FakeResidentBackend.ProviderName, "beta");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);
    private readonly FakeResidentBackend backend = new();
    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero));
    private readonly CapturingPublisher publisher = new();
    private readonly ChatModelRuntime runtime;

    public ModelRuntimeNotificationTests() =>
        runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock, notifications: new AiModelNotifications(publisher));

    /// <summary>These tests were written for idle models making room (off by default since the setting is opt-in): they switch it on.</summary>
    private static ChatRuntimeSettings MakeRoomOn => new() { UnloadIdleForRoom = true };

    private static ChatSettings Settings(Func<ChatRuntimeSettings, ChatRuntimeSettings>? change = null) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), ActiveModels = [Beta.ToString()], MaxConcurrentGenerations = 8, MaxQueueLength = 8,
        Runtime = change is null ? MakeRoomOn : change(MakeRoomOn),
    };

    private async Task<string> RunAsync(ChatModelRuntime target, ChatModelRef model, ChatSettings settings, string text = "hello", GenerationProgress? progress = null)
    {
        var parts = new List<string>();
        await foreach (var token in target.GenerateAsync(new GenerationRequest
                       {
                           Model = model, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, text)],
                       }, new GenerationStats(), progress ?? new GenerationProgress(), CancellationToken.None))
            parts.Add(token);
        return string.Concat(parts);
    }

    private Task<string> RunAsync(ChatModelRef model, ChatSettings settings, string text = "hello", GenerationProgress? progress = null) =>
        RunAsync(runtime, model, settings, text, progress);

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Loads_ejects_and_unloads_to_make_room_are_notified_with_the_model_device_and_reason()
    {
        var settings = Settings(r => r with { MaxLoadedModels = 1 });
        await runtime.LoadAsync(Alpha, settings, "Admin", "admin-id", CancellationToken.None);
        var loaded = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelLoaded));
        Assert.Equal(["alpha", "CPU"], loaded.Arguments);
        Assert.Equal(NotificationSeverity.Info, loaded.Severity);
        Assert.Equal("/admin/ai-models", loaded.Link);

        // Beta needs the only place: idle alpha is unloaded for it (with the reason), beta is loaded automatically.
        Assert.StartsWith("first", await RunAsync(Beta, settings), StringComparison.Ordinal);
        var room = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelUnloaded));
        Assert.Equal(["alpha", "Unloaded to make room for beta."], room.Arguments);
        Assert.Equal("Unloaded to make room for beta.", room.Body);
        Assert.Contains(await publisher.WaitForAsync(NotificationEventTypes.AiModelLoaded, 2), e => e.Arguments[0] == "beta");

        // An administrator's eject (a forced one says the running answers were stopped).
        await runtime.EjectAsync(Beta, force: false, "Admin", "admin-id");
        var ejected = await publisher.WaitForAsync(NotificationEventTypes.AiModelUnloaded, 2);
        Assert.Equal(["beta", "Ejected by an administrator."], ejected[1].Arguments);
        var running = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 1, "alpha answers");
        await runtime.EjectAsync(Alpha, force: true, "Admin", "admin-id");
        await Assert.ThrowsAsync<ChatModelEjectedException>(() => running.WaitAsync(Wait));
        var forced = await publisher.WaitForAsync(NotificationEventTypes.AiModelUnloaded, 3);
        Assert.Equal(["alpha", "Ejected by an administrator; the running answers were stopped."], forced[2].Arguments);
        // Every event is a catalog type with a short single-line body; no energy-saving event so far.
        Assert.All(publisher.Events, e =>
        {
            Assert.NotNull(NotificationCatalog.Find(e.Type));
            Assert.DoesNotContain('\n', e.Body);
        });
        Assert.DoesNotContain(publisher.Events, e => e.Type == NotificationEventTypes.AiModelEnergySaveUnload);
    }

    [Fact]
    public async Task A_failed_load_is_notified_without_file_paths()
    {
        backend.Failures["beta"] = @"unsupported architecture in C:\Users\alice\models\beta\beta.gguf (see /home/alice/.cache/llama.log)";
        await Assert.ThrowsAsync<ChatModelLoadFailedException>(() => RunAsync(Beta, Settings()));
        var failed = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelLoadFailed));
        Assert.Equal(NotificationSeverity.Warning, failed.Severity);
        Assert.Equal("beta", failed.Arguments[0]);
        Assert.Contains("unsupported architecture", failed.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("alice", failed.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\", failed.Body, StringComparison.Ordinal);
        Assert.Contains("[path]", failed.Body, StringComparison.Ordinal);
        Assert.True(failed.Body.Length <= 200, failed.Body);
    }

    [Fact]
    public async Task No_memory_and_too_many_loaded_models_are_notified()
    {
        // 16 GB machine, 50 % budget = 8 GB; each model needs 6 GB + 0.5 GB per chat: the second does not fit.
        backend.WeightBytes = 6L << 30;
        var settings = Settings(r => r with { MemoryBudgetPercent = 50, UnloadIdleForRoom = false, MaxLoadedModels = 4 });
        await RunAsync(Alpha, settings);
        await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Beta, settings));
        var memory = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelOutOfMemory));
        Assert.Equal(NotificationSeverity.Critical, memory.Severity);
        Assert.Equal("beta", memory.Arguments[0]);
        Assert.Equal("Memory budget for AI models", memory.Arguments[1]);
        // Needed: 6.5 GB; free in the budget: 8 GB - 6.5 GB reserved by alpha.
        Assert.Equal("6.5 GB needed, 1.5 GB free", memory.Arguments[2]);

        backend.WeightBytes = 1L << 30;
        var oneModel = Settings(r => r with { MaxLoadedModels = 1, UnloadIdleForRoom = false });
        await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Beta, oneModel));
        var many = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelLoadFailed));
        Assert.Equal("beta", many.Arguments[0]);
        Assert.Contains("1 models are loaded (at most 1)", many.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Energy_saving_unloads_by_idle_time_and_by_schedule_are_notified_and_the_next_load_says_why()
    {
        var settings = Settings(r => r with { IdleUnloadMinutes = 30 });
        await RunAsync(Alpha, settings);
        clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        var idle = Assert.Single(await publisher.WaitForAsync(NotificationEventTypes.AiModelEnergySaveUnload));
        Assert.Equal(["alpha", "31"], idle.Arguments);
        Assert.DoesNotContain(publisher.Events, e => e.Type == NotificationEventTypes.AiModelUnloaded);

        // The next question loads it again and hears why it was not loaded.
        var reasons = new List<ModelLoadInfo>();
        await RunAsync(Alpha, settings, progress: new GenerationProgress { LoadingBecause = info => { reasons.Add(info); return Task.CompletedTask; } });
        var reason = Assert.Single(reasons);
        Assert.True(reason.ByEnergySaving);
        Assert.Equal((ModelRuntimeEventKinds.UnloadedIdle, 30), (reason.UnloadedBy, reason.IdleMinutes));

        // Inside a schedule's window (after its minimum idle time).
        var nightly = new EnergySchedule { Name = "Always", Days = Enum.GetValues<DayOfWeek>(), From = "00:00", To = "00:00", MinIdleMinutes = 5 };
        var scheduled = Settings(r => r with { IdleUnloadMinutes = 600, Schedules = [nightly] });
        clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(scheduled, CancellationToken.None));
        var bySchedule = await publisher.WaitForAsync(NotificationEventTypes.AiModelEnergySaveUnload, 2);
        Assert.Equal(["alpha", "6"], bySchedule[1].Arguments);
        reasons.Clear();
        await RunAsync(Alpha, scheduled, progress: new GenerationProgress { LoadingBecause = info => { reasons.Add(info); return Task.CompletedTask; } });
        Assert.Equal((ModelRuntimeEventKinds.UnloadedSchedule, "Always (00:00–00:00)"), (reasons[0].UnloadedBy, reasons[0].Schedule));
        Assert.Null(reasons[0].IdleMinutes);
    }

    [Fact]
    public async Task A_model_loaded_for_the_first_time_or_after_an_eject_does_not_claim_energy_saving()
    {
        var settings = Settings();
        var reasons = new List<ModelLoadInfo>();
        var progress = new GenerationProgress { LoadingBecause = info => { reasons.Add(info); return Task.CompletedTask; } };
        await RunAsync(Alpha, settings, progress: progress);
        await runtime.EjectAsync(Alpha, false, "Admin", null);
        await RunAsync(Alpha, settings, progress: progress);
        Assert.Equal([null, ModelRuntimeEventKinds.Ejected], reasons.Select(r => r.UnloadedBy));
        Assert.All(reasons, r => Assert.False(r.ByEnergySaving));
    }

    [Fact]
    public async Task Failing_or_slow_notifications_never_block_or_fail_loads_unloads_and_answers()
    {
        var failing = new FailingNotifications();
        var target = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock, notifications: failing);
        var settings = Settings(r => r with { MaxLoadedModels = 1, IdleUnloadMinutes = 30 });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.StartsWith("first", await RunAsync(target, Alpha, settings), StringComparison.Ordinal);
        Assert.StartsWith("first", await RunAsync(target, Beta, settings), StringComparison.Ordinal);
        await target.EjectAsync(Beta, false, "Admin", null);
        backend.Failures["alpha"] = "damaged";
        await Assert.ThrowsAsync<ChatModelLoadFailedException>(() => RunAsync(target, Alpha, settings));
        backend.Failures.Clear();
        await RunAsync(target, Alpha, settings);
        clock.Advance(TimeSpan.FromMinutes(40));
        Assert.Equal(1, await target.RunMaintenanceAsync(settings, CancellationToken.None));
        // Each notification takes 30 s and then fails (or fails at once): the runtime did not wait for any of them.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), watch.Elapsed.ToString());
        await UntilAsync(() => Volatile.Read(ref failing.Calls) >= 4, "the notifications were attempted");
        Assert.Empty(backend.Loaded);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task Waiting_questions_hear_their_position_whenever_the_queue_moves()
    {
        // One chat at a time: the second and third questions wait (positions 1 and 2); when the first ends, the third moves to 1.
        var settings = Settings();
        var second = new ConcurrentQueue<QueueStatus>();
        var third = new ConcurrentQueue<QueueStatus>();
        GenerationProgress Track(ConcurrentQueue<QueueStatus> into) => new() { QueueChanged = q => { into.Enqueue(q); return Task.CompletedTask; } };
        var first = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 1, "the first answers");
        var waiting = RunAsync(Alpha, settings, "hold", Track(second));
        await UntilAsync(() => second.Count == 1, "the second waits");
        var last = RunAsync(Alpha, settings, "hold", Track(third));
        await UntilAsync(() => third.Count == 1, "the third waits");
        Assert.Equal(new QueueStatus(1, 1, false), second.Single());
        Assert.Equal(new QueueStatus(2, 1, false), third.Single());

        backend.Release();
        await first.WaitAsync(Wait);
        await UntilAsync(() => third.Count == 2, "the third moved up");
        Assert.Equal(new QueueStatus(1, 1, false), third.Last());
        Assert.Single(second);

        // More parallel chats for this model (its own setting): the waiting question hears it at once and starts.
        var more = settings with
        {
            Runtime = settings.Runtime with { Models = new Dictionary<string, ModelRuntimeOverride> { [Alpha.ToString()] = new() { MaxParallelChats = 2 } } },
        };
        runtime.Apply(more);
        await UntilAsync(() => backend.Running("alpha") == 2, "the third starts in the new slot");
        var deadline = DateTime.UtcNow + Wait;
        while (!(waiting.IsCompleted && last.IsCompleted) && DateTime.UtcNow < deadline)
        {
            backend.Release();
            await Task.Delay(20);
        }
        await Task.WhenAll(waiting, last).WaitAsync(Wait);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public void Reasons_are_one_line_without_paths_and_devices_name_the_gpu()
    {
        Assert.Equal("failed at [path] and [path] ok", ChatModelRuntime.UserSafe("failed at C:\\models\\a\\b.gguf and /var/lib/ci/models/x.gguf ok"));
        Assert.Equal("see https://example.org/docs/page", ChatModelRuntime.UserSafe("see https://example.org/docs/page"));
        Assert.Equal("line one line two", ChatModelRuntime.UserSafe("line one\nline two"));
        Assert.Equal("Unknown reason.", ChatModelRuntime.UserSafe("  "));
        Assert.Equal("CPU", ChatModelRuntime.DeviceOf(new ModelPlacement()));
        Assert.Equal("GPU Test RTX", ChatModelRuntime.DeviceOf(new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Test RTX", LayersOffloaded = 37, TotalLayers = 37 }));
        Assert.Equal("GPU Test RTX (20/37 layers)", ChatModelRuntime.DeviceOf(new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Test RTX", LayersOffloaded = 20, TotalLayers = 37 }));
    }
}

/// <summary>The download service with the simulated Hugging Face and the real AI model notifications on a capturing publisher.</summary>
public sealed class NotifyingDownloadFactory : ChatTestFactory
{
    public FakeHub Hub { get; } = new();
    public CapturingPublisher Publisher { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.AddHttpClient(HuggingFaceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Hub);
        services.Configure<HttpClientFactoryOptions>(HuggingFaceClient.HttpClientName, o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = Hub));
        services.RemoveAll<IAiModelNotifications>();
        services.AddSingleton<IAiModelNotifications>(new AiModelNotifications(Publisher));
    }
}

/// <summary>A chat model download that finished or failed is notified to the administrators and the user who started it.</summary>
public sealed class ChatDownloadNotificationTests : IAsyncLifetime
{
    private readonly NotifyingDownloadFactory factory = new();
    private ChatModelDownloadService Downloads => factory.Services.GetRequiredService<ChatModelDownloadService>();
    private static readonly ChatModelDownloadRequest Request = new() { Repository = FakeHub.Repository, FileName = FakeHub.File, LicenseAccepted = true };

    public async ValueTask InitializeAsync() => await factory.EnsureAdminAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task A_finished_and_a_failed_download_are_notified_with_the_model_size_reason_and_user()
    {
        var resolved = await Downloads.ResolveAsync(Request, CancellationToken.None);
        using (var cts = new CancellationTokenSource()) await Downloads.RunAsync(resolved, "admin", "admin-id", cts);
        var finished = Assert.Single(await factory.Publisher.WaitForAsync(NotificationEventTypes.AiModelDownloadFinished));
        Assert.Equal(resolved.DisplayName, finished.Arguments[0]);
        Assert.Equal("admin-id", finished.UserId);
        Assert.Equal(NotificationSeverity.Info, finished.Severity);
        Assert.Contains("downloaded and verified", finished.Body, StringComparison.Ordinal);
        Assert.True(await Downloads.DeleteModelAsync(resolved.ModelId, "admin", null));

        // A checksum mismatch: our own message (no local path) is the reason.
        using (var cts = new CancellationTokenSource()) await Downloads.RunAsync(resolved with { Sha256 = new string('c', 64) }, "admin", "admin-id", cts);
        var failed = Assert.Single(await factory.Publisher.WaitForAsync(NotificationEventTypes.AiModelDownloadFailed));
        Assert.Equal(NotificationSeverity.Warning, failed.Severity);
        Assert.Equal("admin-id", failed.UserId);
        Assert.Contains("Checksum mismatch", failed.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Root, failed.Body, StringComparison.OrdinalIgnoreCase);
        Assert.All(factory.Publisher.Events, e => Assert.Equal("/admin/ai-models", e.Link));
    }
}
