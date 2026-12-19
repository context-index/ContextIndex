// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>The contributions administrators hid (document <c>extension-points.ui-hidden</c>): contribution keys.</summary>
public sealed class UiHiddenDocument
{
    public List<string> Hidden { get; set; } = [];

    /// <summary>Who hid each contribution and when (contribution key → mark; missing for contributions hidden before this was recorded).</summary>
    public Dictionary<string, UiHiddenMark> Marks { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The stored values of the plugins' settings sections (document <c>extension-points.ui-settings</c>): user id → contribution key → field →
/// values, and contribution key → field → values for the installation. Kept while a plugin is inactive or unlicensed.
/// </summary>
public sealed class UiSettingsDocument
{
    public Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> Users { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, List<string>>> Global { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The host side of the extension point <c>ui-contributions</c> (<see cref="IUiContributions"/>). The host asks every selected, licensed
/// provider what it contributes and whether it is available for the user (cached for a few seconds), checks and shortens every answer, renders
/// the content with its own components (the Web project) and keeps the plugin out of the page when it refuses, fails or is too slow: a failing
/// contribution shows an error card and is reported as a fallback (logged and audited once an hour). Actions, settings and the hide list are
/// audited.
/// </summary>
/// <param name="plugins">The plugin runtime (null in tests without plugins): which plugins are active, their licence verdict and the change
/// notifications behind <see cref="Changed"/>.</param>
public sealed partial class UiContributionService(IExtensionPointResolver resolver, ExtensionStateStore state, IServiceScopeFactory scopes,
    ILogger<UiContributionService> logger, FeatureUsageCounters? usage = null, TimeProvider? time = null, PluginRuntime? plugins = null) : IUiContributions
{
    public const string HiddenDocument = "ui-hidden";
    public const string SettingsDocument = "ui-settings";
    public const int MaxContributions = 50;
    public const int MaxBlocks = 40;
    public static readonly TimeSpan AvailabilityTimeout = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan AvailabilityLifetime = TimeSpan.FromSeconds(5);

    /// <summary>The path of the download links (<c>/api/v1/ui-contributions/downloads/&lt;token&gt;</c>).</summary>
    public const string DownloadPath = "/api/v1/ui-contributions/downloads/";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly DownloadStore downloads = new();
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, Availability Value)> availability = new(StringComparer.Ordinal);

    private sealed record Availability(bool Available, IReadOnlySet<string> Unavailable, string? Reason);

    /// <summary>A checked contribution of a provider.</summary>
    private sealed record Entry(ActiveExtension<IUiContributionProvider> Provider, UiContribution Contribution, UiContributionView View);

    /// <summary>The hidden keys of a state store (also read by <see cref="TopBarIndicatorService"/>).</summary>
    public static IReadOnlySet<string> Hidden(ExtensionStateStore store)
    {
        try { return store.GetCached<UiHiddenDocument>(HiddenDocument).Hidden.ToHashSet(StringComparer.Ordinal); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return new HashSet<string>(StringComparer.Ordinal); }
    }

    public IReadOnlySet<string> HiddenKeys() => Hidden(state);

    public async Task<IReadOnlyList<UiContributionView>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken)
    {
        if (all) EnsureAdministrator(scope);
        var entries = await EntriesAsync(scope, cancellationToken);
        var views = entries.Select(e => e.View).Where(v => all || Visible(v, scope)).ToList();
        if (all) views.AddRange(TopBarIndicatorViews());
        return Sorted(views);
    }

    public async Task<IReadOnlyList<UiContributionView>> VisibleAsync(AccessScope scope, string kind, string? slot, string? projectId, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) return [];
        if (kind == UiContributionKinds.Section && slot == UiSlots.Project && (projectId is null || !scope.CanRead(projectId))) return [];
        var entries = await EntriesAsync(scope, cancellationToken, projectId);
        return Sorted(entries.Select(e => e.View).Where(v => v.Kind == kind && (slot is null || v.Slot == slot) && Visible(v, scope)));
    }

    public async Task<UiRenderedContribution> RenderAsync(AccessScope scope, string key, string? projectId, CancellationToken cancellationToken)
    {
        var entry = await FindAsync(scope, key, projectId, cancellationToken);
        if (entry.View.Kind is UiContributionKinds.Settings or UiContributionKinds.Theme)
            throw new NotFoundException("Settings sections and themes have no content; read the settings form or the theme style sheet instead.");
        var request = await RequestAsync(scope, entry, projectId, cancellationToken);
        var (content, failed) = await RenderContentAsync(scope, entry, request, cancellationToken);
        if (entry.View.Kind == UiContributionKinds.Page) usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.page-viewed");
        if (failed) usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.render-failed");
        return new UiRenderedContribution(entry.View, failed || content is null ? UiContent.Empty : Check(content, entry.View.Kind), failed);
    }

    public async Task<UiActionOutcome> InvokeAsync(AccessScope scope, UiActionRequest request, CancellationToken cancellationToken)
    {
        EnsureWriter(scope);
        var actionId = request.ActionId?.Trim() ?? "";
        var entry = await FindAsync(scope, request.Key, request.ProjectId, cancellationToken);
        var uiRequest = await RequestAsync(scope, entry, request.ProjectId, cancellationToken);
        // Only a button of the contribution's current content can be pressed (a plugin never receives action ids it did not offer).
        var (content, failed) = await RenderContentAsync(scope, entry, uiRequest, cancellationToken);
        var offered = failed || content is null ? [] : Check(content, entry.View.Kind).Blocks.OfType<UiButtons>().SelectMany(b => b.Items).Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        if (!offered.Contains(actionId)) throw new NotFoundException("The contribution does not offer this action now.");
        UiActionResult? result = null;
        string? error = null;
        try
        {
            result = await Task.Run(() => entry.Provider.Extension.InvokeActionAsync(uiRequest, actionId, CancellationToken.None), CancellationToken.None)
                .WaitAsync(CallTimeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (PluginWorkRefusedException) { error = "The plugin is not available (licence)."; }
        catch (TimeoutException) { error = $"The plugin did not answer within {CallTimeout.TotalSeconds:0} s."; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Action {Action} of UI contribution {Key} failed", LogText.OneLine(actionId), entry.View.Key);
            error = "The plugin's action failed.";
        }
        // A file the action generated: checked (type, name, size), kept for a few minutes and handed out as a link bound to the user.
        UiDownloadLink? link = null;
        string? fileDetails = null;
        if (error is null && result is { Failed: false, Download: { } download })
        {
            var (file, refused) = await ReadDownloadAsync(download, cancellationToken);
            if (file is null)
            {
                error = refused;
                usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.download-refused");
            }
            else
            {
                link = downloads.Issue(file with { Key = entry.View.Key }, scope.UserId ?? "", clock.GetUtcNow());
                fileDetails = $"file: {file.FileName} ({file.MediaType}, {file.Content.Length.ToString(CultureInfo.InvariantCulture)} bytes, sha256 {file.Sha256})";
                usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.download-issued");
                usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.download-type." + DownloadTypeMeter(file.MediaType));
            }
        }
        else if (result?.Download?.Stream is { } unused)
        {
            await unused.DisposeAsync();
        }
        var succeeded = error is null && result is { Failed: false };
        var message = error ?? (result?.Message is { } m ? TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(m), 300) : null);
        var changes = (result?.Changes ?? []).Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Field)).Take(20)
            .Select(c => AuditChanges.Change(Clip(c.Field, 80), Clip(c.Before ?? "", 200), Clip(c.After ?? "", 200))).Where(c => c is not null).ToList();
        await AuditAsync(scope, "ui-contribution.action", entry.View.Key, succeeded,
            $"action: {actionId}" + (changes.Count > 0 ? "; " + string.Join("; ", changes) : "") + (fileDetails is null ? "" : "; " + fileDetails)
            + (error is null ? "" : "; " + error), cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.action-invoked");
        return new UiActionOutcome(entry.View.Key, actionId, succeeded, message) { Download = succeeded ? link : null };
    }

    public async Task<UiDownloadFile> OpenDownloadAsync(AccessScope scope, string? token, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Sign in to download the file.");
        var file = downloads.Find(token, scope.UserId ?? "", clock.GetUtcNow());
        if (file is null)
        {
            usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.download-expired");
            throw new NotFoundException(ServiceMessages.PluginDownloadExpired);
        }
        var pluginId = file.Key.Split('/')[0];
        await AuditAsync(scope, "ui-contribution.file-downloaded", file.Key, true,
            $"plugin: {pluginId}; file: {file.FileName}; type: {file.MediaType}; size: {file.Content.Length.ToString(CultureInfo.InvariantCulture)} bytes; sha256: {file.Sha256}",
            cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.download-fetched");
        return file;
    }

    /// <summary>
    /// The stored values of every settings section of a plugin (all its ui-contributions providers): contribution id → field → values, the
    /// installation's and the user's own (the same shape as <see cref="UiRequest.Settings"/>; read for the plugin's MCP tools).
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>> PluginSettingsAsync(ExtensionStateStore store,
        string pluginId, string? userId, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>(StringComparer.Ordinal);
        var document = await store.GetAsync<UiSettingsDocument>(SettingsDocument, cancellationToken);
        void Add(Dictionary<string, Dictionary<string, List<string>>>? values, bool overwrite)
        {
            // Keys are <plugin id>/<extension id>/<contribution id>; ordinal order: the first provider wins a contribution id.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, fields) in (values ?? []).Where(v => v.Key.StartsWith(pluginId + "/", StringComparison.Ordinal)).OrderBy(v => v.Key, StringComparer.Ordinal))
            {
                var rest = key[(pluginId.Length + 1)..];
                var slash = rest.LastIndexOf('/');
                if (slash <= 0) continue;
                var id = rest[(slash + 1)..];
                if (!seen.Add(id) || (!overwrite && result.ContainsKey(id))) continue;
                result[id] = fields.ToDictionary(f => f.Key, f => (IReadOnlyList<string>)f.Value.ToList(), StringComparer.Ordinal);
            }
        }
        Add(document.Global, overwrite: false);
        if (userId is { Length: > 0 }) Add(document.Users.GetValueOrDefault(userId), overwrite: true);
        return result;
    }

    /// <summary>Reads and checks a file of an action: (file, null) or (null, the reason it is refused). Disposes the stream.</summary>
    private static async Task<(UiDownloadFile? File, string? Refused)> ReadDownloadAsync(UiDownload download, CancellationToken cancellationToken)
    {
        await using var stream = download.Stream;
        var mediaType = (download.MediaType ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (!UiDownloads.MediaTypes.TryGetValue(mediaType, out var extensions))
            return (null, ServiceMessages.Format(ServiceMessages.PluginDownloadTypeRefused, Clip(TopBarIndicatorService.Plain(mediaType.Length == 0 ? "?" : mediaType), 80)));
        byte[] content;
        if (download.Content is { } bytes)
        {
            if (bytes.Length > UiDownloads.MaxBytes) return (null, ServiceMessages.Format(ServiceMessages.PluginDownloadTooLarge, UiDownloads.MaxBytes / (1024 * 1024)));
            content = bytes;
        }
        else if (stream is not null)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CallTimeout);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
                {
                    if (buffer.Length + read > UiDownloads.MaxBytes)
                        return (null, ServiceMessages.Format(ServiceMessages.PluginDownloadTooLarge, UiDownloads.MaxBytes / (1024 * 1024)));
                    buffer.Write(chunk, 0, read);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, $"The plugin did not deliver its file within {CallTimeout.TotalSeconds:0} s.");
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException)
            {
                return (null, ServiceMessages.PluginDownloadEmpty);
            }
            content = buffer.ToArray();
        }
        else
        {
            return (null, ServiceMessages.PluginDownloadEmpty);
        }
        var name = SafeFileName(download.FileName, extensions);
        return (new UiDownloadFile("", name, mediaType, content, Convert.ToHexStringLower(SHA256.HashData(content))), null);
    }

    /// <summary>
    /// A file name a browser saves as it is: no folders, no characters Windows, macOS or Linux refuse, no control characters, at most
    /// <see cref="UiDownloads.MaxFileName"/> characters, and an extension of its media type (added when missing or different).
    /// </summary>
    internal static string SafeFileName(string? fileName, IReadOnlyList<string> extensions)
    {
        var name = (fileName ?? "").Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        name = new string(name.Where(c => !char.IsControl(c) && c is not (':' or '*' or '?' or '"' or '<' or '>' or '|')).ToArray());
        name = TopBarIndicatorService.Plain(name).Trim('.', ' ');
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var known = extension.Length > 0 && extensions.Contains(extension);
        var stem = known ? name[..^extension.Length] : name;
        if (!known) extension = extensions[0];
        stem = stem.Trim('.', ' ');
        if (stem.Length == 0) stem = "download";
        var room = UiDownloads.MaxFileName - extension.Length;
        if (stem.Length > room) stem = stem[..room].TrimEnd('.', ' ');
        return stem + extension;
    }

    private static string DownloadTypeMeter(string mediaType) => mediaType switch
    {
        "text/csv" => "csv",
        "application/json" => "json",
        "application/x-ndjson" => "ndjson",
        "application/pdf" => "pdf",
        "text/plain" => "text",
        _ => "xlsx",
    };

    public async Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken)
    {
        var entry = await SettingsEntryAsync(scope, key, cancellationToken);
        var form = await FormAsync(scope, entry, cancellationToken);
        return new TopBarSettingsView(entry.View.Key, entry.View.Title, form);
    }

