using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Web.Components.Shared.LiveUsage;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The live part of the model cards: idle (the still mark, "–"-free rows that say "None right now" / "No indexing right now"), in use (Orbit for
/// indexing, Breathe for search queries and chat answers, the GPU with its vendor's name and its load, the write speed, the projects and the
/// combined progress with the time left), and values that are not available on this system (GPU not identifiable, no GPU figures, monitoring
/// off, another server) said in words instead of 0; in every language.
/// </summary>
public sealed class LiveUsageUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    public LiveUsageUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private static readonly GpuIdentity Rtx = new("NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, "0x00000000_0x0000b222");

    private static readonly GpuMetrics RtxLoad = new()
    {
        Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Source = "pdh", UtilizationPercent = 73, MemoryUsedBytes = 2L << 30, MemoryTotalBytes = 16L << 30,
        Luid = "0x00000000_0x0000b222",
    };

    private static readonly LiveSystem Machine = new() { ProcessCpuPercent = 23.4, ProcessWorkingSetBytes = 1200L << 20, HostCpuPercent = 50, SampledAt = Now };

    private static LiveEmbeddingUsage Idle() => new()
    {
        ProfileId = "default", DisplayName = "Default", Provider = "onnx", Model = ModelCatalog.DefaultModelId, Local = true, Enabled = true, IsDefault = true,
        Device = new LiveDevice { Kind = LiveDeviceKinds.Cpu, Threads = 12 }, ModelMemoryBytes = 240L << 20,
    };

    private static LiveEmbeddingUsage Indexing() => Idle() with
    {
        ProfileId = "gpu", DisplayName = "On the GPU", Model = ModelCatalog.Fp16ModelId, InUse = true,
        Indexing = new LiveIndexing { Runs = 2, ProjectIds = ["alpha", "beta"], Done = 120, Total = 300, Remaining = TimeSpan.FromMinutes(3) },
        Activity = new EmbeddingActivitySnapshot(1, 0, 0, Now, null),
        Device = new LiveDevice { Kind = LiveDeviceKinds.Gpu, Name = Rtx.Name, Vendor = GpuVendors.Nvidia, Loaded = true, Gpu = Rtx },
        Gpu = RtxLoad, Writes = new KnowledgeWriteRate(1234, 3L << 20, true),
    };

    private static LiveUsageSnapshot Snapshot(params LiveEmbeddingUsage[] usages) => new()
    {
        At = Now, Active = usages.Any(u => u.InUse), System = Machine, Embeddings = usages, Gpus = [RtxLoad],
        Indexing = usages.FirstOrDefault(u => u.Indexing.Running)?.Indexing ?? LiveIndexing.None,
    };

    [Fact]
    public void An_idle_local_model_shows_the_still_mark_where_it_will_run_and_quiet_rows()
    {
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(Idle())).Add(c => c.CompactWhenIdle, false));
        var card = One(cut, "[data-testid=live-usage]");
        Assert.Equal("idle", card.GetAttribute("data-state"));
        Assert.Equal("idle", card.QuerySelector(".ci-breathe")!.GetAttribute("data-state"));
        Assert.Null(card.QuerySelector("[data-motion=orbit]"));
        Assert.Contains("Idle", One(cut, "[data-testid=live-usage-activity]").TextContent, StringComparison.Ordinal);

        var device = One(cut, "[data-testid=live-device]");
        Assert.Equal("cpu", device.GetAttribute("data-kind"));
        Assert.Contains("CPU · 12 threads", device.TextContent, StringComparison.Ordinal);
        Assert.Contains("when next loaded", device.TextContent, StringComparison.Ordinal);
        Assert.Null(card.QuerySelector("[data-testid=live-usage-gpu]"));

        Assert.Equal("23 %", One(cut, "[data-testid=live-usage-cpu]").TextContent.Trim());
        Assert.Equal("model ≈ 240.0 MB (estimate) · process 1.2 GB (working set)", One(cut, "[data-testid=live-usage-memory]").TextContent.Trim());
        Assert.Equal("None right now", One(cut, "[data-testid=live-usage-writes]").TextContent.Trim());
        Assert.Contains("No indexing right now", One(cut, "[data-testid=live-usage-projects]").TextContent, StringComparison.Ordinal);
        Assert.Equal("false", One(cut, "[data-testid=live-usage-progress]").GetAttribute("data-running"));
    }

    [Fact]
    public void A_model_in_use_shows_the_orbit_its_gpu_with_the_vendor_the_load_writes_projects_and_the_time_left()
    {
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.Model, ModelCatalog.Fp16ModelId).Add(c => c.Snapshot, Snapshot(Idle(), Indexing())));
        var card = One(cut, "[data-testid=live-usage]");
        Assert.Equal("gpu", card.GetAttribute("data-profile"));
        Assert.Equal("indexing", card.GetAttribute("data-state"));
        Assert.NotNull(card.QuerySelector("[data-motion=orbit]"));
        Assert.Contains("Indexing", One(cut, "[data-testid=live-usage-activity]").TextContent, StringComparison.Ordinal);

        var device = One(cut, "[data-testid=live-device]");
        Assert.Equal("nvidia", device.GetAttribute("data-vendor"));
        Assert.Equal("NVIDIA", One(cut, "[data-testid=live-device-vendor]").TextContent.Trim());
        Assert.Contains("RTX 5080", device.TextContent, StringComparison.Ordinal);
        Assert.Null(device.QuerySelector("[data-testid=live-device-planned]"));
        // A neutral chip icon drawn by us, no vendor logo image.
        Assert.Empty(All(cut, "img"));

        var gpu = One(cut, "[data-testid=live-usage-gpu]");
        Assert.Equal("true", gpu.GetAttribute("data-available"));
        Assert.Equal("73 % busy · 2.0 GB of 16.0 GB memory", gpu.TextContent.Trim());
        Assert.Equal("1,234 rows/s · 3.0 MB/s", One(cut, "[data-testid=live-usage-writes]").TextContent.Trim());
        var projects = One(cut, "[data-testid=live-usage-projects]");
        Assert.Equal("2", projects.GetAttribute("data-count"));
        Assert.Equal(["alpha", "beta"], projects.QuerySelectorAll("a").Select(a => a.TextContent));
        Assert.Equal("Runs: 2 · 40 % done · about 3m 00s left", One(cut, "[data-testid=live-usage-progress-text]").TextContent.Trim());
        Assert.Equal("40", card.QuerySelector("[role=progressbar]")!.GetAttribute("aria-valuenow"));
    }

    [Fact]
    public void Search_queries_breathe_and_say_how_many_ran_in_the_last_minute()
    {
        var searching = Idle() with { InUse = true, Searching = true, Activity = new EmbeddingActivitySnapshot(0, 0, 7, null, Now) };
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(searching)));
        Assert.Equal("searching", One(cut, "[data-testid=live-usage]").GetAttribute("data-state"));
        Assert.Equal("live", One(cut, ".ci-breathe").GetAttribute("data-state"));
        Assert.Equal("Search queries in the last minute: 7", One(cut, "[data-testid=live-usage-progress-text]").TextContent.Trim());
    }

    [Fact]
    public void Values_this_system_cannot_provide_are_said_in_words_never_as_zero()
    {
        var notMatched = Indexing() with { Gpu = null, GpuUnavailable = LiveUnavailableReasons.NotMatched };
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "gpu").Add(c => c.Snapshot, Snapshot(notMatched)));
        var gpu = One(cut, "[data-testid=live-usage-gpu]");
        Assert.Equal("false", gpu.GetAttribute("data-available"));
        Assert.Equal("Not available on this system", gpu.TextContent.Trim());
        Assert.Contains("none of them can be told to be this one", gpu.GetAttribute("title"), StringComparison.Ordinal);
        Assert.DoesNotContain("0 %", gpu.TextContent, StringComparison.Ordinal);

        var noMetrics = notMatched with { GpuUnavailable = LiveUnavailableReasons.NoGpuMetrics };
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "gpu").Add(c => c.Snapshot, Snapshot(noMetrics)));
        Assert.Contains("macOS or a container", One(cut, "[data-testid=live-usage-gpu]").GetAttribute("title"), StringComparison.Ordinal);

        // Monitoring off: the machine's figures say so.
        var off = Snapshot(notMatched with { GpuUnavailable = LiveUnavailableReasons.MonitoringOff }) with
        {
            System = new LiveSystem { Unavailable = LiveUnavailableReasons.MonitoringOff },
        };
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "gpu").Add(c => c.Snapshot, off));
        Assert.Equal("System monitoring is off", One(cut, "[data-testid=live-usage-gpu]").TextContent.Trim());
        Assert.Equal("System monitoring is off", One(cut, "[data-testid=live-usage-cpu]").TextContent.Trim());
        Assert.Equal("false", One(cut, "[data-testid=live-usage-cpu]").GetAttribute("data-available"));
        Assert.Equal("model ≈ 240.0 MB (estimate) · System monitoring is off", One(cut, "[data-testid=live-usage-memory]").TextContent.Trim());

        // A model on another server: no figures of this machine for it.
        var remote = Idle() with { Provider = "ollama", Local = false, Device = new LiveDevice { Kind = LiveDeviceKinds.Server, Provider = "ollama" }, ModelMemoryBytes = null };
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(remote)).Add(c => c.CompactWhenIdle, false));
        Assert.Equal("Its hardware is not visible from here.", One(cut, "[data-testid=live-usage-remote]").TextContent.Trim());
        Assert.Contains("Its own server (ollama)", One(cut, "[data-testid=live-device]").TextContent, StringComparison.Ordinal);
        Assert.Empty(All(cut, "[data-testid=live-usage-cpu]"));

        // A switched-off profile.
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(Idle() with { Enabled = false })));
        Assert.Equal("disabled", One(cut, "[data-testid=live-usage]").GetAttribute("data-state"));
        Assert.Contains("Profile switched off", One(cut, "[data-testid=live-usage-activity]").TextContent, StringComparison.Ordinal);
    }

    /// <summary>Idle is one line (activity, device, memory or "not loaded"): no rows of dashes, no "No indexing right now" per profile.</summary>
    [Fact]
    public void An_idle_profile_is_one_compact_line_and_the_full_block_returns_while_it_works()
    {
        var loaded = Idle() with { Device = new LiveDevice { Kind = LiveDeviceKinds.Gpu, Name = Rtx.Name, Vendor = GpuVendors.Nvidia, Loaded = true, Gpu = Rtx } };
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(loaded)).Add(c => c.ShowProfileName, true));
        var line = One(cut, "[data-testid=live-usage]");
        Assert.Equal("true", line.GetAttribute("data-compact"));
        Assert.Contains("Idle", line.TextContent, StringComparison.Ordinal);
        Assert.Contains("RTX 5080", line.TextContent, StringComparison.Ordinal);
        Assert.Equal("model ≈ 240.0 MB (estimate)", One(cut, "[data-testid=live-usage-memory]").TextContent.Trim());
        Assert.Empty(All(cut, "[data-testid=live-usage-projects]"));
        Assert.Empty(All(cut, "[data-testid=live-usage-progress]"));
        Assert.DoesNotContain("No indexing right now", cut.Markup, StringComparison.Ordinal);

        // Not loaded: says so instead of a memory figure.
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default").Add(c => c.Snapshot, Snapshot(Idle())));
        Assert.Equal("not loaded", One(cut, "[data-testid=live-usage-memory]").TextContent.Trim());
        Assert.Equal("false", One(cut, "[data-testid=live-usage-memory]").GetAttribute("data-loaded"));

        // In use: the full block with every row.
        cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "gpu").Add(c => c.Snapshot, Snapshot(Indexing())));
        Assert.Null(One(cut, "[data-testid=live-usage]").GetAttribute("data-compact"));
        Assert.Single(All(cut, "[data-testid=live-usage-projects]"));
    }

    /// <summary>The Hardware tab's live section: closed to one summary row while everything is idle, open while something works.</summary>
    [Fact]
    public void The_live_section_is_a_summary_while_idle_and_opens_while_a_model_works()
    {
        var second = Idle() with { ProfileId = "second", DisplayName = "Second" };
        var cut = context.Render<EmbeddingLiveSection>(p => p.Add(c => c.ProfileIds, ["default", "second"]).Add(c => c.Snapshot, Snapshot(Idle(), second)));
        var details = One(cut, "[data-testid=embedding-live-details]");
        Assert.False(details.HasAttribute("open"));
        Assert.Equal("Idle: 2 · No indexing right now", One(cut, "[data-testid=embedding-live-summary]").TextContent.Trim());
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(cut.Markup, "No indexing right now"));
        Assert.All(All(cut, "[data-testid=live-usage]"), u => Assert.Equal("true", u.GetAttribute("data-compact")));

        cut = context.Render<EmbeddingLiveSection>(p => p.Add(c => c.ProfileIds, ["default", "gpu"]).Add(c => c.Snapshot, Snapshot(Idle(), Indexing())));
        Assert.True(One(cut, "[data-testid=embedding-live-details]").HasAttribute("open"));
        Assert.Equal("In use: 1 · Idle: 1 · Runs: 2 · 40 % done · about 3m 00s left", One(cut, "[data-testid=embedding-live-summary]").TextContent.Trim());
        Assert.Single(All(cut, "[data-testid=live-indexing-overall]"));
    }

    /// <summary>A catalog card shows one live line per profile (state, device, link to the Hardware tab); a loaded model has Unload in its menu.</summary>
    [Fact]
    public void A_catalog_card_shows_a_live_line_with_unload_in_its_menu_for_a_loaded_model()
    {
        string? unloaded = null;
        var loaded = Indexing() with { ProfileId = "gpu" };
        var cut = context.Render<EmbeddingLiveStatus>(p => p.Add(c => c.Model, ModelCatalog.Fp16ModelId).Add(c => c.Snapshot, Snapshot(loaded))
            .Add(c => c.OnUnload, (string id) => unloaded = id));
        var line = One(cut, "[data-testid=live-usage-status]");
        Assert.Equal("indexing", line.GetAttribute("data-state"));
        Assert.Equal("/admin/models?tab=hardware", One(cut, "[data-testid=live-usage-status-link]").GetAttribute("href"));
        Assert.Empty(All(cut, "[data-testid=live-usage-gpu]"));
        One(cut, "[data-testid=live-usage-status-menu]").Click();
        One(cut, "[data-testid=embedding-unload]").Click();
        Assert.Equal("gpu", unloaded);

        // Not loaded: no menu.
        cut = context.Render<EmbeddingLiveStatus>(p => p.Add(c => c.Model, ModelCatalog.DefaultModelId).Add(c => c.Snapshot, Snapshot(Idle()))
            .Add(c => c.OnUnload, (string _) => { }));
        Assert.Equal("false", One(cut, "[data-testid=live-usage-status]").GetAttribute("data-loaded"));
        Assert.Empty(All(cut, "[data-testid=live-usage-status-menu]"));
    }

    /// <summary>The live line says why a local model is not loaded (idle, freed for a chat model, an administrator) or why it runs on the CPU.</summary>
    [Fact]
    public void The_live_line_says_why_a_model_was_unloaded_or_runs_on_the_cpu()
    {
        string Note(LiveEmbeddingUsage usage) =>
            One(context.Render<EmbeddingLiveStatus>(p => p.Add(c => c.Model, ModelCatalog.DefaultModelId).Add(c => c.Snapshot, Snapshot(usage))),
                "[data-testid=live-usage-status-note]").TextContent.Trim();

        Assert.Equal("Unloaded after 15 min idle", Note(Idle() with
        {
            LastUnload = new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Idle, At = Now, IdleMinutes = 15 },
        }));
        Assert.Equal("Unloaded to free the GPU for qwen3-14b", Note(Idle() with
        {
            LastUnload = new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.GpuForChat, At = Now, ForModel = "local:qwen3-14b", DeviceName = Rtx.Name },
        }));
        Assert.Equal("Unloaded by Anna", Note(Idle() with { LastUnload = new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Manual, At = Now, Actor = "Anna" } }));
        Assert.Equal("On the CPU: the chat models need the GPU", Note(Idle() with
        {
            Device = new LiveDevice { Kind = LiveDeviceKinds.Cpu, Threads = 12, Loaded = true }, CpuReason = EmbeddingHardwareReasons.GpuChatMemory,
        }));
        // A loaded model's old unload, and a model that never was unloaded: no note.
        var loaded = context.Render<EmbeddingLiveStatus>(p => p.Add(c => c.Model, ModelCatalog.DefaultModelId).Add(c => c.Snapshot, Snapshot(Idle() with
        {
            Device = new LiveDevice { Kind = LiveDeviceKinds.Cpu, Threads = 12, Loaded = true },
            LastUnload = new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Idle, At = Now, IdleMinutes = 15 },
        })));
        Assert.Empty(All(loaded, "[data-testid=live-usage-status-note]"));
        Assert.Empty(All(context.Render<EmbeddingLiveStatus>(p => p.Add(c => c.Model, ModelCatalog.DefaultModelId).Add(c => c.Snapshot, Snapshot(Idle()))),
            "[data-testid=live-usage-status-note]"));
    }

    [Fact]
    public void Before_the_first_tick_a_placeholder_keeps_the_place()
    {
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.ProfileId, "default"));
        Assert.Equal("true", One(cut, "[data-testid=live-usage-waiting]").GetAttribute("aria-busy"));
    }

    private static ModelRuntimeStatus Chat(string state, int running, ModelPlacement? placement, bool resident = true) => new()
    {
        Ref = "local:qwen3-4b", Provider = resident ? "local" : "ollama", Resident = resident, State = state, Running = running, MaxParallel = 2,
        Placement = placement, Memory = new ModelMemoryEstimate(1L << 30, 3L << 30, 256L << 20, 2),
    };

    [Fact]
    public void A_chat_model_answering_on_a_gpu_shows_the_vendor_and_that_gpus_load()
    {
        var snapshot = Snapshot() with
        {
            ChatDevices = [new GpuDevice { Index = 0, Name = Rtx.Name!, VendorId = 0x10DE, Luid = Rtx.Luid, Uuid = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }],
        };
        var placement = new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = Rtx.Name, DeviceId = "uuid:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", LayersOffloaded = 37, TotalLayers = 37 };
        var cut = context.Render<ChatLiveUsage>(p => p.Add(c => c.Model, Chat(ModelRuntimeStates.Generating, 1, placement)).Add(c => c.Snapshot, snapshot));
        var card = One(cut, "[data-testid=chat-live-usage]");
        Assert.Equal("answering", card.GetAttribute("data-state"));
        Assert.Equal("live", One(cut, ".ci-breathe").GetAttribute("data-state"));
        Assert.Contains("Answering chats", One(cut, "[data-testid=chat-live-activity]").TextContent, StringComparison.Ordinal);
        Assert.Equal("NVIDIA", One(cut, "[data-testid=live-device-vendor]").TextContent.Trim());
        Assert.Equal("73 % busy · 2.0 GB of 16.0 GB memory", One(cut, "[data-testid=live-usage-gpu]").TextContent.Trim());
        Assert.Equal("23 %", One(cut, "[data-testid=live-usage-cpu]").TextContent.Trim());
        Assert.Equal("model ≈ 4.0 GB (estimate) · process 1.2 GB (working set)", One(cut, "[data-testid=live-usage-memory]").TextContent.Trim());
    }

    [Fact]
    public void A_chat_model_idle_on_the_cpu_or_on_its_own_server_says_so()
    {
        var cpu = new ModelPlacement { Backend = GpuBackends.Cpu, Threads = 8 };
        var cut = context.Render<ChatLiveUsage>(p => p.Add(c => c.Model, Chat(ModelRuntimeStates.Ready, 0, cpu)).Add(c => c.Snapshot, Snapshot()));
        Assert.Equal("ready", One(cut, "[data-testid=chat-live-usage]").GetAttribute("data-state"));
        Assert.Equal("idle", One(cut, ".ci-breathe").GetAttribute("data-state"));
        Assert.Contains("CPU · 8 threads", One(cut, "[data-testid=live-device]").TextContent, StringComparison.Ordinal);
        // The GPU row stays (the card keeps its height when a placement changes), with "–" on the CPU.
        Assert.Equal("none", One(cut, "[data-testid=live-usage-gpu]").GetAttribute("data-available"));
        Assert.Equal("–", One(cut, "[data-testid=live-usage-gpu]").TextContent.Trim());

        // An unknown GPU (no figures for it) and no snapshot yet: "–" until the first tick, then the reason.
        var gpu = new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Some GPU", DeviceId = "uuid:cccccccccccccccccccccccccccccccc", LayersOffloaded = 10, TotalLayers = 20 };
        cut = context.Render<ChatLiveUsage>(p => p.Add(c => c.Model, Chat(ModelRuntimeStates.Ready, 0, gpu)));
        Assert.Equal("–", One(cut, "[data-testid=live-usage-gpu]").TextContent.Trim());
        cut = context.Render<ChatLiveUsage>(p => p.Add(c => c.Model, Chat(ModelRuntimeStates.Ready, 0, gpu)).Add(c => c.Snapshot, Snapshot()));
        Assert.Equal("Not available on this system", One(cut, "[data-testid=live-usage-gpu]").TextContent.Trim());

        cut = context.Render<ChatLiveUsage>(p => p.Add(c => c.Model, Chat(ModelRuntimeStates.External, 0, null, resident: false)).Add(c => c.Snapshot, Snapshot()));
        Assert.Contains("Its own server (ollama)", One(cut, "[data-testid=live-device]").TextContent, StringComparison.Ordinal);
        Assert.Equal("Its hardware is not visible from here.", One(cut, "[data-testid=live-usage-remote]").TextContent.Trim());
    }

    [Fact]
    public void All_running_indexing_is_one_row_with_the_runs_percent_and_time_left()
    {
        var running = new LiveIndexing { Runs = 3, ProjectIds = ["a", "b", "c"], Done = 50, Total = 200 };
        var cut = context.Render<LiveIndexingOverall>(p => p.Add(c => c.Indexing, running));
        var row = One(cut, "[data-testid=live-indexing-overall]");
        Assert.Equal("3", row.GetAttribute("data-runs"));
        Assert.Equal("Runs: 3 · 25 % done · time left not known yet", One(cut, "[data-testid=live-indexing-overall-text]").TextContent.Trim());
        cut = context.Render<LiveIndexingOverall>(p => p.Add(c => c.Indexing, running with { Remaining = TimeSpan.FromSeconds(30) }));
        Assert.Equal("Runs: 3 · 25 % done · less than a minute left", One(cut, "[data-testid=live-indexing-overall-text]").TextContent.Trim());
        cut = context.Render<LiveIndexingOverall>(p => p.Add(c => c.Indexing, LiveIndexing.None));
        Assert.Equal("No indexing right now", One(cut, "[data-testid=live-indexing-overall-text]").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_has_the_texts(string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
        var notMatched = Indexing() with { Gpu = null, GpuUnavailable = LiveUnavailableReasons.NotMatched };
        var cut = context.Render<EmbeddingLiveUsage>(p => p.Add(c => c.Snapshot, Snapshot(notMatched, Idle() with { Enabled = false })).Add(c => c.ShowProfileName, true));
        var text = cut.Markup;
        Assert.DoesNotContain(">Lu", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Lu", text, StringComparison.Ordinal);
        // No key is shown raw (above, also for pending texts); the English texts below are gone once the language has its own.
        PendingTranslations.SkipIfUiTextPending(language, "LuNotAvailable", "LuNotIndexing");
        if (language != "en")
        {
            Assert.DoesNotContain("Not available on this system", text, StringComparison.Ordinal);
            Assert.DoesNotContain("No indexing right now", text, StringComparison.Ordinal);
        }
    }

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));
}
