using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// The process-wide hook through which the native llama.cpp setup asks the execution provider pack (<c>execution-providers</c> extension
/// point) for another build, once per process before the first chat model loads (set by the host; null: Vulkan or the CPU).
/// </summary>
public static class ChatNativeBackendHook
{
    public static Func<ChatNativeBackend?>? Selector { get; set; }

    public static Func<IReadOnlyList<GpuDevice>>? DeviceProbe { get; set; }

    public static IReadOnlyList<GpuDevice> Devices()
    {
        try { return DeviceProbe?.Invoke() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    public static ChatNativeBackend? Select()
    {
        try { return Selector?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
