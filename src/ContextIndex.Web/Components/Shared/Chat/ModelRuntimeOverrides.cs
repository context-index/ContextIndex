using ContextIndex.Modules.Chat;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Changes one model's own runtime settings in the settings draft.</summary>
public static class ModelRuntimeOverrides
{
    /// <summary>The runtime settings with <paramref name="value"/> as the model's own settings (an empty value removes the model's entry).</summary>
    public static ChatRuntimeSettings With(ChatRuntimeSettings runtime, string model, ModelRuntimeOverride value)
    {
        var map = new Dictionary<string, ModelRuntimeOverride>(runtime.Models, StringComparer.Ordinal);
        if (value.IsEmpty) map.Remove(model);
        else map[model] = value;
        return runtime with { Models = map };
    }
}
