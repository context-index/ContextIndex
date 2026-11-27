namespace ContextIndex.Core.Plugins;

public static partial class PluginExtensionPoints
{
    /// <summary>
    /// Figures a plugin adds to the top bar next to the resource indicator, with settings every user chooses for himself
    /// (<see cref="ITopBarIndicatorProvider"/>; for example the use of each GPU).
    /// </summary>
    public const string TopBarIndicators = "top-bar-indicators";
}

/// <summary>
/// Figures in the top bar (extension point <c>top-bar-indicators</c>), shown to administrators next to the resource indicator like
/// "CPU 24 % | RAM 18.4 GB". The host renders them (same style, a tooltip, the settings dialog), passes the monitoring module's devices and
/// the user's stored settings, stores and audits the settings, and shows nothing of a provider that fails, is too slow or is not licensed.
/// </summary>
/// <remarks>
/// Both methods are called every few seconds per signed-in administrator: they must be fast (no I/O) and side-effect free, and may throw
/// <see cref="PluginWorkRefusedException"/> (no usable licence): the host then shows nothing of the provider and keeps every setting.
/// Texts are plain text (never markup); the host shortens what is too long.
/// </remarks>
public interface ITopBarIndicatorProvider : IPluginExtension
{
    /// <summary>The figures for this user now (empty: nothing is shown).</summary>
    Task<TopBarIndicatorResult> GetFiguresAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// The settings the user can choose (the host renders them as a dialog, opened by clicking the figures). The host accepts only values the
    /// form offers and stores them per user (<see cref="TopBarIndicatorRequest.Settings"/> on the next calls).
    /// </summary>
    Task<TopBarSettingsForm> GetSettingsAsync(TopBarIndicatorRequest request, CancellationToken cancellationToken);
}

/// <summary>A GPU or NPU of the monitoring module (any vendor, integrated or discrete), in the monitor's order: the first GPU is the default one.</summary>
/// <param name="Key">
/// The device's stable key across restarts (12 hex digits; the key of its stored history), never the name in clear text. Settings refer to
/// devices by this key; a device that is not connected now is simply missing from the list.
/// </param>
/// <param name="Name">The device name as the operating system reports it ("NVIDIA GeForce RTX 4090").</param>
/// <param name="Kind">gpu or npu.</param>
/// <param name="DeviceType">discrete, integrated, npu or unknown.</param>
/// <param name="Vendor">nvidia, amd, intel, apple, qualcomm, microsoft, arm or other.</param>
/// <param name="HasUtilization">False when the operating system lists the device but reports no utilization for it.</param>
/// <param name="UtilizationPercent">The busiest engine's utilization (null on the first sample or without data).</param>
/// <param name="MemoryPercent">The memory figure of the device: dedicated memory for discrete GPUs, shared memory for integrated GPUs and NPUs (<paramref name="SharedMemory"/>).</param>
/// <param name="UtilizationMetric">The name of the device's stored utilization history (System monitor charts).</param>
/// <param name="MemoryMetric">The name of the device's stored memory history.</param>
public sealed record TopBarDevice(string Key, string Name, string Kind, string DeviceType, string Vendor, bool HasUtilization, double? UtilizationPercent,
    double? MemoryPercent, long? MemoryUsedBytes, long? MemoryTotalBytes, bool SharedMemory, double? TemperatureCelsius, string UtilizationMetric, string MemoryMetric);

/// <summary>What the host passes to a provider.</summary>
/// <param name="Devices">The GPUs and NPUs of the latest resource sample (empty without monitoring or devices).</param>
/// <param name="Settings">This user's stored settings for this provider: field key → values (empty: the provider's defaults).</param>
/// <param name="Culture">The user's UI culture ("en", "ar", ...), for number formats.</param>
/// <param name="Timestamp">When the sample was taken.</param>
public sealed record TopBarIndicatorRequest(IReadOnlyList<TopBarDevice> Devices, IReadOnlyDictionary<string, IReadOnlyList<string>> Settings, string Culture,
    DateTimeOffset Timestamp);

/// <summary>One figure: its label, then its value in bold ("RTX 4090 42 %").</summary>
/// <param name="Key">Stable within the provider (lower-case letters, digits, '.', '-'; at most 80 characters), e.g. the device key.</param>
/// <param name="Label">The short label ("RTX 4090"; at most 32 characters are shown).</param>
/// <param name="Percent">A percentage the host formats like the CPU figure (used when <paramref name="Value"/> is null).</param>
/// <param name="Value">The value as text ("–", "3.2 GB"); null: <paramref name="Percent"/>.</param>
/// <param name="Detail">The tooltip and accessible description (memory in use, the full name; at most 400 characters).</param>
/// <param name="Status">null or "warning" (shown like the indicator's warning state).</param>
public sealed record TopBarFigure(string Key, string Label, double? Percent = null, string? Value = null, string? Detail = null, string? Status = null);

/// <summary>The figures of a provider.</summary>
/// <param name="Replaces">
/// Built-in figures of the resource indicator this provider replaces while it is in use (<see cref="TopBarBuiltInFigures"/>); also when it shows
/// no figure (the user chose none).
/// </param>
public sealed record TopBarIndicatorResult(IReadOnlyList<TopBarFigure> Figures, IReadOnlyList<string>? Replaces = null);

/// <summary>The built-in figures of the resource indicator a provider can replace.</summary>
public static class TopBarBuiltInFigures
{
    /// <summary>"GPU 42 %": the busiest GPU's use.</summary>
    public const string Gpu = "gpu";

    public static IReadOnlyList<string> All { get; } = [Gpu];
}

/// <summary>The kinds of settings fields.</summary>
public static class TopBarSettingKinds
{
    /// <summary>Exactly one of the options (radio buttons).</summary>
    public const string Choice = "choice";

    /// <summary>Any number of the options (check boxes).</summary>
    public const string MultiSelect = "multi-select";
}

/// <summary>An option of a field.</summary>
/// <param name="Value">What is stored (at most 100 characters).</param>
/// <param name="Label">What the user reads.</param>
/// <param name="Detail">A second line (optional).</param>
public sealed record TopBarSettingOption(string Value, string Label, string? Detail = null);

/// <summary>A settings field.</summary>
/// <param name="Key">Stable key (lower-case letters, digits and '-'; at most 40 characters).</param>
/// <param name="Kind"><see cref="TopBarSettingKinds"/>.</param>
/// <param name="Values">The current values (the stored ones, or the provider's default).</param>
/// <param name="ShownWhenField">Show the field only while the choice field with this key has the value <paramref name="ShownWhenValue"/>.</param>
public sealed record TopBarSettingField(string Key, string Label, string Kind, IReadOnlyList<TopBarSettingOption> Options, IReadOnlyList<string> Values,
    string? Help = null, string? ShownWhenField = null, string? ShownWhenValue = null);

/// <summary>The settings dialog of a provider.</summary>
public sealed record TopBarSettingsForm(string Title, string? Description, IReadOnlyList<TopBarSettingField> Fields);
