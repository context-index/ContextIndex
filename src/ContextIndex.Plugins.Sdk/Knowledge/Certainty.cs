// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Knowledge;

/// <summary>
/// How trustworthy a relationship or entity definition is. Lower values are more certain.
/// The distinction is preserved end-to-end and never upgraded silently.
/// </summary>
public enum Certainty
{
    /// <summary>Proven by a parser/compiler from a source artifact (DDL constraint, resolved Roslyn symbol).</summary>
    Verified = 0,
    /// <summary>Explicitly stated by documentation (structured tables, diagrams, front matter, documented DDL, links).</summary>
    Documented = 1,
    /// <summary>Derived heuristically (name matches, text mentions, naming conventions). Potential relationship only.</summary>
    Inferred = 2,
    /// <summary>The target or nature of the relationship could not be determined.</summary>
    Unknown = 3,
}

public static class CertaintyExtensions
{
    public static string ToWire(this Certainty value) => value switch
    {
        Certainty.Verified => "verified",
        Certainty.Documented => "documented",
        Certainty.Inferred => "inferred",
        _ => "unknown",
    };

    public static bool TryParse(string? value, out Certainty certainty)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "verified": certainty = Certainty.Verified; return true;
            case "documented": certainty = Certainty.Documented; return true;
            case "inferred" or "potential": certainty = Certainty.Inferred; return true;
            case "unknown" or "unresolved": certainty = Certainty.Unknown; return true;
            default: certainty = Certainty.Unknown; return false;
        }
    }

    /// <summary>Certainty of a path is the weakest certainty of its edges.</summary>
    public static Certainty Weakest(Certainty a, Certainty b) => (Certainty)Math.Max((int)a, (int)b);
}
