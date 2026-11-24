using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>DirectML "available" with the owner's laptop: the NVIDIA GPU is DXGI adapter 0, the AMD iGPU adapter 1, Vulkan lists them the other way round.</summary>
public sealed class FakeEmbeddingGpuDetector : IEmbeddingGpuDetector
{
    public string? Unsupported { get; set; }

    public static readonly DxgiAdapter[] Laptop =
    [
        new(0, "NVIDIA GeForce RTX 5080 Laptop GPU", 0x10DE, 0x2C59, "0x00000000_0x0000b222", 16L << 30, 16L << 30, false),
        new(1, "AMD Radeon(TM) 890M Graphics", 0x1002, 0x150E, "0x00000000_0x0000a111", 512L << 20, 16L << 30, false),
        new(2, "Microsoft Basic Render Driver", 0x1414, 0x8C, "0x00000000_0x0000c333", 0, 16L << 30, true),
    ];

    public string? GpuUnsupported() => Unsupported;

    public IReadOnlyList<DxgiAdapter> Adapters() => Laptop;
}

/// <summary>
/// <c>/api/v1/admin/embedding-hardware</c>: the overview (GPUs in DirectML order matched to the Vulkan devices, the default, every profile and
/// catalog model with its options) and the audited changes of the default and of one profile, stored in the management database; options that
/// cannot work are refused with the reason. Administrators only.
/// </summary>
public sealed class EmbeddingHardwareApiTests(EmbeddingHardwareApiTests.Fixture fixture) : IClassFixture<EmbeddingHardwareApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public FakeEmbeddingGpuDetector Detector { get; } = new();

        public FakeGpuProbe Vulkan { get; } = new(new GpuProbeResult
        {
            LoaderFound = true, InstanceVersion = "1.4.0",
            Devices =
            [
                new GpuDevice { Index = 0, Name = "AMD Radeon(TM) 890M Graphics", Kind = GpuDeviceKind.Integrated, VendorId = 0x1002, DeviceId = 0x150E, Uuid = "a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1", Luid = "0x00000000_0x0000a111", MemoryBytes = 8L << 30 },
                new GpuDevice { Index = 1, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DeviceId = 0x2C59, Uuid = "b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", Luid = "0x00000000_0x0000b222", MemoryBytes = 16L << 30 },
            ],
        });

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<IGpuProbe>();
            services.AddSingleton<IGpuProbe>(Vulkan);
            services.RemoveAll<IEmbeddingGpuDetector>();
            services.AddSingleton<IEmbeddingGpuDetector>(Detector);
        }

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateUserAsync("eh-reader", Roles.Reader);
            using var scope = Services.CreateScope();
            var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
            await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, "eh-fp16", "e5 fp16"));
            await profiles.SaveAsync(new EmbeddingProfile
            {
                Id = "eh-ollama", DisplayName = "Ollama", Provider = "ollama", Model = "bge-m3", Endpoint = "http://localhost:11434",
            });
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
    }

    private const string Url = "/api/v1/admin/embedding-hardware";
    private const string Nvidia = "gpu:uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2";
    private const string Amd = "gpu:uuid:a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<List<ContextIndex.Core.Auditing.AuditEvent>> AuditAsync(string action)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct);
    }

    [Fact]
    public async Task Only_administrators_see_and_change_the_hardware()
    {
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var reader = await fixture.LoginAsync("eh-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(Url + "/default", new { device = "cpu" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync(Url + "/profiles/eh-fp16", new { device = "cpu" }, Ct)).StatusCode);
    }

    /// <summary>A build without DirectML (or a system without GPU embeddings) still lists the machine's GPUs, with the reason they are not used.</summary>
    [Fact]
    public async Task A_build_without_directml_still_detects_the_gpus_of_the_machine()
    {
        var admin = await fixture.AdminAsync();
        fixture.Detector.Unsupported = EmbeddingHardwareReasons.NoDirectMl;
        try
        {
            var overview = await JsonAsync(await admin.GetAsync(Url + "?refresh=true", Ct));
            Assert.Equal(EmbeddingHardwareReasons.NoDirectMl, overview.GetProperty("gpuUnavailableReason").GetString());
            Assert.False(overview.GetProperty("gpuSelectable").GetBoolean());
            Assert.Empty(overview.GetProperty("gpus").EnumerateArray());
            var detected = overview.GetProperty("detectedGpus").EnumerateArray().ToList();
            Assert.Equal(["NVIDIA GeForce RTX 5080 Laptop GPU", "AMD Radeon(TM) 890M Graphics"], detected.Select(g => g.GetProperty("name").GetString()));
            Assert.Equal([0, 1], detected.Select(g => g.GetProperty("adapterIndex").GetInt32()));
            Assert.Equal("uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", detected[0].GetProperty("stableId").GetString());
        }
        finally
        {
            fixture.Detector.Unsupported = null;
            await JsonAsync(await admin.GetAsync(Url + "?refresh=true", Ct));
        }
    }

    /// <summary>Linux and Intel Macs have no DXGI: the chat runtime's Vulkan devices are the machine's GPUs (no CPU or software renderer).</summary>
    [Fact]
    public void Without_dxgi_the_vulkan_devices_are_the_machines_gpus()
    {
        var gpus = EmbeddingHardwareResolver.FromVulkan(
        [
            .. fixture.Vulkan.Result.Devices,
            new GpuDevice { Index = 2, Name = "llvmpipe (LLVM 17.0.6, 256 bits)", Kind = GpuDeviceKind.Cpu, VendorId = 0x10005 },
        ]);
        Assert.Equal(["AMD Radeon(TM) 890M Graphics", "NVIDIA GeForce RTX 5080 Laptop GPU"], gpus.Select(g => g.Name));
        Assert.All(gpus, g => Assert.Equal(-1, g.AdapterIndex));
        Assert.Equal([0, 1], gpus.Select(g => g.VulkanIndex ?? -1));
        Assert.Equal("uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2", gpus[1].StableId);
    }

    /// <summary>Unload: administrators only, local profiles only, audited also when nothing was loaded (old → new).</summary>
    [Fact]
    public async Task Unloading_a_model_is_audited_and_limited_to_local_profiles()
    {
        var admin = await fixture.AdminAsync();
        var reader = await fixture.LoginAsync("eh-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync(Url + "/profiles/eh-fp16/unload", null, Ct)).StatusCode);
        var result = await JsonAsync(await admin.PostAsync(Url + "/profiles/eh-fp16/unload", null, Ct));
        Assert.Equal("eh-fp16", result.GetProperty("profileId").GetString());
        Assert.False(result.GetProperty("unloaded").GetBoolean());
        var entry = (await AuditAsync("embedding-profile.model-unloaded")).Last(a => a.Target == "eh-fp16");
        Assert.Equal("admin", entry.Actor);
        Assert.Contains("not loaded → not loaded", entry.Details, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(Url + "/profiles/eh-ollama/unload", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync(Url + "/profiles/missing/unload", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_overview_lists_the_gpus_in_directml_order_with_the_ids_of_the_chat_runtime()
    {
        var admin = await fixture.AdminAsync();
        var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
        Assert.True(overview.GetProperty("gpuSelectable").GetBoolean());
        var gpus = overview.GetProperty("gpus").EnumerateArray().ToList();
        Assert.Equal(2, gpus.Count);
        Assert.Equal((0, 1, "uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2"), (gpus[0].GetProperty("adapterIndex").GetInt32(), gpus[0].GetProperty("vulkanIndex").GetInt32(), gpus[0].GetProperty("stableId").GetString()));
        Assert.Equal((1, 0, "uuid:a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1"), (gpus[1].GetProperty("adapterIndex").GetInt32(), gpus[1].GetProperty("vulkanIndex").GetInt32(), gpus[1].GetProperty("stableId").GetString()));
        Assert.Equal("NVIDIA GeForce RTX 5080 Laptop GPU", overview.GetProperty("automaticGpu").GetString());
        var profiles = overview.GetProperty("profiles").EnumerateArray().ToDictionary(p => p.GetProperty("profileId").GetString()!);
        Assert.False(profiles["eh-ollama"].GetProperty("local").GetBoolean());
        Assert.Equal(0, profiles["eh-ollama"].GetProperty("options").GetArrayLength());
        // Not loaded yet: the plan says where the fp16 model will run.
        var fp16 = profiles["eh-fp16"];
        Assert.False(fp16.TryGetProperty("running", out var running) && running.ValueKind != JsonValueKind.Null);
        Assert.Equal(0, fp16.GetProperty("plan").GetProperty("gpu").GetProperty("adapterIndex").GetInt32());
        var catalog = overview.GetProperty("catalog").EnumerateArray().ToDictionary(m => m.GetProperty("modelId").GetString()!);
        Assert.Equal(ModelCatalog.Models.Count, catalog.Count);
        Assert.False(catalog[ModelCatalog.BgeM3Id].GetProperty("installed").GetBoolean());
        Assert.True(catalog[ModelCatalog.BgeM3Id].GetProperty("gpuMemoryBytes").GetInt64() > catalog[ModelCatalog.BgeM3Id].GetProperty("downloadBytes").GetInt64());
        Assert.Equal(4, catalog[ModelCatalog.Fp16ModelId].GetProperty("options").GetArrayLength());
    }

    [Fact]
    public async Task Changes_are_stored_audited_and_followed_by_the_plans()
    {
        var admin = await fixture.AdminAsync();
        var result = await JsonAsync(await admin.PutAsJsonAsync(Url + "/default", new { device = Amd }, Ct));
        Assert.True(result.GetProperty("changed").GetBoolean());
        Assert.Equal(Amd, result.GetProperty("device").GetString());
        Assert.Equal("AMD Radeon(TM) 890M Graphics", result.GetProperty("deviceName").GetString());
        var own = await JsonAsync(await admin.PutAsJsonAsync(Url + "/profiles/eh-fp16", new { device = "cpu" }, Ct));
        Assert.Equal(EmbeddingHardwareApplies.NextUse, own.GetProperty("applies").GetString());

        // Stored in the management database: a new store reads the same choices.
        var stored = await new EmbeddingHardwareStore(fixture.Services.GetRequiredService<IServiceScopeFactory>()).GetAsync(Ct);
        Assert.Equal(Amd, stored.Default);
        Assert.Equal("cpu", stored.For("eh-fp16"));

        var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
        var fp16 = overview.GetProperty("profiles").EnumerateArray().Single(p => p.GetProperty("profileId").GetString() == "eh-fp16");
        Assert.Equal("cpu", fp16.GetProperty("device").GetString());
        Assert.Equal(EmbeddingHardwareReasons.ChosenCpu, fp16.GetProperty("plan").GetProperty("reason").GetString());
        Assert.Equal("Profile", fp16.GetProperty("plan").GetProperty("source").GetString());

        // Back to the default; the same value again changes nothing.
        Assert.False((await JsonAsync(await admin.PutAsJsonAsync(Url + "/default", new { device = Amd }, Ct))).GetProperty("changed").GetBoolean());
        Assert.True((await JsonAsync(await admin.PutAsJsonAsync(Url + "/profiles/eh-fp16", new { device = (string?)null }, Ct))).GetProperty("changed").GetBoolean());
        await JsonAsync(await admin.PutAsJsonAsync(Url + "/default", new { device = "auto" }, Ct));

        var defaults = await AuditAsync("embedding-hardware.default-changed");
        Assert.Contains(defaults, a => a.Actor == "admin" && a.Details == $"auto → {Amd} (AMD Radeon(TM) 890M Graphics)");
        Assert.Contains(defaults, a => a.Details == $"{Amd} (AMD Radeon(TM) 890M Graphics) → auto");
        var profiles = await AuditAsync("embedding-hardware.profile-changed");
        Assert.Contains(profiles, a => a.Target == "eh-fp16" && a.Details == "default → cpu");
        Assert.Contains(profiles, a => a.Target == "eh-fp16" && a.Details == "cpu → default");
    }

    [Fact]
    public async Task Options_that_cannot_work_are_refused_with_the_reason()
    {
        var admin = await fixture.AdminAsync();
        foreach (var (path, device) in new[]
                 {
                     ("/default", "GPU 1"), ("/default", "gpu:uuid:0000"), ("/profiles/eh-fp16", "gpu:uuid:0000"), ("/profiles/eh-ollama", "cpu"),
                 })
        {
            var response = await admin.PutAsJsonAsync(Url + path, new { device }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(Url + "/profiles/no-such-profile", new { device = "cpu" }, Ct)).StatusCode);

        // A build without DirectML: no GPU can be chosen, the overview says why.
        fixture.Detector.Unsupported = EmbeddingHardwareReasons.NoDirectMl;
        try
        {
            var overview = await JsonAsync(await admin.GetAsync(Url + "?refresh=true", Ct));
            Assert.False(overview.GetProperty("gpuSelectable").GetBoolean());
            Assert.Equal(EmbeddingHardwareReasons.NoDirectMl, overview.GetProperty("gpuUnavailableReason").GetString());
            var refused = await admin.PutAsJsonAsync(Url + "/default", new { device = Nvidia }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("DirectML", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        finally
        {
            fixture.Detector.Unsupported = null;
            await admin.GetAsync(Url + "?refresh=true", Ct);
        }
    }
}
