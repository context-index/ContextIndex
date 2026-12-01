// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;

namespace ContextIndex.Showcase.Corpus;

internal static class Naming
{
    /// <summary>PaymentIntent → payment_intent; page_views stays.</summary>
    public static string Snake(string name)
    {
        if (name.Contains('_')) return name.ToLowerInvariant();
        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])))) builder.Append('_');
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }

    public static string Kebab(string name) => Snake(name).Replace('_', '-');

    public static string Pascal(string name)
    {
        if (!name.Contains('_')) return char.ToUpperInvariant(name[0]) + name[1..];
        return string.Concat(name.Split('_').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }

    public static string Camel(string name)
    {
        var pascal = Pascal(name);
        // Leading acronyms (ID, URL) become lower case: ID → id, VehicleID → vehicleID.
        var upper = pascal.TakeWhile(char.IsUpper).Count();
        if (upper == pascal.Length) return pascal.ToLowerInvariant();
        if (upper > 1) return pascal[..(upper - 1)].ToLowerInvariant() + pascal[(upper - 1)..];
        return char.ToLowerInvariant(pascal[0]) + pascal[1..];
    }

    public static string Plural(string name)
    {
        if (name.EndsWith("s", StringComparison.Ordinal)) return name;
        if (name.EndsWith("y", StringComparison.Ordinal) && !"aeiou".Contains(name[^2])) return name[..^1] + "ies";
        if (name.EndsWith("ch", StringComparison.Ordinal) || name.EndsWith("x", StringComparison.Ordinal)) return name + "es";
        return name + "s";
    }

    /// <summary>PaymentIntent → "payment intent".</summary>
    public static string Words(string name) => Snake(name).Replace('_', ' ');

    public static string Title(string words) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words);
}
