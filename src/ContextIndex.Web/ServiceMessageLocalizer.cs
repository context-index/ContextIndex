// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web;

/// <summary>
/// Translates user-facing service messages (validation and domain errors, see <see cref="ServiceMessages"/>) into the UI
/// culture: a message is matched against the English templates, and the resource <c>Svc_&lt;Code&gt;</c> is formatted with
/// the captured arguments. Messages without a template (or without a resource) are returned unchanged.
/// </summary>
public static class ServiceMessageLocalizer
{
    public const string ResourcePrefix = "Svc_";

    /// <summary>An escaped composite-format placeholder: <c>\{0}</c> after <see cref="Regex.Escape"/>.</summary>
    private static readonly Regex Placeholder = new(@"\\\{(\d+)}", RegexOptions.CultureInvariant);

    private static readonly IReadOnlyList<(string Code, Regex Pattern)> Patterns = ServiceMessages.All
        .Select(m => (m.Code, new Regex("^" + Placeholder.Replace(Regex.Escape(m.Template), p => $"(?<a{p.Groups[1].Value}>.+?)") + "$",
            RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(250))))
        // Longest templates first: a more specific template wins over a shorter one with placeholders.
        .OrderByDescending(p => p.Item2.ToString().Length)
        .ToList();

    /// <summary>The code and English arguments of a service message, or null when it is not a known template.</summary>
    public static (string Code, string[] Arguments)? Match(string message)
    {
        foreach (var (code, pattern) in Patterns)
        {
            Match match;
            try { match = pattern.Match(message); }
            catch (RegexMatchTimeoutException) { continue; }
            if (!match.Success) continue;
            var arguments = match.Groups.Cast<Group>().Where(g => g.Name.StartsWith('a'))
                .OrderBy(g => int.Parse(g.Name[1..], System.Globalization.CultureInfo.InvariantCulture)).Select(g => g.Value).ToArray();
            return (code, arguments);
        }
        return null;
    }

    /// <summary>The message in the localizer's culture (unchanged when unknown).</summary>
    public static string Localize(this IStringLocalizer localizer, string? message)
    {
        if (string.IsNullOrEmpty(message)) return message ?? "";
        if (Match(message) is not { } found) return message;
        // An argument can itself be a service message (for example a connector problem inside a migration blocker).
        var localized = localizer[ResourcePrefix + found.Code, found.Arguments.Select(a => (object)localizer.Localize(a)).ToArray()];
        return localized.ResourceNotFound ? message : localized.Value;
    }
}
