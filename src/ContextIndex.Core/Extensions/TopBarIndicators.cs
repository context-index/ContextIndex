// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;

namespace ContextIndex.Core.Extensions;

/// <summary>The figures of one contribution of the extension point <c>top-bar-indicators</c>, checked and shortened by the host.</summary>
/// <param name="Key"><c>&lt;plugin id&gt;/&lt;extension id&gt;</c>.</param>
/// <param name="DisplayName">The contribution's name (the settings button's accessible name).</param>
public sealed record TopBarContributionView(string Key, string PluginId, string DisplayName, IReadOnlyList<TopBarFigure> Figures);

/// <summary>What the top bar shows besides the resource indicator for the current user.</summary>
/// <param name="Contributions">The contributions in use (also those that show no figure now: their settings stay reachable).</param>
/// <param name="Replaced">Built-in figures of the resource indicator a contribution replaces (<see cref="TopBarBuiltInFigures"/>).</param>
public sealed record TopBarIndicatorsView(IReadOnlyList<TopBarContributionView> Contributions, IReadOnlyList<string> Replaced)
{
    public static TopBarIndicatorsView Empty { get; } = new([], []);
}

/// <summary>The settings dialog of a contribution for the current user.</summary>
public sealed record TopBarSettingsView(string Key, string DisplayName, TopBarSettingsForm Form);

/// <summary>A settings change: field key → values. Fields that are left out keep their stored values.</summary>
public sealed record TopBarSettingsRequest(string Key, IReadOnlyDictionary<string, IReadOnlyList<string>>? Values);

/// <summary>
/// The host side of the extension point <c>top-bar-indicators</c> (administrators only, like the resource indicator): the figures of the
/// contributions in use with the user's settings, and the per-user settings (validated against the contribution's form, audited). A
/// contribution that fails, is too slow or is not licensed shows nothing; its settings are kept.
/// </summary>
public interface ITopBarIndicators
{
    /// <summary>The figures for <paramref name="scope"/>'s user (empty for other users than administrators). Never throws for a failing plugin.</summary>
    Task<TopBarIndicatorsView> GetAsync(AccessScope scope, CancellationToken cancellationToken);

    /// <summary>The settings dialog of a contribution in use (NotFoundException otherwise).</summary>
    Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken);

    /// <summary>Stores the user's settings of a contribution in use (validated, audited <c>top-bar.settings-changed</c> with old → new).</summary>
    Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken);
}
