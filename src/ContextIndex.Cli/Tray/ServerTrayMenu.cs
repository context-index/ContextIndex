// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace ContextIndex.Cli.Tray;

internal enum ServerTrayAction { None, Dashboard, Logs, Update, Hide }

/// <summary>One line of the server tray menu: an empty text is a separator, <see cref="ServerTrayAction.None"/> a status line.</summary>
internal sealed record ServerTrayItem(string Text, ServerTrayAction Action = ServerTrayAction.None)
{
    public static readonly ServerTrayItem Separator = new("");
}

/// <summary>The texts of the server tray menu in the user's display language (<c>server-tray-strings.json</c>: English and the eight translations).</summary>
internal sealed class ServerTrayStrings
{
    private readonly Dictionary<string, string> texts;
    private readonly Dictionary<string, string> english;

    public ServerTrayStrings(CultureInfo culture)
    {
        var all = All();
        english = all["en"];
        var language = culture.TwoLetterISOLanguageName;
        texts = all.TryGetValue(language, out var found) ? found : english;
        RightToLeft = language == "ar";
    }

    public bool RightToLeft { get; }

    public string this[string key] => texts.GetValueOrDefault(key) ?? english[key];

    public string Format(string key, object value) => string.Format(CultureInfo.CurrentCulture, this[key], value);

    public static Dictionary<string, Dictionary<string, string>> All()
    {
        using var stream = typeof(ServerTrayStrings).Assembly.GetManifestResourceStream("server-tray-strings.json")
                           ?? throw new InvalidOperationException("The embedded server tray texts are missing.");
        using var document = JsonDocument.Parse(stream);
        // Read by hand: the trimmed executable has no reflection-based serialization.
        return document.RootElement.EnumerateObject().ToDictionary(l => l.Name, l => l.Value.EnumerateObject().ToDictionary(t => t.Name, t => t.Value.GetString()!));
    }
}

/// <summary>Whether a newer release is available, from the web host's own cached check (<c>GET /health/tray</c>); null when unknown.</summary>
internal sealed record ServerTrayUpdate(bool Available, string? Version);

/// <summary>
/// What the server tray shows and does, the same on every operating system: whether the server answers its health check, its URL(s)
/// (loopback and, when configured, the LAN host), opening the dashboard, opening its log files and, when one is available, the newer
/// release. Minimal by design (owner decision, beta.10): this is a status icon, not a management console - installing an update still
/// happens on the dashboard's own Updates page, never from here.
/// </summary>
internal sealed class ServerTrayMenu(IReadOnlyList<Uri> urls, ServerTrayStrings strings, Func<Uri, bool>? reachable = null, Func<Uri, ServerTrayUpdate?>? update = null)
{
    public const string Title = "ContextIndex Server";

    private readonly Func<Uri, bool> reachable = reachable ?? DefaultReachable;
    private readonly Func<Uri, ServerTrayUpdate?> update = update ?? DefaultUpdate;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMilliseconds(800) };

    public bool Hidden { get; private set; }

    public bool RightToLeft => strings.RightToLeft;

    public IReadOnlyList<ServerTrayItem> Items()
    {
        var items = new List<ServerTrayItem> { new(strings[reachable(urls[0]) ? "running" : "unreachable"]) };
        foreach (var url in urls) items.Add(new(strings.Format("server", url.Authority)));
        items.Add(ServerTrayItem.Separator);
        items.Add(new(strings["dashboard"], ServerTrayAction.Dashboard));
        items.Add(new(strings["logs"], ServerTrayAction.Logs));
        if (update(urls[0]) is { Available: true } info)
            items.Add(new(strings.Format("updateAvailable", info.Version ?? "?"), ServerTrayAction.Update));
        items.Add(ServerTrayItem.Separator);
        items.Add(new(strings["hide"], ServerTrayAction.Hide));
        return items;
    }

    public void Invoke(ServerTrayAction action)
    {
        switch (action)
        {
            case ServerTrayAction.Dashboard:
                Open(urls[0]);
                break;
            case ServerTrayAction.Logs:
                Open(new Uri(urls[0], "/admin/logs"));
                break;
            case ServerTrayAction.Update:
                Open(new Uri(urls[0], "/admin/updates"));
                break;
            case ServerTrayAction.Hide:
                Hidden = true;
                break;
        }
    }

    private static void Open(Uri url)
    {
        try { Process.Start(new ProcessStartInfo(url.ToString()) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { /* no default browser registered: nothing else to do */ }
    }

    private static bool DefaultReachable(Uri url)
    {
        try { return Http.GetAsync(new Uri(url, "/health")).GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return false; }
    }

    // Cached, no network request on the web host's side (UpdateService.Cached): safe to call every time the menu opens.
    private static ServerTrayUpdate? DefaultUpdate(Uri url)
    {
        try
        {
            using var response = Http.GetAsync(new Uri(url, "/health/tray")).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) return null;
            using var stream = response.Content.ReadAsStream();
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            var available = root.TryGetProperty("updateAvailable", out var a) && a.ValueKind == JsonValueKind.True;
            var version = root.TryGetProperty("latestVersion", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return new ServerTrayUpdate(available, version);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException) { return null; }
    }
}
