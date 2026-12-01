// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Every user's settings of the top-bar contributions (document <c>extension-points.top-bar-settings</c>): user id → contribution key → field
/// key → values. Kept when a plugin is removed, unselected or its trial ends (the figures come back with the same settings).
/// </summary>
public sealed class TopBarSettingsDocument
{
    public Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> Users { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The host side of the extension point <c>top-bar-indicators</c> (<see cref="ITopBarIndicators"/>): passes the monitoring module's GPUs and
/// NPUs (stable keys of their stored history) and the user's settings to every contribution in use, checks and shortens what comes back and
/// shows nothing of a contribution that refuses (no licence), fails or is too slow (reported as a fallback). Settings are validated against
/// the contribution's own form, stored per user and audited.
/// </summary>
public sealed partial class TopBarIndicatorService(IExtensionPointResolver resolver, ExtensionStateStore state, IServiceScopeFactory scopes,
    ILogger<TopBarIndicatorService> logger, FeatureUsageCounters? usage = null, ResourceMonitor? monitor = null, MonitoringOptions? monitoring = null)
    : ITopBarIndicators
{
    public const string SettingsDocument = "top-bar-settings";
    public const int MaxFigures = 8;
    public const int MaxLabel = 32;
    public const int MaxValue = 24;
    public const int MaxDetail = 400;
    public const int MaxFields = 8;
    public const int MaxOptions = 64;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>The latest resource sample (null: the monitoring module's, as the resource indicator reads it; tests replace it).</summary>
    public Func<ResourceSnapshot?>? Snapshot { get; init; }

    public async Task<TopBarIndicatorsView> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!IsAdministrator(scope)) return TopBarIndicatorsView.Empty;
        var active = Active();
        if (active.Count == 0) return TopBarIndicatorsView.Empty;
        var (devices, timestamp) = Devices();
        var settings = await UserSettingsAsync(scope, cancellationToken);
        var contributions = new List<TopBarContributionView>();
        var replaced = new SortedSet<string>(StringComparer.Ordinal);
        // Contributions an administrator hid (Administration → Plugins → UI contributions) are shown to nobody.
        var hidden = UiContributionService.Hidden(state);
        foreach (var contribution in active)
        {
            if (hidden.Contains(contribution.Key)) continue;
            var request = Request(devices, timestamp, settings.GetValueOrDefault(contribution.Key));
            var result = await CallAsync(contribution, p => p.GetFiguresAsync(request, CancellationToken.None), cancellationToken);
            if (result is null) continue;
            contributions.Add(new TopBarContributionView(contribution.Key, contribution.PluginId, Name(contribution), Figures(contribution, result.Figures)));
            foreach (var figure in result.Replaces ?? []) if (TopBarBuiltInFigures.All.Contains(figure)) replaced.Add(figure);
        }
        return contributions.Count == 0 ? TopBarIndicatorsView.Empty : new TopBarIndicatorsView(contributions, [.. replaced]);
    }

    public async Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        var contribution = Find(key);
        var form = await FormAsync(scope, contribution, cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "top-bar-indicators.settings-opened");
        return new TopBarSettingsView(contribution.Key, Name(contribution), form);
    }

