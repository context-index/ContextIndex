// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.Json;

namespace ContextIndex.Cli.Tray;

/// <summary>The texts of the host's tray menu and setup window in the user's display language (<c>host-tray-strings.json</c>).</summary>
public sealed class HostTrayStrings
{
    private readonly Dictionary<string, string> texts;
    private readonly Dictionary<string, string> english;

    public HostTrayStrings(CultureInfo culture)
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
        using var stream = typeof(HostTrayStrings).Assembly.GetManifestResourceStream("host-tray-strings.json")
                           ?? throw new InvalidOperationException("The embedded tray texts are missing.");
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }
}