    public async Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken)
    {
        EnsureWriter(scope);
        var entry = await SettingsEntryAsync(scope, request.Key, cancellationToken);
        var global = entry.View.SettingsScope == UiSettingsScopes.Global;
        if (!global && scope.UserId is not { Length: > 0 }) throw new AccessDeniedException("These settings belong to a user account.");
        var form = await FormAsync(scope, entry, cancellationToken);
        var submitted = request.Values ?? new Dictionary<string, IReadOnlyList<string>>();
        var errors = TopBarIndicatorService.Validate(form, submitted);
        if (errors.Count > 0) throw new ContextIndex.Modules.Projects.ValidationException(errors);
        Dictionary<string, List<string>> before = new(StringComparer.Ordinal), after = new(StringComparer.Ordinal);
        await state.UpdateAsync<UiSettingsDocument>(SettingsDocument, scope.DisplayName, document =>
        {
            var target = Values(document, global ? null : scope.UserId, create: true)!;
            var current = target.GetValueOrDefault(entry.View.Key) ?? new(StringComparer.Ordinal);
            before = current.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal);
            var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var field in form.Fields)
            {
                if (submitted.TryGetValue(field.Key, out var values)) next[field.Key] = TopBarIndicatorService.Normalize(field, values ?? []);
                else if (current.TryGetValue(field.Key, out var stored)) next[field.Key] = stored;
            }
            after = next;
            target[entry.View.Key] = next;
            return document;
        }, cancellationToken);
        var changes = form.Fields
            .Select(f => AuditChanges.Change(f.Label, TopBarIndicatorService.Describe(f, before.GetValueOrDefault(f.Key) ?? f.Values.ToList()),
                TopBarIndicatorService.Describe(f, after.GetValueOrDefault(f.Key) ?? f.Values.ToList())))
            .Where(c => c is not null).ToList();
        if (changes.Count > 0)
        {
            await AuditAsync(scope, "ui-contribution.settings-changed", entry.View.Key + (global ? " (installation)" : ""), true, string.Join("; ", changes), cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, "ui-contributions.settings-saved");
        }
        return new TopBarSettingsView(entry.View.Key, entry.View.Title, await FormAsync(scope, entry, cancellationToken));
    }

    public async Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken)
    {
        EnsureAdministrator(scope);
        EnsureWriter(scope);
        var key = request.Key?.Trim() ?? "";
        var view = (await ListAsync(scope, all: true, cancellationToken)).FirstOrDefault(v => v.Key == key)
                   ?? throw new NotFoundException("No UI contribution with this key is in use (installed, selected and licensed).");
        var was = false;
        await state.UpdateAsync<UiHiddenDocument>(HiddenDocument, scope.DisplayName, document =>
        {
            was = document.Hidden.Contains(key, StringComparer.Ordinal);
            document.Hidden.RemoveAll(k => k == key);
            document.Marks.Remove(key);
            if (request.Hidden)
            {
                document.Hidden.Add(key);
                document.Marks[key] = new UiHiddenMark { By = Clip(scope.DisplayName ?? "", 200), At = clock.GetUtcNow() };
            }
            document.Hidden.Sort(StringComparer.Ordinal);
            return document;
        }, cancellationToken);
        if (was != request.Hidden)
        {
            await AuditAsync(scope, "ui-contribution.visibility-changed", key, true,
                AuditChanges.Change("hidden", was ? "yes" : "no", request.Hidden ? "yes" : "no") ?? "", cancellationToken);
            usage?.Count(FeatureUsageKeys.Feature, request.Hidden ? "ui-contributions.hidden" : "ui-contributions.shown");
            RaiseChanged();
        }
        return view with { Hidden = request.Hidden };
    }

    public async Task<IReadOnlyList<UiThemeView>> ThemesAsync(CancellationToken cancellationToken) =>
        (await ThemeEntriesAsync(cancellationToken)).Select(e => new UiThemeView(e.View.ThemeId!, e.View.Title, e.View.ThemeBase!, e.View.UiId)).ToList();

    public async Task<(string Css, string ETag)> ThemeStylesheetAsync(CancellationToken cancellationToken)
    {
        var css = new StringBuilder("/* Themes of plugins (extension point ui-contributions): --ci-* colour tokens only, written by the host. */\n");
        foreach (var entry in await ThemeEntriesAsync(cancellationToken))
        {
            var theme = entry.Contribution.Theme!;
            css.Append(":root[data-ci-theme=\"").Append(entry.View.ThemeId).Append("\"] { color-scheme: ").Append(entry.View.ThemeBase).Append(';');
            foreach (var (name, value) in (theme.Tokens ?? new Dictionary<string, string>()).Take(200))
                if (BrandingService.IsColorToken(name, value?.Trim())) css.Append(' ').Append(name).Append(": ").Append(value!.Trim()).Append(';');
            css.Append(" }\n");
        }
        var text = css.ToString();
        return (text, "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16] + "\"");
    }

    public void CountThemeChosen(bool pluginTheme) => usage?.Count(FeatureUsageKeys.Feature, pluginTheme ? "ui-contributions.theme-chosen" : "ui-contributions.built-in-theme-chosen");

    public async Task<UiThemePluginState> ThemePluginStateAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (plugins is null || string.IsNullOrWhiteSpace(pluginId)) return UiThemePluginState.NotActive;
        try
        {
            if (!plugins.Describe().Any(p => p.PluginId == pluginId && p.State == PluginRuntimeState.Active && !p.RevokedPendingRestart))
                // Installed (a package with this id is on disk) but not active: approve it first. Otherwise it is not installed.
                return Installed(pluginId) ? UiThemePluginState.InstalledNotActive : UiThemePluginState.NotActive;
            // The host's licence verdict first (a paid plugin without a usable licence, or a check that is still running; free plugins pass).
            if (plugins.LicenseRefusal(pluginId) is { } refusal) return new UiThemePluginState(true, UiThemeWithheld.Licence, Clip(refusal, 300));
            var contributions = plugins.ExtensionContributions.Where(c => c.PluginId == pluginId && c.Point == PluginExtensionPoints.UiContributions).ToList();
            if (contributions.Count == 0) return new UiThemePluginState(true, UiThemeWithheld.Unavailable, null);
            IReadOnlyList<ActiveExtension<IUiContributionProvider>> resolved;
            try { resolved = resolver.ResolveAll<IUiContributionProvider>(PluginExtensionPoints.UiContributions); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { resolved = []; }
            // The key an administrator adds to the selection to switch the themes on (the dialog's "Switch on and use it").
            var selectionKey = contributions.Select(c => c.Key).OrderBy(k => k, StringComparer.Ordinal).First();
            if (!resolved.Any(r => r.PluginId == pluginId)) return new UiThemePluginState(true, UiThemeWithheld.NotSelected, null) { SelectionKey = selectionKey };
            var themes = (await EntriesAsync(new AccessScope { IsAuthenticated = false, DisplayName = "theme" }, cancellationToken))
                .Where(e => e.Provider.PluginId == pluginId && e.View.Kind == UiContributionKinds.Theme).Select(e => e.View).ToList();
            if (themes.Count == 0) return new UiThemePluginState(true, UiThemeWithheld.Unavailable, null) { SelectionKey = selectionKey };
            if (themes.Any(t => t.Available && !t.Hidden)) return new UiThemePluginState(true, null, null) { SelectionKey = selectionKey };
            if (themes.Any(t => t.Available))
            {
                // Hidden for everyone: the available themes an administrator hid, and who hid the first of them and when.
                var hiddenKeys = themes.Where(t => t.Available && t.Hidden).Select(t => t.Key).ToList();
                UiHiddenMark? mark = null;
                try { state.GetCached<UiHiddenDocument>(HiddenDocument).Marks.TryGetValue(hiddenKeys[0], out mark); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { mark = null; }
                return new UiThemePluginState(true, UiThemeWithheld.Hidden, null)
                {
                    SelectionKey = selectionKey, HiddenKeys = hiddenKeys, HiddenBy = mark?.By is { Length: > 0 } by ? by : null, HiddenAt = mark?.At,
                };
            }
            return new UiThemePluginState(true, UiThemeWithheld.Unavailable, themes.Select(t => t.Problem).FirstOrDefault(p => p is not null)) { SelectionKey = selectionKey };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The state of the themes of plugin {Plugin} could not be read", pluginId);
            return UiThemePluginState.NotActive;
        }
    }

    /// <summary>A package of the plugin is in the plugins directory (whatever its approval).</summary>
    private bool Installed(string pluginId)
    {
        try { return plugins!.Scan().Packages.Any(p => (p.Manifest?.Id ?? p.ExpectedPluginId) == pluginId); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    private Action? changed;
    private int listening;

    public event Action? Changed
    {
        add
        {
            changed += value;
            // Listens to the sources once, on the first subscriber (a singleton: the runtime and the extension-point host live as long).
            if (Interlocked.Exchange(ref listening, 1) == 1) return;
            if (plugins is not null) plugins.ExtensionsChanged += RaiseChanged;
            if (resolver is ExtensionPointHost host) host.SelectionChanged += (point, _) =>
            {
                if (point == PluginExtensionPoints.UiContributions) RaiseChanged();
            };
        }
        remove => changed -= value;
    }

    /// <summary>Tells the listeners (open theme switches) in the background; a failing listener is logged.</summary>
    private void RaiseChanged()
    {
        var handlers = changed;
        if (handlers is null) return;
        _ = Task.Run(() =>
        {
            foreach (var handler in handlers.GetInvocationList().Cast<Action>())
            {
                try { handler(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A listener of the UI contributions failed"); }
            }
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------ internals

    private async Task<List<Entry>> ThemeEntriesAsync(CancellationToken cancellationToken)
    {
        // Themes are not personal: the style sheet is the same for every visitor (also on the sign-in pages).
        var anonymous = new AccessScope { IsAuthenticated = false, DisplayName = "theme" };
        return (await EntriesAsync(anonymous, cancellationToken))
            .Where(e => e.View.Kind == UiContributionKinds.Theme && e.View.Available && !e.View.Hidden).OrderBy(e => e.View.Order).ThenBy(e => e.View.Title, StringComparer.CurrentCulture).ToList();
    }

    private static List<UiContributionView> Sorted(IEnumerable<UiContributionView> views) =>
        views.OrderBy(v => v.Order).ThenBy(v => v.Title, StringComparer.CurrentCulture).ThenBy(v => v.Key, StringComparer.Ordinal).ToList();

    /// <summary>Whether the user sees a contribution: not hidden, available and in the audience.</summary>
    private static bool Visible(UiContributionView view, AccessScope scope)
    {
        if (view.Hidden || !view.Available) return false;
        if (view.Kind == UiContributionKinds.Theme) return true;
        if (!scope.IsAuthenticated) return false;
        return view.Audience != UiAudiences.Administrators || scope.IsAdministrator;
    }

    private async Task<Entry> FindAsync(AccessScope scope, string? key, string? projectId, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Sign in to see the plugins' contributions.");
        var entries = await EntriesAsync(scope, cancellationToken, projectId);
        var entry = entries.FirstOrDefault(e => e.View.Key == key?.Trim() && Visible(e.View, scope))
                    ?? throw new NotFoundException("No UI contribution with this key is available to you.");
        if (entry.View.Slot == UiSlots.Project && entry.View.Kind == UiContributionKinds.Section && (projectId is null || !scope.CanRead(projectId)))
            throw new NotFoundException("The project is not readable for you.");
        return entry;
    }

    private async Task<Entry> SettingsEntryAsync(AccessScope scope, string? key, CancellationToken cancellationToken)
    {
        var entry = await FindAsync(scope, key, null, cancellationToken);
        if (entry.View.Kind != UiContributionKinds.Settings) throw new NotFoundException("This UI contribution is not a settings section.");
        return entry;
    }

    private async Task<TopBarSettingsForm> FormAsync(AccessScope scope, Entry entry, CancellationToken cancellationToken)
    {
        var request = await RequestAsync(scope, entry, null, cancellationToken);
        var (form, failed) = await CallAsync(entry, p => p.GetSettingsAsync(request, CancellationToken.None), cancellationToken);
        if (failed || form is null) throw new NotFoundException("The plugin offers no settings now (not licensed, failed or too slow).");
        return TopBarIndicatorService.Check(form);
    }

    /// <summary>The checked contributions of every selected, licensed provider, with their availability for this user.</summary>
    private async Task<List<Entry>> EntriesAsync(AccessScope scope, CancellationToken cancellationToken, string? projectId = null)
    {
        IReadOnlyList<ActiveExtension<IUiContributionProvider>> providers;
        try { providers = resolver.ResolveAll<IUiContributionProvider>(PluginExtensionPoints.UiContributions); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The UI contributions could not be resolved");
            return [];
        }
        if (providers.Count == 0) return [];
        var hidden = Hidden(state);
        var entries = new List<Entry>();
        var ids = new HashSet<(string Plugin, string Id)>();
        foreach (var provider in providers)
        {
            IReadOnlyList<UiContribution>? contributions;
            try { contributions = provider.Extension.GetContributions(new UiContributionsRequest(Culture(), Rtl(), scope.UserId, scope.IsAuthenticated && scope.IsAdministrator)); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogDebug(ex, "UI contribution provider {Key} failed to list its contributions", provider.Key);
                resolver.ReportFallback(PluginExtensionPoints.UiContributions, provider.Key, "GetContributions: " + ex.GetType().Name);
                continue;
            }
            var checkedOnes = (contributions ?? []).Select(Check).Where(c => c is not null).Select(c => c!).Take(MaxContributions)
                .Where(c => ids.Add((provider.PluginId, c.Id))).ToList();
            if (checkedOnes.Count == 0) continue;
            var available = await AvailabilityAsync(scope, provider, projectId, cancellationToken);
            foreach (var contribution in checkedOnes)
                entries.Add(new Entry(provider, contribution, View(provider, contribution, checkedOnes, hidden, available)));
        }
        return entries;
    }

    private static UiContributionView View(ActiveExtension<IUiContributionProvider> provider, UiContribution c, IReadOnlyList<UiContribution> siblings,
        IReadOnlySet<string> hidden, Availability available)
    {
        var key = provider.Key + "/" + c.Id;
        var adminsOnly = c.Audience == UiAudiences.Administrators || c.Slot is UiSlots.Operations or UiSlots.SystemMonitor
                         || (c.Kind == UiContributionKinds.Settings && c.SettingsScope == UiSettingsScopes.Global);
        string? route = c.Kind switch
        {
            UiContributionKinds.Page => PageRoute(provider.PluginId, c.Id),
            UiContributionKinds.TopBar when c.Opens is { } target && siblings.Any(s => s.Id == target && s.Kind == UiContributionKinds.Page) => PageRoute(provider.PluginId, target),
            _ => null,
        };
        var isAvailable = available.Available && !available.Unavailable.Contains(c.Id);
        return new UiContributionView(key, PluginExtensionPoints.UiContributions, provider.PluginId, Clip(provider.PluginName ?? provider.PluginId, 120), c.Id, c.Kind,
            c.Title, c.Description, c.Slot, adminsOnly ? UiAudiences.Administrators : UiAudiences.Everyone, c.Icon, UiId(provider.PluginId, c.Id), route, c.Order,
            hidden.Contains(key), isAvailable, isAvailable ? null : available.Reason ?? "The plugin reports that it is not available.")
        {
            SettingsScope = c.Kind == UiContributionKinds.Settings ? c.SettingsScope : null,
            ThemeId = c.Kind == UiContributionKinds.Theme ? provider.PluginId + "/" + c.Id : null,
            ThemeBase = c.Kind == UiContributionKinds.Theme ? c.Theme!.Base : null,
        };
    }

    /// <summary>The figures of <c>top-bar-indicators</c> in the administrators' list (so that they can be hidden like the others).</summary>
    private IEnumerable<UiContributionView> TopBarIndicatorViews()
    {
        IReadOnlyList<ActiveExtension<ITopBarIndicatorProvider>> providers;
        try { providers = resolver.ResolveAll<ITopBarIndicatorProvider>(PluginExtensionPoints.TopBarIndicators); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        var hidden = Hidden(state);
        return providers.Select(p =>
        {
            var id = p.Key[(p.Key.IndexOf('/', StringComparison.Ordinal) + 1)..];
            string title;
            try { title = TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(p.Extension.DisplayName ?? id), 80); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { title = id; }
            return new UiContributionView(p.Key, PluginExtensionPoints.TopBarIndicators, p.PluginId, Clip(p.PluginName ?? p.PluginId, 120), id, UiContributionKinds.TopBar,
                title, null, null, UiAudiences.Administrators, "chip", UiId(p.PluginId, id.Replace('/', '.')), "/monitoring/system", 0, hidden.Contains(p.Key), true, null);
        });
    }

    public static string PageRoute(string pluginId, string id) => "/plugins/" + pluginId + "/" + id;

    /// <summary>The stable UI id of a contribution (<c>data-ui-id</c>, feature catalog).</summary>
    public static string UiId(string pluginId, string id) => "plugins." + pluginId + "." + id;

    private async Task<Availability> AvailabilityAsync(AccessScope scope, ActiveExtension<IUiContributionProvider> provider, string? projectId,
        CancellationToken cancellationToken)
    {
        var cacheKey = provider.Key + "|" + (scope.UserId ?? (scope.IsAuthenticated ? "-" : "anonymous")) + "|" + scope.IsAdministrator + "|" + projectId
                       + "|" + CultureInfo.CurrentUICulture.Name;
        var now = clock.GetUtcNow();
        if (availability.TryGetValue(cacheKey, out var cached) && now - cached.At < AvailabilityLifetime) return cached.Value;
        var hostReads = new HostReadClock();
        using var projects = new UiProjectStateReader(scopes, scope, () => IsCurrent(provider), cancellationToken, hostReads);
        using var links = new UiProjectLinkReader(scopes, scope, projectId, () => IsCurrent(provider), cancellationToken, hostReads);
        Availability value;
        try
        {
            var request = new UiRequest(null, scope.UserId, scope.IsAdministrator, Culture(), Rtl(), projectId, await SettingsAsync(scope, provider.Key, cancellationToken))
            {
                ReadProjects = projects.ReadAsync,
                ReadLinks = links.ReadAsync,
            };
            var answer = await hostReads.WaitAsync(Task.Run(() => provider.Extension.GetAvailabilityAsync(request, CancellationToken.None), CancellationToken.None),
                AvailabilityTimeout, cancellationToken);
            value = answer is null
                ? new Availability(false, new HashSet<string>(), "The plugin gave no answer.")
                : new Availability(answer.Available, (answer.Unavailable ?? []).Where(u => u is not null).ToHashSet(StringComparer.Ordinal),
                    answer.Reason is null ? null : TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(answer.Reason), 300));
            if (answer is null) resolver.ReportFallback(PluginExtensionPoints.UiContributions, provider.Key, "no availability answer");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (PluginWorkRefusedException)
        {
            value = new Availability(false, new HashSet<string>(), "Not licensed.");
        }
        catch (TimeoutException)
        {
            resolver.ReportFallback(PluginExtensionPoints.UiContributions, provider.Key, $"availability slower than {AvailabilityTimeout.TotalSeconds:0} s");
            value = new Availability(false, new HashSet<string>(), "The plugin is too slow.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Availability of UI contribution provider {Key} failed", provider.Key);
            resolver.ReportFallback(PluginExtensionPoints.UiContributions, provider.Key, "availability: " + ex.GetType().Name + ": " + Clip(ex.Message, 200));
            value = new Availability(false, new HashSet<string>(), "The plugin failed.");
        }
        // An answer based on live projects or links is specific to this request's project grants and current state.
        if (!projects.WasRead && !links.WasRead) availability[cacheKey] = (now, value);
        if (availability.Count > 2000)
            foreach (var old in availability.Where(a => now - a.Value.At >= AvailabilityLifetime).Select(a => a.Key).ToList()) availability.TryRemove(old, out _);
        return value;
    }

    private async Task<UiRequest> RequestAsync(AccessScope scope, Entry entry, string? projectId, CancellationToken cancellationToken) =>
        new(entry.Contribution.Id, scope.UserId, scope.IsAdministrator, Culture(), Rtl(), entry.View.Slot == UiSlots.Project ? projectId : null,
            await SettingsAsync(scope, entry.Provider.Key, cancellationToken));

    private bool IsCurrent(ActiveExtension<IUiContributionProvider> provider) =>
        resolver.ResolveAll<IUiContributionProvider>(PluginExtensionPoints.UiContributions)
            .Any(active => active.Key == provider.Key && ReferenceEquals(active.Extension, provider.Extension));

    private async Task<(UiContent? Result, bool Failed)> RenderContentAsync(AccessScope scope, Entry entry, UiRequest request,
        CancellationToken cancellationToken)
    {
        var hostReads = new HostReadClock();
        using var projects = entry.View.Kind == UiContributionKinds.Page
            ? new UiProjectStateReader(scopes, scope, () => IsCurrent(entry.Provider), cancellationToken, hostReads)
            : null;
        if (projects is not null) request = request with { ReadProjects = projects.ReadAsync };
        // The links of the project the contribution is shown for (plugin API 1.8): only where the request has a project.
        using var links = request.ProjectId is null ? null : new UiProjectLinkReader(scopes, scope, request.ProjectId, () => IsCurrent(entry.Provider), cancellationToken,
            hostReads);
        if (links is not null) request = request with { ReadLinks = links.ReadAsync };
        return await CallAsync(entry, p => p.RenderAsync(request, CancellationToken.None), cancellationToken, hostReads);
    }

    /// <summary>The stored values of every settings section of a provider: the user's own and the installation's.</summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>> SettingsAsync(AccessScope scope, string providerKey,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>(StringComparer.Ordinal);
        try
        {
            var document = await state.GetAsync<UiSettingsDocument>(SettingsDocument, cancellationToken);
            void Add(Dictionary<string, Dictionary<string, List<string>>>? values)
            {
                foreach (var (key, fields) in values ?? [])
                    if (key.StartsWith(providerKey + "/", StringComparison.Ordinal))
                        result[key[(providerKey.Length + 1)..]] = fields.ToDictionary(f => f.Key, f => (IReadOnlyList<string>)f.Value.ToList(), StringComparer.Ordinal);
            }
            Add(document.Global);
            if (scope.UserId is { Length: > 0 } userId) Add(document.Users.GetValueOrDefault(userId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The settings of the UI contributions could not be read");
        }
        return result;
    }

    private static Dictionary<string, Dictionary<string, List<string>>>? Values(UiSettingsDocument document, string? userId, bool create)
    {
        if (userId is null) return document.Global;
        if (!document.Users.TryGetValue(userId, out var mine) && create) document.Users[userId] = mine = new(StringComparer.Ordinal);
        return mine;
    }

    /// <summary>
    /// One call of a provider on the thread pool with <see cref="CallTimeout"/> (plus the time the host reads for it, <paramref name="hostReads"/>): a
    /// failure, a timeout or no answer is reported as a fallback.
    /// </summary>
    private async Task<(T? Result, bool Failed)> CallAsync<T>(Entry entry, Func<IUiContributionProvider, Task<T>> call, CancellationToken cancellationToken,
        HostReadClock? hostReads = null) where T : class
    {
        try
        {
            var running = Task.Run(() => call(entry.Provider.Extension), CancellationToken.None);
            var result = hostReads is null ? await running.WaitAsync(CallTimeout, cancellationToken) : await hostReads.WaitAsync(running, CallTimeout, cancellationToken);
            if (result is null) resolver.ReportFallback(PluginExtensionPoints.UiContributions, entry.View.Key, "no answer");
            return (result, result is null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (PluginWorkRefusedException)
        {
            // Not licensed any more: not available from now on (the next list shows nothing of the provider).
            foreach (var key in availability.Keys.Where(k => k.StartsWith(entry.Provider.Key + "|", StringComparison.Ordinal)).ToList()) availability.TryRemove(key, out _);
            throw new NotFoundException("The plugin is not available (licence).");
        }
        catch (TimeoutException)
        {
            resolver.ReportFallback(PluginExtensionPoints.UiContributions, entry.View.Key, $"slower than {CallTimeout.TotalSeconds:0} s");
            return (null, true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "UI contribution {Key} failed", entry.View.Key);
            resolver.ReportFallback(PluginExtensionPoints.UiContributions, entry.View.Key, ex.GetType().Name + ": " + Clip(ex.Message, 200));
            return (null, true);
        }
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, bool success, string details, CancellationToken cancellationToken)
    {
        using var services = scopes.CreateScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = Clip(target, 512), Success = success, Details = Clip(details, 2000),
            }, cancellationToken);
    }

    private static void EnsureAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException("Administrator permission is required.");
    }

    private static void EnsureWriter(AccessScope scope)
    {
        if (!scope.IsAuthenticated) throw new AccessDeniedException("Sign in first.");
        if (scope.IsReadOnlyApiKey) throw new AccessDeniedException("A read-only API key cannot change anything.");
    }

    private static string Culture() => CultureInfo.CurrentUICulture.Name.Length > 0 ? CultureInfo.CurrentUICulture.Name : "en";

    private static bool Rtl() => CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

    /// <summary>
    /// The files of actions until their links expire (<see cref="UiDownloads.Lifetime"/>): in memory only, at most 200 files and 100 MB (the
    /// oldest go first), each bound to the user who pressed the button.
    /// </summary>
    private sealed class DownloadStore
    {
        private const long MaxTotalBytes = 100L * 1024 * 1024;
        private const int MaxFiles = 200;
        private readonly Dictionary<string, (UiDownloadFile File, string UserId, DateTimeOffset Expires)> files = new(StringComparer.Ordinal);
        private readonly Lock gate = new();

        public UiDownloadLink Issue(UiDownloadFile file, string userId, DateTimeOffset now)
        {
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var expires = now + UiDownloads.Lifetime;
            lock (gate)
            {
                foreach (var old in files.Where(f => f.Value.Expires <= now).Select(f => f.Key).ToList()) files.Remove(old);
                files[token] = (file, userId, expires);
                while (files.Count > MaxFiles || files.Values.Sum(f => (long)f.File.Content.Length) > MaxTotalBytes)
                    files.Remove(files.MinBy(f => f.Value.Expires).Key);
            }
            return new UiDownloadLink(DownloadPath + token, file.FileName, file.MediaType, file.Content.Length, file.Sha256, expires);
        }

        public UiDownloadFile? Find(string? token, string userId, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
            var key = token.Trim();
            lock (gate)
            {
                if (!files.TryGetValue(key, out var entry)) return null;
                if (entry.Expires <= now)
                {
                    files.Remove(key);
                    return null;
                }
                // Another user's link is answered like an unknown one.
                return string.Equals(entry.UserId, userId, StringComparison.Ordinal) ? entry.File : null;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------ checks

    /// <summary>A contribution with a valid id, kind, version, slot and theme, its texts made plain and shortened; null: left out.</summary>
    internal static UiContribution? Check(UiContribution? c)
    {
        if (c is null || c.Id is not { Length: <= 60 } || !ContributionId().IsMatch(c.Id)) return null;
        if (c.Kind is null || !UiContributionKinds.Versions.TryGetValue(c.Kind, out var version) || c.KindVersion < 1 || c.KindVersion > version) return null;
        if (string.IsNullOrWhiteSpace(c.Title)) return null;
        if (c.Kind == UiContributionKinds.Section && !UiSlots.Sections.Contains(c.Slot ?? "")) return null;
        if (c.Kind == UiContributionKinds.Card && !UiSlots.Cards.Contains(c.Slot ?? "")) return null;
        if (c.Kind == UiContributionKinds.Theme && (c.Theme is null || c.Theme.Base is not ("light" or "dark"))) return null;
        return c with
        {
            Title = TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(c.Title), 80),
            Description = c.Description is null ? null : TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(c.Description), 400),
            Slot = c.Kind is UiContributionKinds.Section or UiContributionKinds.Card ? c.Slot : null,
            Audience = c.Audience == UiAudiences.Administrators ? UiAudiences.Administrators : UiAudiences.Everyone,
            Icon = UiIcons.All.Contains(c.Icon ?? "") ? c.Icon : "plug",
            Opens = c.Kind == UiContributionKinds.TopBar && c.Opens is { } opens && ContributionId().IsMatch(opens) ? opens : null,
            SettingsScope = c.SettingsScope == UiSettingsScopes.Global ? UiSettingsScopes.Global : UiSettingsScopes.User,
            Order = Math.Clamp(c.Order, -10_000, 10_000),
        };
    }

    /// <summary>The content with known block kinds only, plain texts within their limits, safe links and valid keys.</summary>
    internal static UiContent Check(UiContent content, string kind)
    {
        var blocks = new List<UiBlock>();
        foreach (var block in content.Blocks ?? [])
        {
            if (Block(block) is { } ok) blocks.Add(ok);
            if (blocks.Count == MaxBlocks) break;
        }
        var figure = kind == UiContributionKinds.TopBar && content.Figure is { } f && !string.IsNullOrWhiteSpace(f.Label)
            ? new UiFigure(Short(f.Label, 32), Short(f.Value ?? "–", 24), f.Detail is null ? null : Short(f.Detail, 400), Tone(f.Tone))
            : null;
        return new UiContent(blocks) { Figure = figure };
    }

    private static UiBlock? Block(UiBlock? block)
    {
        var key = block?.Key is { Length: <= 40 } k && ContributionId().IsMatch(k) ? k : null;
        UiBlock? result = block switch
        {
            UiHeading h when !string.IsNullOrWhiteSpace(h.Text) => new UiHeading(Short(h.Text, 120)),
            UiText t when !string.IsNullOrWhiteSpace(t.Text) => new UiText(Multiline(t.Text, 2000)) { Muted = t.Muted },
            UiStats s => (s.Items ?? []).Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Label)).Take(8)
                .Select(i => new UiStat(Short(i.Label, 60), Short(i.Value ?? "–", 40), i.Hint is null ? null : Short(i.Hint, 120), Tone(i.Tone))).ToList() is { Count: > 0 } stats
                ? new UiStats(stats) : null,
            UiTable t when (t.Columns ?? []).Count > 0 => Table(t),
            UiBars b => (b.Items ?? []).Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Label)).Take(50)
                .Select(i => new UiBar(Short(i.Label, 80), double.IsFinite(i.Percent) ? Math.Clamp(i.Percent, 0, 100) : 0, i.Value is null ? null : Short(i.Value, 40)))
                .ToList() is { Count: > 0 } bars ? new UiBars(bars) : null,
            UiCallout c when !string.IsNullOrWhiteSpace(c.Text) => new UiCallout(Tone(c.Tone) ?? UiTones.Info, Multiline(c.Text, 1000)) { Title = c.Title is null ? null : Short(c.Title, 120) },
            UiLink l when !string.IsNullOrWhiteSpace(l.Text) && SafeHref(l.Href) is { } href => new UiLink(Short(l.Text, 120), href),
            UiButtons b => (b.Items ?? []).Where(i => i is not null && i.Id is { Length: <= 40 } && ContributionId().IsMatch(i.Id) && !string.IsNullOrWhiteSpace(i.Label))
                .DistinctBy(i => i.Id).Take(6)
                .Select(i => new UiButton(i.Id, Short(i.Label, 60)) { Primary = i.Primary, Confirm = i.Confirm is null ? null : Short(i.Confirm, 300) }).ToList() is { Count: > 0 } buttons
                ? new UiButtons(buttons) : null,
            _ => null,
        };
        return result is null ? null : result with { Key = key };
    }

    private static UiTable Table(UiTable table)
    {
        var columns = table.Columns.Take(12).Select(c => Short(c ?? "", 60)).ToList();
        var rows = (table.Rows ?? []).Where(r => r is not null).Take(200)
            .Select(r => (IReadOnlyList<string>)Enumerable.Range(0, columns.Count).Select(i => i < r.Count ? Short(r[i] ?? "", 300) : "").ToList()).ToList();
        return new UiTable(Short(table.Caption ?? "", 120), columns, rows);
    }

    /// <summary>A path of this application ("/…", not "//…") or an https address; anything else (javascript:, data:, http:) is dropped.</summary>
    internal static string? SafeHref(string? href)
    {
        if (href is not { Length: > 0 and <= 500 } || href.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '"' or '<' or '>')) return null;
        if (href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal)) return href;
        return Uri.TryCreate(href, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.AbsoluteUri : null;
    }

    private static string? Tone(string? tone) => UiTones.All.Contains(tone ?? "") ? tone : null;

    private static string Short(string text, int max) => TopBarIndicatorService.Ellipsis(TopBarIndicatorService.Plain(text), max);

    /// <summary>Plain text that keeps its line breaks (at most three in a row).</summary>
    private static string Multiline(string text, int max)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(TopBarIndicatorService.Plain);
        var joined = BlankLines().Replace(string.Join("\n", lines), "\n\n").Trim();
        return TopBarIndicatorService.Ellipsis(joined, max);
    }

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ContributionId();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