    public async Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        if (scope.IsReadOnlyApiKey) throw new AccessDeniedException("A read-only API key cannot change settings.");
        if (scope.UserId is not { Length: > 0 } userId) throw new AccessDeniedException("Settings of the top bar belong to a user account.");
        var contribution = Find(request.Key);
        var form = await FormAsync(scope, contribution, cancellationToken);
        var submitted = request.Values ?? new Dictionary<string, IReadOnlyList<string>>();
        var errors = Validate(form, submitted);
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
        Dictionary<string, List<string>> before = new(StringComparer.Ordinal), after = new(StringComparer.Ordinal);
        await state.UpdateAsync<TopBarSettingsDocument>(SettingsDocument, scope.DisplayName, document =>
        {
            if (!document.Users.TryGetValue(userId, out var mine)) document.Users[userId] = mine = new(StringComparer.Ordinal);
            var current = mine.GetValueOrDefault(contribution.Key) ?? new(StringComparer.Ordinal);
            before = current.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal);
            // Only the form's fields are kept; fields that were not submitted keep their stored values.
            var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var field in form.Fields)
            {
                if (submitted.TryGetValue(field.Key, out var values)) next[field.Key] = Normalize(field, values);
                else if (current.TryGetValue(field.Key, out var stored)) next[field.Key] = stored;
            }
            after = next;
            mine[contribution.Key] = next;
            return document;
        }, cancellationToken);
        var changes = form.Fields
            .Select(f => AuditChanges.Change(f.Label, Describe(f, before.GetValueOrDefault(f.Key) ?? f.Values.ToList()), Describe(f, after.GetValueOrDefault(f.Key) ?? f.Values.ToList())))
            .Where(c => c is not null).ToList();
        if (changes.Count > 0)
        {
            using var services = scopes.CreateScope();
            if (services.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "top-bar.settings-changed", Target = Clip(contribution.Key, 512),
                    Details = Clip(string.Join("; ", changes), 2000),
                }, cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, "top-bar-indicators.settings-saved");
        }
        return new TopBarSettingsView(contribution.Key, Name(contribution), await FormAsync(scope, contribution, cancellationToken));
    }

    /// <summary>The GPUs and NPUs of a resource sample as contributions see them (stable keys, memory figure, history metric names).</summary>
    public static IReadOnlyList<TopBarDevice> Devices(ResourceSnapshot? snapshot)
    {
        if (snapshot is null || snapshot.Gpus.Count == 0) return [];
        var keys = GpuDeviceHistory.Keys(snapshot.Gpus);
        return snapshot.Gpus.Select(g =>
        {
            var key = keys.TryGetValue(g.Id, out var k) ? k : "";
            var memory = GpuDeviceHistory.MemoryFigure(g);
            return new TopBarDevice(key, g.Name, g.Kind, g.DeviceType, g.Vendor, g.HasUtilization, g.UtilizationPercent, memory?.Percent, memory?.Used,
                memory?.Total, memory?.Shared ?? false, g.TemperatureCelsius, GpuDeviceHistory.Utilization(key), GpuDeviceHistory.Memory(key));
        }).Where(d => d.Key.Length > 0).ToList();
    }

    private (IReadOnlyList<TopBarDevice> Devices, DateTimeOffset Timestamp) Devices()
    {
        try
        {
            var snapshot = Snapshot is { } custom ? custom() : monitor?.Latest ?? (monitoring?.Enabled == true ? monitor?.SampleNow() : null);
            return (Devices(snapshot), snapshot?.Timestamp ?? DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The resource sample for the top bar could not be read");
            return ([], DateTimeOffset.UtcNow);
        }
    }

    private IReadOnlyList<ActiveExtension<ITopBarIndicatorProvider>> Active()
    {
        try { return resolver.ResolveAll<ITopBarIndicatorProvider>(PluginExtensionPoints.TopBarIndicators); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The top-bar contributions could not be resolved");
            return [];
        }
    }

    private ActiveExtension<ITopBarIndicatorProvider> Find(string? key) =>
        Active().FirstOrDefault(a => string.Equals(a.Key, key?.Trim(), StringComparison.Ordinal))
        ?? throw new NotFoundException("No top-bar contribution with this key is in use (installed, selected and licensed).");

    private async Task<TopBarSettingsForm> FormAsync(AccessScope scope, ActiveExtension<ITopBarIndicatorProvider> contribution, CancellationToken cancellationToken)
    {
        var (devices, timestamp) = Devices();
        var settings = await UserSettingsAsync(scope, cancellationToken);
        var request = Request(devices, timestamp, settings.GetValueOrDefault(contribution.Key));
        var form = await CallAsync(contribution, p => p.GetSettingsAsync(request, CancellationToken.None), cancellationToken)
                   ?? throw new NotFoundException("The top-bar contribution offers no settings now (not licensed, failed or too slow).");
        return Check(form);
    }

    private async Task<Dictionary<string, Dictionary<string, List<string>>>> UserSettingsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (scope.UserId is not { Length: > 0 } userId) return new(StringComparer.Ordinal);
        try
        {
            var document = await state.GetAsync<TopBarSettingsDocument>(SettingsDocument, cancellationToken);
            return document.Users.GetValueOrDefault(userId) ?? new(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The top-bar settings could not be read");
            return new(StringComparer.Ordinal);
        }
    }

    private static TopBarIndicatorRequest Request(IReadOnlyList<TopBarDevice> devices, DateTimeOffset timestamp, Dictionary<string, List<string>>? settings) =>
        new(devices, (settings ?? []).ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.ToList(), StringComparer.Ordinal),
            CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en", timestamp);

    /// <summary>
    /// One call of a contribution: on the thread pool (a plugin that blocks cannot hold the caller), at most <see cref="Timeout"/>. A refusal
    /// (no licence) means "not shown" silently; a failure, a timeout or no answer is reported as a fallback. Null: nothing to show.
    /// </summary>
    private async Task<T?> CallAsync<T>(ActiveExtension<ITopBarIndicatorProvider> contribution, Func<ITopBarIndicatorProvider, Task<T>> call,
        CancellationToken cancellationToken) where T : class
    {
        try
        {
            var result = await Task.Run(() => call(contribution.Extension), CancellationToken.None).WaitAsync(Timeout, cancellationToken);
            if (result is null) resolver.ReportFallback(PluginExtensionPoints.TopBarIndicators, contribution.Key, "no answer");
            return result;
        }
        catch (PluginWorkRefusedException)
        {
            return null;
        }
        catch (TimeoutException)
        {
            resolver.ReportFallback(PluginExtensionPoints.TopBarIndicators, contribution.Key, $"slower than {Timeout.TotalSeconds:0} s");
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Top-bar contribution {Key} failed", contribution.Key);
            resolver.ReportFallback(PluginExtensionPoints.TopBarIndicators, contribution.Key, ex.GetType().Name + ": " + Clip(ex.Message, 200));
            return null;
        }
    }

    /// <summary>The figures with valid keys and shortened texts (at most <see cref="MaxFigures"/>, unique keys).</summary>
    private static List<TopBarFigure> Figures(ActiveExtension<ITopBarIndicatorProvider> contribution, IReadOnlyList<TopBarFigure>? figures)
    {
        var list = new List<TopBarFigure>();
        foreach (var figure in figures ?? [])
        {
            if (figure is null || figure.Key is not { Length: <= 80 } || !FigureKey().IsMatch(figure.Key) || list.Any(f => f.Key == figure.Key) || string.IsNullOrWhiteSpace(figure.Label)) continue;
            var percent = figure.Percent is { } p && double.IsFinite(p) ? Math.Clamp(p, 0, 100) : (double?)null;
            list.Add(new TopBarFigure(figure.Key!, Ellipsis(Plain(figure.Label), MaxLabel), percent, figure.Value is null ? null : Ellipsis(Plain(figure.Value), MaxValue),
                figure.Detail is null ? null : Ellipsis(Plain(figure.Detail), MaxDetail), figure.Status == "warning" ? "warning" : null));
            if (list.Count == MaxFigures) break;
        }
        return list;
    }

    /// <summary>The form with valid fields only (keys, kinds, options, ranges, patterns; shortened texts).</summary>
    internal static TopBarSettingsForm Check(TopBarSettingsForm form)
    {
        var fields = new List<TopBarSettingField>();
        foreach (var field in form.Fields ?? [])
        {
            if (field is null || !FieldKey().IsMatch(field.Key ?? "") || fields.Any(f => f.Key == field.Key)) continue;
            if (!TopBarSettingKinds.All.Contains(field.Kind ?? "")) continue;
            var label = Ellipsis(Plain(field.Label ?? field.Key!), 120);
            var help = field.Help is null ? null : Ellipsis(Plain(field.Help), 400);
            if (field.Kind is TopBarSettingKinds.Number or TopBarSettingKinds.Text)
            {
                if (CheckScalar(field, label, help) is { } scalar) fields.Add(scalar);
                if (fields.Count == MaxFields) break;
                continue;
            }
            var options = (field.Options ?? []).Where(o => o is not null && o.Value is { Length: > 0 and <= 100 } && !string.IsNullOrWhiteSpace(o.Label))
                .DistinctBy(o => o.Value, StringComparer.Ordinal).Take(MaxOptions)
                .Select(o => new TopBarSettingOption(o.Value, Ellipsis(Plain(o.Label), 120), o.Detail is null ? null : Ellipsis(Plain(o.Detail), 200))).ToList();
            if (field.Kind == TopBarSettingKinds.Choice && options.Count == 0) continue;
            var values = (field.Values ?? []).Where(v => options.Any(o => o.Value == v)).Distinct(StringComparer.Ordinal).ToList();
            if (field.Kind == TopBarSettingKinds.Choice) values = values.Count > 0 ? [values[0]] : [options[0].Value];
            fields.Add(new TopBarSettingField(field.Key!, label, field.Kind!, options, values, help, field.ShownWhenField, field.ShownWhenValue));
            if (fields.Count == MaxFields) break;
        }
        return new TopBarSettingsForm(Ellipsis(Plain(form.Title ?? ""), 120), form.Description is null ? null : Ellipsis(Plain(form.Description), 600), fields);
    }

    /// <summary>A number or text field with sane limits and a valid current value (null: left out, e.g. an invalid pattern or range).</summary>
    private static TopBarSettingField? CheckScalar(TopBarSettingField field, string label, string? help)
    {
        var shaped = new TopBarSettingField(field.Key!, label, field.Kind!, [], [], help, field.ShownWhenField, field.ShownWhenValue) { Required = field.Required };
        if (field.Kind == TopBarSettingKinds.Number)
        {
            static double? Finite(double? v) => v is { } d && double.IsFinite(d) ? d : null;
            var min = Finite(field.Min);
            var max = Finite(field.Max);
            var step = Finite(field.Step) is { } st && st > 0 ? st : (double?)null;
            if (min is { } lo && max is { } hi && lo > hi) return null;
            shaped = shaped with
            {
                Min = min, Max = max, Step = step,
                Unit = string.IsNullOrWhiteSpace(field.Unit) ? null : Ellipsis(Plain(field.Unit), 24),
            };
        }
        else
        {
            var pattern = string.IsNullOrWhiteSpace(field.Pattern) ? null : field.Pattern;
            if (pattern is not null && (pattern.Length > TopBarSettingLimits.MaxPatternLength || FullMatch(pattern) is null)) return null;
            shaped = shaped with
            {
                MaxLength = Math.Clamp(field.MaxLength ?? TopBarSettingLimits.DefaultTextLength, 1, TopBarSettingLimits.MaxTextLength), Pattern = pattern,
            };
        }
        // The current value: the first one if it is valid, else none (the form shows an empty field).
        var current = (field.Values ?? []).FirstOrDefault();
        var normalized = current is null ? null : NormalizeScalar(shaped, current);
        return shaped with { Values = normalized is { Length: > 0 } && ScalarError(shaped, normalized) is null ? [normalized] : [] };
    }

    /// <summary>Field key → messages for values the form does not allow (options, one value, range and step, length and pattern).</summary>
    internal static Dictionary<string, string[]> Validate(TopBarSettingsForm form, IReadOnlyDictionary<string, IReadOnlyList<string>> submitted)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, values) in submitted)
        {
            var field = form.Fields.FirstOrDefault(f => f.Key == key);
            if (field is null)
            {
                errors[Clip(key ?? "", 40)] = ["This setting does not exist."];
                continue;
            }
            var list = values ?? [];
            if (field.Kind is TopBarSettingKinds.Number or TopBarSettingKinds.Text)
            {
                if (list.Count > 1) errors[key] = [ServiceMessages.PluginSettingOneValue];
                else if (ScalarError(field, NormalizeScalar(field, list.Count == 0 ? "" : list[0] ?? "")) is { } error) errors[key] = [error];
            }
            else if (list.Count > MaxOptions) errors[key] = [$"At most {MaxOptions} values."];
            else if (field.Kind == TopBarSettingKinds.Choice && list.Count != 1) errors[key] = ["Choose exactly one option."];
            else if (list.FirstOrDefault(v => field.Options.All(o => o.Value != v)) is { } unknown)
                errors[key] = [$"'{Clip(unknown ?? "", 100)}' is not one of the options."];
        }
        return errors;
    }

    /// <summary>The error of a number's or text's normalized value, or null (an empty value is allowed unless the field is required).</summary>
    internal static string? ScalarError(TopBarSettingField field, string value)
    {
        if (value.Length == 0) return field.Required ? ServiceMessages.PluginSettingRequired : null;
        if (field.Kind == TopBarSettingKinds.Number)
        {
            if (!TryNumber(value, out var number)) return ServiceMessages.PluginSettingNotANumber;
            if (field.Min is { } min && number < min) return ServiceMessages.Format(ServiceMessages.PluginSettingMin, Invariant(min));
            if (field.Max is { } max && number > max) return ServiceMessages.Format(ServiceMessages.PluginSettingMax, Invariant(max));
            if (field.Step is { } step)
            {
                var origin = field.Min ?? 0;
                var steps = (number - origin) / step;
                if (Math.Abs(steps - Math.Round(steps)) > 1e-9 * Math.Max(1, Math.Abs(steps)))
                    return ServiceMessages.Format(ServiceMessages.PluginSettingStep, Invariant(step), Invariant(origin));
            }
            return null;
        }
        var limit = field.MaxLength ?? TopBarSettingLimits.DefaultTextLength;
        if (value.Length > limit) return ServiceMessages.Format(ServiceMessages.PluginSettingTooLong, limit);
        if (field.Pattern is { } pattern)
        {
            try
            {
                if (FullMatch(pattern) is not { } regex || !regex.IsMatch(value)) return ServiceMessages.PluginSettingPattern;
            }
            catch (RegexMatchTimeoutException)
            {
                return ServiceMessages.PluginSettingPattern;
            }
        }
        return null;
    }

    /// <summary>A number as stored (invariant, shortest round-trip form) or a text without control characters and surrounding spaces.</summary>
    internal static string NormalizeScalar(TopBarSettingField field, string value)
    {
        if (field.Kind == TopBarSettingKinds.Number)
        {
            var trimmed = value.Trim();
            return TryNumber(trimmed, out var number) ? Invariant(number) : trimmed;
        }
        return new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
    }

    private static bool TryNumber(string text, out double number) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    private static string Invariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The pattern anchored to the whole value with a time limit, or null when it does not compile.</summary>
    private static Regex? FullMatch(string pattern)
    {
        try { return new Regex("^(?:" + pattern + ")$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
        catch (ArgumentException) { return null; }
    }

    internal static List<string> Normalize(TopBarSettingField field, IReadOnlyList<string> values)
    {
        if (field.Kind is TopBarSettingKinds.Number or TopBarSettingKinds.Text)
            return values.Count > 0 && NormalizeScalar(field, values[0] ?? "") is { Length: > 0 } value ? [value] : [];
        // In the form's order (stable audit entries and stored documents).
        return field.Options.Select(o => o.Value).Where(v => values.Contains(v, StringComparer.Ordinal)).ToList();
    }

    /// <summary>
    /// The values as the user reads them in the audit entry ("Label (value)"): one text for a choice, a number (with its unit) or a text
    /// ("old → new"), a list for a multiple choice ("+added -removed").
    /// </summary>
    internal static object Describe(TopBarSettingField field, List<string> values)
    {
        if (field.Kind == TopBarSettingKinds.Number)
            return values.Count == 0 ? "(not set)" : field.Unit is { } unit ? values[0] + " " + unit : values[0];
        if (field.Kind == TopBarSettingKinds.Text) return values.Count == 0 ? "(not set)" : Ellipsis(values[0], 200);
        var texts = values.Select(v => field.Options.FirstOrDefault(o => o.Value == v) is { } option && option.Label != v ? $"{option.Label} ({v})" : v).ToList();
        return field.Kind == TopBarSettingKinds.Choice ? string.Join(", ", texts) : texts;
    }

    private static string Name(ActiveExtension<ITopBarIndicatorProvider> contribution)
    {
        try { return Ellipsis(Plain(contribution.Extension.DisplayName ?? contribution.Key), 120); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return contribution.Key; }
    }

    private static bool IsAdministrator(AccessScope scope) => scope.IsAuthenticated && scope.IsAdministrator;

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!IsAdministrator(scope)) throw new AccessDeniedException("Administrator permission is required.");
    }

    /// <summary>Plain text on one line: control characters removed, whitespace collapsed.</summary>
    internal static string Plain(string text) => Whitespace().Replace(new string(text.Where(c => !char.IsControl(c) || c == ' ').ToArray()), " ").Trim();

    internal static string Ellipsis(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;

    [GeneratedRegex("^[a-z0-9]+([.-][a-z0-9]+)*$")]
    private static partial Regex FigureKey();

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex FieldKey();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
