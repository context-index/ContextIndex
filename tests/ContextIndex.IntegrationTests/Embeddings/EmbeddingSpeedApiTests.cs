// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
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

/// <summary>
/// <c>/api/v1/admin/embedding-speed</c>: the expected speed of every catalog model and local profile on the CPU and both test GPUs (gated
/// like the hardware choice), measurements recorded through the device planner that replace the estimate and are stored in the management
/// database per machine, and the estimate of a described model (a Hugging Face search result). Administrators only.
/// </summary>
public sealed class EmbeddingSpeedApiTests(EmbeddingSpeedApiTests.Fixture fixture) : IClassFixture<EmbeddingSpeedApiTests.Fixture>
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
            await CreateUserAsync("es-reader", Roles.Reader);
            using var scope = Services.CreateScope();
            var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
            await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, "es-fp16", "e5 fp16"));
            await profiles.SaveAsync(new EmbeddingProfile
            {
                Id = "es-ollama", DisplayName = "Ollama", Provider = "ollama", Model = "bge-m3", Endpoint = "http://localhost:11434",
            });
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
    }

    private const string Url = "/api/v1/admin/embedding-speed";
    private const string Nvidia = "gpu:uuid:b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2";
    private const string Amd = "gpu:uuid:a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static Dictionary<string, JsonElement> Devices(JsonElement speed) =>
        speed.GetProperty("devices").EnumerateArray().ToDictionary(d => d.GetProperty("device").GetString()!);

    [Fact]
    public async Task Only_administrators_see_the_expected_speed()
    {
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        var reader = await fixture.LoginAsync("es-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Url + "/estimate?model=multilingual-e5-small", Ct)).StatusCode);
    }

    [Fact]
    public async Task Every_catalog_model_and_local_profile_gets_the_speed_on_the_cpu_and_each_gpu()
    {
        var admin = await fixture.AdminAsync();
        var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
        Assert.True(overview.GetProperty("typicalChunks").GetInt64() > 0);
        Assert.True(overview.GetProperty("cpuThreads").GetInt32() >= 1);
        Assert.Contains(overview.GetProperty("cpuIsa").GetString(), CpuIsaClasses.All);
        var models = overview.GetProperty("models").EnumerateArray().ToDictionary(m => m.GetProperty("modelId").GetString()!);
        Assert.Equal(ModelCatalog.Models.Select(m => m.Id), models.Keys);

        // fp16: fastest on the RTX 5080, estimated from the reference measurement; not allowed on the integrated GPU (GPU resets).
        var fp16 = Devices(models[ModelCatalog.Fp16ModelId]);
        Assert.Equal(["cpu", Nvidia, Amd], fp16.Keys);
        Assert.Equal(Nvidia, models[ModelCatalog.Fp16ModelId].GetProperty("fastest").GetString());
        Assert.True(fp16[Nvidia].GetProperty("fastest").GetBoolean());
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, fp16[Nvidia].GetProperty("confidence").GetString());
        Assert.Equal(EmbeddingHardwareReasons.IntegratedFp16, fp16[Amd].GetProperty("reason").GetString());
        Assert.False(fp16[Amd].GetProperty("available").GetBoolean());
        Assert.True(fp16[Nvidia].GetProperty("typicalSeconds").GetDouble() > 0);

        // Server profiles are not listed; the default and the fp16 profile with the device they are to run on.
        var profiles = overview.GetProperty("profiles").EnumerateArray().ToDictionary(p => p.GetProperty("profileId").GetString()!);
        Assert.False(profiles.ContainsKey("es-ollama"));
        Assert.Equal(Nvidia, profiles["es-fp16"].GetProperty("device").GetString());
        Assert.Equal(Nvidia, profiles["es-fp16"].GetProperty("planned").GetProperty("device").GetString());
        Assert.Equal("cpu", profiles[ModelCatalog.DefaultProfileId].GetProperty("device").GetString());
    }

    [Fact]
    public async Task A_gpu_that_cannot_be_used_has_no_speed_but_the_reason()
    {
        var admin = await fixture.AdminAsync();
        fixture.Detector.Unsupported = EmbeddingHardwareReasons.NoDirectMl;
        try
        {
            await admin.GetAsync("/api/v1/admin/embedding-hardware?refresh=true", Ct);
            var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
            var fp16 = overview.GetProperty("models").EnumerateArray().Single(m => m.GetProperty("modelId").GetString() == ModelCatalog.Fp16ModelId);
            Assert.Equal(["cpu"], Devices(fp16).Keys);
            Assert.Equal(EmbeddingHardwareReasons.NoDirectMl, fp16.GetProperty("gpuUnavailableReason").GetString());
            Assert.Equal("cpu", fp16.GetProperty("fastest").GetString());
        }
        finally
        {
            fixture.Detector.Unsupported = null;
            await admin.GetAsync("/api/v1/admin/embedding-hardware?refresh=true", Ct);
        }
    }

    [Fact]
    public async Task Measured_passages_replace_the_estimate_and_are_stored_per_machine()
    {
        const string model = ModelCatalog.ArcticEmbedId;
        var admin = await fixture.AdminAsync();
        var planner = fixture.Services.GetRequiredService<IEmbeddingDevicePlanner>();
        var profile = ModelCatalog.CreateProfile(ModelCatalog.Find(model)!, "es-arctic", "Arctic");
        var threads = EmbeddingSpeedMachine.Current().IndexingThreads;
        // Three indexing calls: 300 chunks in 20 seconds (15 chunks/s) on the CPU.
        foreach (var (chunks, seconds) in new[] { (100, 5.0), (120, 8.0), (80, 7.0) })
            planner.Measured(profile, new EmbeddingSpeedSample(model, null, threads, chunks, chunks * 200, seconds));

        var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
        var cpu = Devices(overview.GetProperty("models").EnumerateArray().Single(m => m.GetProperty("modelId").GetString() == model))["cpu"];
        Assert.Equal(EmbeddingSpeedConfidence.Measured, cpu.GetProperty("confidence").GetString());
        Assert.Equal(15, cpu.GetProperty("chunksPerSecond").GetDouble());
        Assert.Equal(15, cpu.GetProperty("measuredChunksPerSecond").GetDouble());
        Assert.Equal(300, cpu.GetProperty("measuredChunks").GetInt64());
        Assert.NotEqual(15, cpu.GetProperty("estimatedChunksPerSecond").GetDouble());

        // Stored in the management database under this machine's key (a hash, never the machine's name).
        var json = await StoredAsync();
        var stored = EmbeddingSpeedRecorder.Read(json).Measurements.Single(m => m.Model == model);
        Assert.Equal((EmbeddingSpeedRecorder.Host, "cpu", 300.0, 20.0, threads), (stored.Host, stored.Device, stored.Chunks, stored.Seconds, stored.Threads));
        Assert.DoesNotContain(Environment.MachineName, json!, StringComparison.OrdinalIgnoreCase);

        // Measurements of another machine sharing the database are not shown here.
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var row = await db.Settings.SingleAsync(s => s.Key == EmbeddingSpeedRecorder.Key, Ct);
            var data = EmbeddingSpeedRecorder.Read(row.Value);
            row.Value = JsonSerializer.Serialize(data with
            {
                Measurements = [.. data.Measurements, new StoredEmbeddingSpeed { Host = "other-machine", Model = ModelCatalog.BgeM3Id, Device = "cpu", Threads = threads, Chunks = 5_000, Seconds = 10 }],
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await db.SaveChangesAsync(Ct);
        }
        overview = await JsonAsync(await admin.GetAsync(Url, Ct));
        var bge = Devices(overview.GetProperty("models").EnumerateArray().Single(m => m.GetProperty("modelId").GetString() == ModelCatalog.BgeM3Id))["cpu"];
        Assert.NotEqual(EmbeddingSpeedConfidence.Measured, bge.GetProperty("confidence").GetString());
        Assert.False(bge.TryGetProperty("measuredChunksPerSecond", out var other) && other.ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public async Task A_described_model_is_a_rough_estimate_and_a_catalog_id_uses_the_catalog()
    {
        var admin = await fixture.AdminAsync();
        var described = await JsonAsync(await admin.GetAsync(Url + "/estimate?model=BAAI/bge-small-en-v1.5&parameters=33400000&precision=model_quantized.onnx&dimensions=384", Ct));
        Assert.Equal(EmbeddingPrecisions.Int8, described.GetProperty("precision").GetString());
        var devices = Devices(described);
        Assert.Equal(["cpu", Nvidia, Amd], devices.Keys);
        Assert.All(devices.Values, d => Assert.Equal(EmbeddingSpeedConfidence.Rough, d.GetProperty("confidence").GetString()));
        Assert.Equal(EmbeddingDeviceWarnings.CpuModel, devices[Nvidia].GetProperty("warning").GetString());

        // Too big for the integrated GPU's memory (a 12 GB fp32 file): not available, with the reason.
        var huge = Devices(await JsonAsync(await admin.GetAsync(Url + "/estimate?model=someone/huge&bytes=12000000000&precision=fp32", Ct)));
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, huge[Nvidia].GetProperty("reason").GetString());
        Assert.False(huge[Nvidia].GetProperty("available").GetBoolean());

        var catalog = await JsonAsync(await admin.GetAsync(Url + "/estimate?model=multilingual-e5-small", Ct));
        Assert.Equal(EmbeddingSpeedConfidence.Estimated, Devices(catalog)["cpu"].GetProperty("confidence").GetString());

        foreach (var query in new[] { "", "?model=x&parameters=0", "?model=x&dimensions=100000", "?model=" + new string('x', 201), "?model=x&bytes=-1" })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(Url + "/estimate" + query, Ct)).StatusCode);
    }

    private async Task<string?> StoredAsync()
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking()
            .Where(s => s.Key == EmbeddingSpeedRecorder.Key).Select(s => s.Value).SingleOrDefaultAsync(Ct);
    }
}
