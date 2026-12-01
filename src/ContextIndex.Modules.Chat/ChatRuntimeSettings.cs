// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// How the shared model runtime holds models: parallel chats per model, how many models may be loaded at once, the memory budget for them,
/// automatic loading and energy saving (idle timeouts and schedules), with per-model overrides. Part of <see cref="ChatSettings"/>.
/// The defaults are safe on small machines: one chat per model (no extra key/value cache), at most two loaded models within 75 % of the
/// memory, idle models unloaded after 30 minutes.
/// </summary>
public sealed record ChatRuntimeSettings
{
    public const int MaxParallelLimit = 16;
    public const int MaxSchedules = 20;
    public const int MaxModelOverrides = 200;

    /// <summary>Generations one model runs at the same time (each needs its own key/value cache for the context length).</summary>
    public int DefaultParallelChats { get; init; } = 1;
    /// <summary>Local models held in memory at the same time.</summary>
    public int MaxLoadedModels { get; init; } = 2;
    /// <summary>A model that is not loaded is loaded for the question that needs it (per model: <see cref="ModelRuntimeOverride.AutoLoad"/>).</summary>
    public bool AutoLoad { get; init; } = true;
    /// <summary>Share of the machine's memory (or the container limit) that loaded local models may reserve together, in percent.</summary>
    public int MemoryBudgetPercent { get; init; } = 75;
    /// <summary>
    /// When another model does not fit (memory budget or <see cref="MaxLoadedModels"/>), the least recently used idle model is unloaded to make
    /// room. A model that is generating or has waiting questions is never unloaded; "never unload" models neither. Off by default (a model
    /// that does not fit is refused, the loaded ones stay); worth turning on for switching between more models than fit in memory. Settings
    /// are stored as a whole record, so an install that saved its chat settings keeps the value it saved.
    /// </summary>
    public bool UnloadIdleForRoom { get; init; }
    /// <summary>Energy saving: the global idle timeout and the schedules apply (per-model timeouts always apply).</summary>
    public bool EnergySaving { get; init; } = true;
    /// <summary>An idle model is unloaded after this many minutes (while <see cref="EnergySaving"/> is on).</summary>
    public int IdleUnloadMinutes { get; init; } = 30;
    /// <summary>Times in which idle models are unloaded (server time zone), e.g. every night after 20:00 or at weekends.</summary>
    public IReadOnlyList<EnergySchedule> Schedules { get; init; } = [];
    /// <summary>Model reference → overrides of the defaults above.</summary>
    public IReadOnlyDictionary<string, ModelRuntimeOverride> Models { get; init; } = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal);

    public ModelRuntimeOverride For(string model) => Models.TryGetValue(model, out var value) ? value : ModelRuntimeOverride.None;

    /// <summary>Parallel chats of a model (its override, else the default).</summary>
    public int ParallelChats(string model) => Math.Clamp(For(model).MaxParallelChats ?? DefaultParallelChats, 1, MaxParallelLimit);

    /// <summary>The model is loaded automatically when a question needs it.</summary>
    public bool AutoLoadAllowed(string model) => For(model).AutoLoad ?? AutoLoad;

    /// <summary>Idle minutes after which the model is unloaded; null: never by idle time ("never unload", or energy saving off without an own timeout).</summary>
    public int? IdleMinutes(string model)
    {
        var own = For(model);
        if (own.NeverUnload) return null;
        if (own.IdleUnloadMinutes is { } minutes) return minutes;
        return EnergySaving ? IdleUnloadMinutes : null;
    }

    /// <summary>The schedules unload this model (energy saving on, not excluded, not "never unload").</summary>
    public bool SchedulesApply(string model) => EnergySaving && !For(model).NeverUnload && !For(model).IgnoreSchedules;

    /// <summary>The first enabled schedule whose window contains <paramref name="local"/> (server time).</summary>
    public EnergySchedule? ActiveSchedule(DateTime local) => EnergySaving ? Schedules.FirstOrDefault(s => s.Enabled && s.Contains(local)) : null;

    /// <summary>The next start of an enabled schedule after <paramref name="local"/> (server time); null without schedules.</summary>
    public (EnergySchedule Schedule, DateTime Start)? NextSchedule(DateTime local)
    {
        if (!EnergySaving) return null;
        (EnergySchedule, DateTime)? next = null;
        foreach (var schedule in Schedules.Where(s => s.Enabled))
            if (schedule.NextStart(local) is { } start && (next is null || start < next.Value.Item2)) next = (schedule, start);
        return next;
    }

    internal void Validate(Action<bool, string, string> check)
    {
        check(DefaultParallelChats is >= 1 and <= MaxParallelLimit, "Runtime.DefaultParallelChats", ServiceMessages.Format(ServiceMessages.ChatRange, 1, MaxParallelLimit));
        check(MaxLoadedModels is >= 1 and <= 16, "Runtime.MaxLoadedModels", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 16));
        check(MemoryBudgetPercent is >= 20 and <= 95, "Runtime.MemoryBudgetPercent", ServiceMessages.Format(ServiceMessages.ChatRange, 20, 95));
        check(IdleUnloadMinutes is >= 1 and <= 10080, "Runtime.IdleUnloadMinutes", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 10080));
        check(Schedules.Count <= MaxSchedules, "Runtime.Schedules", ServiceMessages.Format(ServiceMessages.ChatRange, 0, MaxSchedules));
        for (var i = 0; i < Schedules.Count; i++)
            check(Schedules[i].IsValid, $"Runtime.Schedules[{i}]", ServiceMessages.ChatScheduleInvalid);
        check(Models.Count <= MaxModelOverrides, "Runtime.Models", ServiceMessages.Format(ServiceMessages.ChatRange, 0, MaxModelOverrides));
        foreach (var (model, value) in Models)
        {
            check(ChatModelRef.TryParse(model, out _), $"Runtime.Models[{model}]", ServiceMessages.ChatModelRefInvalid);
            check(value.MaxParallelChats is null or >= 1 and <= MaxParallelLimit, $"Runtime.Models[{model}].MaxParallelChats",
                ServiceMessages.Format(ServiceMessages.ChatRange, 1, MaxParallelLimit));
            check(value.IdleUnloadMinutes is null or >= 1 and <= 10080, $"Runtime.Models[{model}].IdleUnloadMinutes", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 10080));
            check(Runtime.ModelDevicePins.IsValid(value.Device), $"Runtime.Models[{model}].Device", ServiceMessages.ChatDevicePinInvalid);
            check(value.DeviceName is null || (value.DeviceName.Length <= 200 && !value.DeviceName.Any(char.IsControl)), $"Runtime.Models[{model}].Device",
                ServiceMessages.ChatDevicePinInvalid);
            check(value.PlacementStrategy is null || Core.Plugins.ModelPlacementApi.IsValidStrategyId(value.PlacementStrategy), $"Runtime.Models[{model}].PlacementStrategy",
                ServiceMessages.ChatPlacementStrategyInvalid);
            var placement = value.PlacementSettings;
            check(placement is null || (placement.Count <= Core.Plugins.ModelPlacementApi.MaxSettingFields
                                        && placement.All(p => Core.Plugins.ModelPlacementApi.IsValidSettingKey(p.Key) && p.Value is { Length: <= 500 } && !p.Value.Any(char.IsControl))),
                $"Runtime.Models[{model}].PlacementSettings", ServiceMessages.ChatPlacementSettingsInvalid);
        }
    }

    /// <summary>The model's own device setting: <see cref="Runtime.ModelDevicePins.Cpu"/>, a GPU pin, or null (automatic: the global choice).</summary>
    public string? DevicePin(string model) => For(model).Device;
}

