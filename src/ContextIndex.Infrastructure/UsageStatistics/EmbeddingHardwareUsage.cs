using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>The hardware classes of the local embedding models in use (counts only: no model, profile, GPU name or device id).</summary>
/// <param name="Choices">Profiles per choice: <c>default-auto</c>, <c>default-cpu</c>, <c>default-gpu</c>, <c>own-auto</c>, <c>own-cpu</c>, <c>own-gpu</c>.</param>
/// <param name="Devices">Profiles per device they run on (the loaded model, else the plan): <c>cpu</c> or <c>gpu-&lt;vendor&gt;-&lt;kind&gt;</c>.</param>
/// <param name="Fallbacks">Profiles that wanted a GPU but run on the CPU or another GPU, per reason class.</param>
public sealed record EmbeddingHardwareUsageState(IReadOnlyDictionary<string, int> Choices, IReadOnlyDictionary<string, int> Devices, IReadOnlyDictionary<string, int> Fallbacks);

/// <summary>Counts the local embedding profiles in use (enabled, and the default or assigned to a project) by hardware class.</summary>
public static class EmbeddingHardwareUsage
{
    public static readonly IReadOnlyList<string> ChoiceClasses = ["default-auto", "default-cpu", "default-gpu", "own-auto", "own-cpu", "own-gpu"];

    public static readonly IReadOnlyList<string> VendorClasses = ["nvidia", "amd", "intel", "other"];

    public static readonly IReadOnlyList<string> KindClasses = ["discrete", "integrated", "other"];

    public static readonly IReadOnlyList<string> DeviceClasses =
        ["cpu", .. VendorClasses.SelectMany(vendor => KindClasses.Select(kind => $"gpu-{vendor}-{kind}"))];

    public static readonly IReadOnlyList<string> FallbackClasses =
    [
        EmbeddingHardwareReasons.UnsupportedOs, EmbeddingHardwareReasons.NoDirectMl, EmbeddingHardwareReasons.NoDevice, EmbeddingHardwareReasons.DeviceMissing,
        EmbeddingHardwareReasons.LoadFailed, EmbeddingHardwareReasons.DeviceLost, EmbeddingHardwareReasons.GpuMemory,
    ];

    /// <summary>"default-gpu", "own-cpu", ... for a profile's own choice (null: it follows <paramref name="defaultChoice"/>).</summary>
    public static string Choice(string? own, string defaultChoice)
    {
        var choice = own ?? defaultChoice;
        var kind = choice == EmbeddingDeviceChoices.Cpu ? "cpu" : EmbeddingDeviceChoices.DeviceIdOf(choice) is not null ? "gpu" : "auto";
        return (own is null ? "default-" : "own-") + kind;
    }

    /// <summary>"cpu" or "gpu-nvidia-discrete" (vendor by PCI vendor id, kind as detected).</summary>
    public static string Device(EmbeddingGpu? gpu)
    {
        if (gpu is null) return "cpu";
        var vendor = gpu.VendorId switch
        {
            0x10DE => "nvidia",
            0x1002 or 0x1022 => "amd",
            0x8086 => "intel",
            _ => "other",
        };
        var kind = gpu.Kind switch
        {
            GpuDeviceKind.Discrete => "discrete",
            GpuDeviceKind.Integrated => "integrated",
            _ => "other",
        };
        return $"gpu-{vendor}-{kind}";
    }

    public static async Task<EmbeddingHardwareUsageState> CountAsync(IServiceProvider services, ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var choices = ChoiceClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var devices = DeviceClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var fallbacks = FallbackClasses.ToDictionary(c => c, _ => 0, StringComparer.Ordinal);
        var result = new EmbeddingHardwareUsageState(
            new SortedDictionary<string, int>(choices, StringComparer.Ordinal), new SortedDictionary<string, int>(devices, StringComparer.Ordinal),
            new SortedDictionary<string, int>(fallbacks, StringComparer.Ordinal));
        if (services.GetService<EmbeddingHardwareStore>() is not { } store || services.GetService<EmbeddingHardwareProbe>() is not { } probe) return result;
        var settings = await store.GetAsync(cancellationToken);
        var environment = await probe.GetAsync(false, cancellationToken);
        var executions = (services.GetService<IEmbeddingDevicePlanner>() as EmbeddingDevicePlanner)?.Executions ?? new Dictionary<string, EmbeddingExecution>();
        var used = await db.Projects.AsNoTracking().Where(p => p.EmbeddingProfileId != null).Select(p => p.EmbeddingProfileId!).Distinct().ToListAsync(cancellationToken);
        var profiles = await db.EmbeddingProfiles.AsNoTracking().Where(p => p.Enabled && p.Provider == "onnx").ToListAsync(cancellationToken);
        foreach (var profile in profiles.Where(p => p.IsDefault || used.Contains(p.Id)))
        {
            var plan = EmbeddingHardwareResolver.Resolve(environment, settings, profile.Id, profile.Model);
            Count(result.Choices, Choice(settings.For(profile.Id), settings.Default));
            EmbeddingGpu? gpu;
            string? reason;
            if (executions.TryGetValue(profile.Id, out var execution) && execution.Loaded)
            {
                gpu = execution.OnGpu ? environment.Gpus.FirstOrDefault(g => g.AdapterIndex == execution.AdapterIndex) ?? plan.Gpu : null;
                reason = execution.Reason;
            }
            else
            {
                gpu = plan.Gpu;
                reason = plan.Reason;
            }
            Count(result.Devices, Device(gpu));
            if (reason is not null && result.Fallbacks.ContainsKey(reason)) Count(result.Fallbacks, reason);
        }
        return result;

        static void Count(IReadOnlyDictionary<string, int> counts, string key) => ((IDictionary<string, int>)counts)[key] = counts[key] + 1;
    }
}
