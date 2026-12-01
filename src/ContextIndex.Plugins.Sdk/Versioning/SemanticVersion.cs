// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ContextIndex.Core.Versioning;

/// <summary>
/// A Semantic Versioning 2.0.0 version (https://semver.org): <c>MAJOR.MINOR.PATCH[-PRERELEASE][+BUILD]</c>. Comparison follows
/// the specification's precedence rules: prerelease versions sort before the release (1.0.0-rc.1 &lt; 1.0.0), prerelease
/// identifiers are compared one by one (numeric identifiers numerically and below alphanumeric ones, a shorter list first),
/// and build metadata is ignored. A leading <c>v</c> (Git tag <c>v1.2.3</c>) is accepted by <see cref="TryParse"/> only
/// when <c>allowTagPrefix</c> is set.
/// </summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
{
    /// <summary>Longest version string accepted (guards against hostile input such as huge release tags).</summary>
    public const int MaxLength = 128;

    private SemanticVersion(long major, long minor, long patch, IReadOnlyList<string> prerelease, string? build)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Build = build;
    }

    public long Major { get; }
    public long Minor { get; }
    public long Patch { get; }
    /// <summary>Prerelease identifiers (empty for a release).</summary>
    public IReadOnlyList<string> Prerelease { get; }
    /// <summary>Build metadata (ignored for precedence), or null.</summary>
    public string? Build { get; }

    public bool IsPrerelease => Prerelease.Count > 0;

    /// <summary>The version without build metadata.</summary>
    public string Core => $"{Major}.{Minor}.{Patch}" + (IsPrerelease ? "-" + string.Join('.', Prerelease) : "");

    public static SemanticVersion Parse(string text, bool allowTagPrefix = false) =>
        TryParse(text, out var version, allowTagPrefix) ? version : throw new FormatException($"'{text}' is not a valid semantic version.");

    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out SemanticVersion? version, bool allowTagPrefix = false)
    {
        version = null;
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength) return false;
        var value = text;
        if (allowTagPrefix && value.Length > 1 && value[0] is 'v' or 'V') value = value[1..];
        string? build = null;
        var plus = value.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            build = value[(plus + 1)..];
            value = value[..plus];
            if (!ValidIdentifiers(build, numericLeadingZeroAllowed: true)) return false;
        }
        IReadOnlyList<string> prerelease = [];
        var dash = value.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            var pre = value[(dash + 1)..];
            value = value[..dash];
            if (!ValidIdentifiers(pre, numericLeadingZeroAllowed: false)) return false;
            prerelease = pre.Split('.');
        }
        var parts = value.Split('.');
        if (parts.Length != 3) return false;
        if (!TryNumber(parts[0], out var major) || !TryNumber(parts[1], out var minor) || !TryNumber(parts[2], out var patch)) return false;
        version = new SemanticVersion(major, minor, patch, prerelease, build);
        return true;
    }

    private static bool TryNumber(string part, out long value)
    {
        value = 0;
        if (part.Length == 0 || part.Length > 18 || !part.All(char.IsAsciiDigit)) return false;
        if (part.Length > 1 && part[0] == '0') return false;
        return long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool ValidIdentifiers(string text, bool numericLeadingZeroAllowed)
    {
        if (text.Length == 0) return false;
        foreach (var identifier in text.Split('.'))
        {
            if (identifier.Length == 0) return false;
            if (!identifier.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
            if (!numericLeadingZeroAllowed && identifier.Length > 1 && identifier[0] == '0' && identifier.All(char.IsAsciiDigit)) return false;
        }
        return true;
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        var result = Major.CompareTo(other.Major);
        if (result != 0) return result;
        result = Minor.CompareTo(other.Minor);
        if (result != 0) return result;
        result = Patch.CompareTo(other.Patch);
        if (result != 0) return result;
        if (!IsPrerelease) return other.IsPrerelease ? 1 : 0;
        if (!other.IsPrerelease) return -1;
        for (var i = 0; i < Math.Min(Prerelease.Count, other.Prerelease.Count); i++)
        {
            result = CompareIdentifier(Prerelease[i], other.Prerelease[i]);
            if (result != 0) return result;
        }
        return Prerelease.Count.CompareTo(other.Prerelease.Count);
    }

    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = left.All(char.IsAsciiDigit);
        var rightNumeric = right.All(char.IsAsciiDigit);
        if (leftNumeric && rightNumeric)
        {
            // Compare by length first: identifiers may exceed the range of long.
            var length = left.Length.CompareTo(right.Length);
            return length != 0 ? length : string.CompareOrdinal(left, right);
        }
        if (leftNumeric) return -1;
        if (rightNumeric) return 1;
        return string.CompareOrdinal(left, right);
    }

    public bool Equals(SemanticVersion? other) => other is not null && CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is SemanticVersion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, string.Join('.', Prerelease));

    public override string ToString() => Core + (Build is null ? "" : "+" + Build);

    public static bool operator ==(SemanticVersion? left, SemanticVersion? right) => left is null ? right is null : left.Equals(right);
    public static bool operator !=(SemanticVersion? left, SemanticVersion? right) => !(left == right);
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;
}
