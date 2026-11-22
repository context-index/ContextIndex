using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>
/// A model that does not run where its device setting says: the pinned device's name, where it runs now (null: not loaded, the pin cannot be
/// used for the next load), why (<see cref="GpuFallbackReasons"/>) and the technical detail. The model card shows it once, as one banner; the
/// device selector outside a card shows it under the selector.
/// </summary>
public sealed record ModelDeviceIssue(string Pinned, string? Running, string? Reason, string? Detail)
{
    /// <summary>The issue of a model, or null when it runs where it is pinned (or has no pin, or its pin changed and waits for a reload).</summary>
    /// <param name="cpu">The localized name of the CPU ("CPU").</param>
    public static ModelDeviceIssue? Of(ModelRuntimeStatus status, string cpu)
    {
        if (status.DevicePending || status.DevicePin is not { } pin) return null;
        var placement = status.Placement;
        var notice = status.PinNotice;
        var loaded = status.State is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating;
        if (loaded && placement is not null)
        {
            var running = placement.UsesGpu ? GpuNames.Short(placement.DeviceName ?? "GPU") : cpu;
            if (pin == ModelDevicePins.Cpu)
                return placement.UsesGpu ? new ModelDeviceIssue(cpu, running, null, null) : null;
            if (ModelDevicePins.DeviceIdOf(pin) is not { } id) return null;
            if (placement.UsesGpu && (placement.Pinned || placement.DeviceId == id || placement.Split.Any(s => s.DeviceId == id))) return null;
            // A replica that fell back (the backend's notice on an instance).
            var instance = status.Instances.Select(i => i.Placement).FirstOrDefault(p => p?.Notice is not null);
            return new ModelDeviceIssue(GpuNames.Short(status.DevicePinName ?? notice?.DeviceName ?? id), running,
                placement.Notice ?? instance?.Notice ?? notice?.Reason ?? placement.Reason, placement.NoticeDetail ?? instance?.NoticeDetail ?? notice?.Detail);
        }
        // Not loaded (or loading): the runtime's notice says that the pin cannot be used for the next load.
        if (notice is not null)
            return new ModelDeviceIssue(GpuNames.Short(status.DevicePinName ?? notice.DeviceName), null, notice.Reason, notice.Detail);
        return null;
    }
}
