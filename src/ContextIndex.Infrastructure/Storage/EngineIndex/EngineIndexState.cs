// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>The id of one build of a search index: eight lower-case hexadecimal digits, part of a file or schema name.</summary>
public static class EngineIndexBuild
{
    public const int Length = 8;
    private const string Digits = "0123456789abcdef";

    public static string New() => RandomNumberGenerator.GetHexString(Length, lowercase: true);

    /// <summary>The build id rebuilt from the fixed digits, or null. Stored text never reaches a path or SQL as it is.</summary>
    public static string? Parse(string? value)
    {
        if (value is not { Length: Length }) return null;
        var build = new char[Length];
        for (var i = 0; i < Length; i++)
        {
            var digit = Digits.IndexOf(value[i], StringComparison.Ordinal);
            if (digit < 0) return null;
            build[i] = Digits[digit];
        }
        return new string(build);
    }

    public static string Require(string? value) => Parse(value) ?? throw new ArgumentException("The build id of the search index is invalid.", nameof(value));
}

/// <summary>One build of the search index.</summary>
/// <param name="Build"><see cref="EngineIndexBuild"/>.</param>
/// <param name="InstanceId">The id the engine gave the store; another one means that the content was replaced.</param>
/// <param name="ValidatedAt">When the comparison with the current tables passed.</param>
/// <param name="ConfirmedAt">When an administrator switched the search to it.</param>
public sealed record EngineIndexBuildState(string Build, string InstanceId, DateTimeOffset ValidatedAt, DateTimeOffset? ConfirmedAt = null);

/// <summary>
/// Which build of the search index a knowledge database uses, kept in the database itself. <see cref="Active"/> answers searches;
/// <see cref="Candidate"/> is a validated rebuild that waits for the confirmation. Null and null: searches use the product's own tables.
/// </summary>
public sealed record EngineIndexState(EngineIndexBuildState? Active, EngineIndexBuildState? Candidate)
{
    public static readonly EngineIndexState None = new(null, null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    /// <summary>The stored state; unreadable text or an invalid build id counts as "no index".</summary>
    public static EngineIndexState Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return None;
        try
        {
            return JsonSerializer.Deserialize<EngineIndexState>(json, Json) is { } state ? new(Checked(state.Active), Checked(state.Candidate)) : None;
        }
        catch (JsonException)
        {
            return None;
        }
    }

    private static EngineIndexBuildState? Checked(EngineIndexBuildState? state) =>
        state is not null && EngineIndexBuild.Parse(state.Build) is { } build && !string.IsNullOrEmpty(state.InstanceId) ? state with { Build = build } : null;

    public bool Uses(string build) => Active?.Build == build || Candidate?.Build == build;
}
