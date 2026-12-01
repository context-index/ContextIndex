// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The embedding hardware in the usage statistics: the local embedding profiles in use counted per choice (default or own; automatic, CPU or
/// GPU), per device class they run on and per fallback reason, in the preview without profile, model, GPU names or ids; nothing while the
/// statistics are off.
/// </summary>
public sealed class EmbeddingHardwareUsageTests
{
    private sealed class SentinelDetector : IEmbeddingGpuDetector
    {
        public string? GpuUnsupported() => null;

        public IReadOnlyList<DxgiAdapter> Adapters() => [new(0, "Sentinel Card A", 0x10DE, 0x2C59, "0x00000000_0x00005e5e", 16L << 30, 16L << 30, false)];
    }

    [Theory]
    [InlineData("auto", "default-auto")]
    [InlineData("cpu", "default-cpu")]
    [InlineData("gpu:uuid:x", "default-gpu")]
    public void Choices_are_classified(string choice, string expected)
    {
        Assert.Equal(expected, EmbeddingHardwareUsage.Choice(null, choice));
        Assert.Equal(expected.Replace("default-", "own-", StringComparison.Ordinal), EmbeddingHardwareUsage.Choice(choice, "cpu"));
    }

    [Fact]
    public void Devices_are_classified_by_vendor_and_kind_only()
    {
        Assert.Equal("cpu", EmbeddingHardwareUsage.Device(null));
        Assert.Equal("gpu-amd-integrated", EmbeddingHardwareUsage.Device(new EmbeddingGpu
        {
            StableId = "x", Name = "AMD Radeon 890M", VendorId = 0x1002, Kind = ContextIndex.Modules.Chat.Runtime.GpuDeviceKind.Integrated,
        }));
        Assert.Equal("gpu-other-other", EmbeddingHardwareUsage.Device(new EmbeddingGpu { StableId = "x", Name = "Some GPU", VendorId = 0x1234 }));
        Assert.All(EmbeddingHardwareUsage.DeviceClasses, c => Assert.Matches("^(cpu|gpu-(nvidia|amd|intel|other)-(discrete|integrated|other))$", c));
    }

    [Fact]
    public async Task The_preview_counts_the_profiles_in_use_by_choice_device_and_fallback_without_names()
    {
        var receiver = new FakeUsageReceiver();
        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:UsageStatistics:Endpoint"] = FakeUsageReceiver.Endpoint },
            configureServices: s =>
            {
                s.AddHttpClient(UsageReceiverClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => receiver);
                s.RemoveAll<IEmbeddingGpuDetector>();
                s.AddSingleton<IEmbeddingGpuDetector, SentinelDetector>();
            });
        var service = env.Services.GetRequiredService<UsageStatisticsService>();
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            await profiles.ListAsync();
            await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, "sentinel-fp16", "Sentinel fp16"));
            await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, "sentinel-missing", "Sentinel missing"));
            // Not used by any project and not the default: not counted.
            await profiles.SaveAsync(ModelCatalog.CreateProfile(ModelCatalog.Find(ModelCatalog.Fp16ModelId)!, "sentinel-unused", "Sentinel unused"));
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Projects.Add(new Project { Id = "sentinel-project-a", Name = "Sentinel A", EmbeddingProfileId = "sentinel-fp16" });
            db.Projects.Add(new Project { Id = "sentinel-project-b", Name = "Sentinel B", EmbeddingProfileId = "sentinel-missing" });
            await db.SaveChangesAsync();
            return 0;
        });
        var gpu = (await env.Services.GetRequiredService<EmbeddingHardwareProbe>().GetAsync()).Gpus.Single();
        await env.Services.GetRequiredService<EmbeddingHardwareStore>().UpdateAsync(s => s with
        {
            Default = EmbeddingDeviceChoices.Gpu(gpu), DefaultDeviceName = gpu.Name,
            Profiles = new Dictionary<string, EmbeddingDeviceSetting>
            {
                ["sentinel-fp16"] = new() { Device = EmbeddingDeviceChoices.Cpu },
                ["sentinel-missing"] = new() { Device = "gpu:uuid:5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e5e", DeviceName = "Sentinel Card B" },
                ["sentinel-unused"] = new() { Device = EmbeddingDeviceChoices.Cpu },
            },
        }, "admin");

        await service.SetEnabledAsync(true, "test", null, CancellationToken.None);
        var preview = await service.PreviewJsonAsync(CancellationToken.None);
        using var json = JsonDocument.Parse(preview);
        var state = json.RootElement.GetProperty("state");
        static Dictionary<string, int> NonZero(JsonElement map) =>
            map.EnumerateObject().Where(p => p.Value.GetInt32() > 0).ToDictionary(p => p.Name, p => p.Value.GetInt32());
        Assert.Equal(new Dictionary<string, int> { ["default-gpu"] = 1, ["own-cpu"] = 1, ["own-gpu"] = 1 }, NonZero(state.GetProperty("embeddingDeviceChoices")));
        Assert.Equal(new Dictionary<string, int> { ["cpu"] = 1, ["gpu-nvidia-other"] = 2 }, NonZero(state.GetProperty("embeddingDevices")));
        Assert.Equal(new Dictionary<string, int> { ["device-missing"] = 1 }, NonZero(state.GetProperty("embeddingFallbacks")));
        // Every class is listed (zero included), so the receiver sees a complete distribution.
        Assert.Equal(EmbeddingHardwareUsage.DeviceClasses.Order(StringComparer.Ordinal), state.GetProperty("embeddingDevices").EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("sentinel", preview, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("5e5e", preview, StringComparison.Ordinal);

        // Off: nothing is built or sent.
        await service.SetEnabledAsync(false, "test", null, CancellationToken.None);
        await Assert.ThrowsAsync<UsageStatisticsUnavailableException>(() => service.SendAsync(manual: true, "admin", null, CancellationToken.None));
        Assert.Empty(receiver.Requests);
    }
}