/// <summary>Runtime settings of one model; null values use the defaults of <see cref="ChatRuntimeSettings"/>.</summary>
public sealed record ModelRuntimeOverride
{
    public static ModelRuntimeOverride None { get; } = new();

    /// <summary>Parallel chats of this model (1-16).</summary>
    public int? MaxParallelChats { get; init; }
    /// <summary>"Load automatically when needed" for this model.</summary>
    public bool? AutoLoad { get; init; }
    /// <summary>Its own idle timeout (longer or shorter than the global one); applies also while energy saving is off.</summary>
    public int? IdleUnloadMinutes { get; init; }
    /// <summary>Never unloaded by energy saving or to make room (only an administrator's eject unloads it).</summary>
    public bool NeverUnload { get; init; }
    /// <summary>The schedules do not unload this model (its idle timeout still applies).</summary>
    public bool IgnoreSchedules { get; init; }
    /// <summary>
    /// Where the model runs: null = automatic (the global GPU choice), <c>cpu</c> = CPU only, <c>gpu:&lt;stable id&gt;</c> = that GPU
    /// (<see cref="Runtime.ModelDevicePins"/>, <see cref="Runtime.GpuDevice.StableId"/>). A pinned GPU that is missing falls back to automatic
    /// placement with the reason in the status.
    /// </summary>
    public string? Device { get; init; }
    /// <summary>The pinned GPU's name when it was chosen (shown while the GPU is missing).</summary>
    public string? DeviceName { get; init; }
    /// <summary>A placement strategy of a <c>model-placement</c> plugin (its id); null: the built-in automatic placement.</summary>
    public string? PlacementStrategy { get; init; }
    /// <summary>The values of the strategy's own settings fields.</summary>
    public IReadOnlyDictionary<string, string>? PlacementSettings { get; init; }

