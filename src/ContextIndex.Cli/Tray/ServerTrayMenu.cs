// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace ContextIndex.Cli.Tray;

internal enum ServerTrayAction { None, Dashboard, Hide }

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

/// <summary>
/// What the server tray shows and does, the same on every operating system: whether the server answers its health check, its URL(s)
/// (loopback and, when configured, the LAN host) and opening the dashboard. Minimal by design (owner decision, beta.10): this is a status
/// icon, not a management console.
/// </summary>
internal sealed class ServerTrayMenu(IReadOnlyList<Uri> urls, ServerTrayStrings strings, Func<Uri, bool>? reachable = null)
{
    public const string Title = "ContextIndex Server";

    private readonly Func<Uri, bool> reachable = reachable ?? DefaultReachable;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMilliseconds(800) };

    public bool Hidden { get; private set; }

    public bool RightToLeft => strings.RightToLeft;

    public IReadOnlyList<ServerTrayItem> Items()
    {
        var items = new List<ServerTrayItem> { new(strings[reachable(urls[0]) ? "running" : "unreachable"]) };
        foreach (var url in urls) items.Add(new(strings.Format("server", url.Authority)));
        items.Add(ServerTrayItem.Separator);
        items.Add(new(strings["dashboard"], ServerTrayAction.Dashboard));
        items.Add(ServerTrayItem.Separator);
        items.Add(new(strings["hide"], ServerTrayAction.Hide));
        return items;
    }

    public void Invoke(ServerTrayAction action)
    {
        switch (action)
        {
            case ServerTrayAction.Dashboard:
                try { Process.Start(new ProcessStartInfo(urls[0].ToString()) { UseShellExecute = true }); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { /* no default browser registered: nothing else to do */ }
                break;
            case ServerTrayAction.Hide:
                Hidden = true;
                break;
        }
    }

    private static bool DefaultReachable(Uri url)
    {
        try { return Http.GetAsync(new Uri(url, "/health")).GetAwaiter().GetResult().IsSuccessStatusCode; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return false; }
    }
}