    public bool IsEmpty => MaxParallelChats is null && AutoLoad is null && IdleUnloadMinutes is null && !NeverUnload && !IgnoreSchedules && Device is null
                           && PlacementStrategy is null && (PlacementSettings is null || PlacementSettings.Count == 0);
}

/// <summary>
/// A time window in the server's time zone in which idle models are unloaded: on the given weekdays from <see cref="From"/> to <see cref="To"/>
/// (crossing midnight when <see cref="To"/> is earlier; the same time means the whole day). A model counts as idle after
/// <see cref="MinIdleMinutes"/> without a question, so a user chatting at night does not reload the model for every question.
/// </summary>
public sealed record EnergySchedule
{
    public string Name { get; init; } = "";
    /// <summary>Weekdays on which the window starts.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; init; } = [];
    /// <summary>Start, <c>HH:mm</c>.</summary>
    public string From { get; init; } = "20:00";
    /// <summary>End, <c>HH:mm</c> (earlier than <see cref="From"/>: the next day; equal: 24 hours).</summary>
    public string To { get; init; } = "06:00";
    /// <summary>Minutes without a question before a model is unloaded inside the window.</summary>
    public int MinIdleMinutes { get; init; } = 5;
    public bool Enabled { get; init; } = true;

    public bool IsValid =>
        Name.Trim().Length is >= 1 and <= 60 && !Name.Any(char.IsControl) && Days.Count is >= 1 and <= 7 && Days.Distinct().Count() == Days.Count
        && Days.All(d => Enum.IsDefined(d)) && TryParse(From, out _) && TryParse(To, out _) && MinIdleMinutes is >= 0 and <= 1440;

    /// <summary>"Nightly (20:00–06:00)".</summary>
    public string Label => $"{Name} ({From}–{To})";

    public static bool TryParse(string? value, out TimeSpan time) =>
        TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromDays(1);

    private TimeSpan Length
    {
        get
        {
            if (!TryParse(From, out var from) || !TryParse(To, out var to)) return TimeSpan.Zero;
            var length = to - from;
            return length <= TimeSpan.Zero ? length + TimeSpan.FromDays(1) : length;
        }
    }

    /// <summary>The window that started on a configured day (today or yesterday) contains <paramref name="local"/>.</summary>
    public bool Contains(DateTime local)
    {
        if (!IsValid || !TryParse(From, out var from)) return false;
        for (var back = 0; back <= 1; back++)
        {
            var day = local.Date.AddDays(-back);
            if (!Days.Contains(day.DayOfWeek)) continue;
            var start = day + from;
            if (local >= start && local < start + Length) return true;
        }
        return false;
    }

    /// <summary>The end of the window that contains <paramref name="local"/> (null when outside).</summary>
    public DateTime? EndOf(DateTime local)
    {
        if (!IsValid || !TryParse(From, out var from)) return null;
        for (var back = 0; back <= 1; back++)
        {
            var day = local.Date.AddDays(-back);
            if (!Days.Contains(day.DayOfWeek)) continue;
            var start = day + from;
            if (local >= start && local < start + Length) return start + Length;
        }
        return null;
    }

    /// <summary>The next start after <paramref name="local"/> within the next eight days.</summary>
    public DateTime? NextStart(DateTime local)
    {
        if (!IsValid || !TryParse(From, out var from)) return null;
        for (var ahead = 0; ahead <= 8; ahead++)
        {
            var day = local.Date.AddDays(ahead);
            if (Days.Contains(day.DayOfWeek) && day + from > local) return day + from;
        }
        return null;
    }
}
