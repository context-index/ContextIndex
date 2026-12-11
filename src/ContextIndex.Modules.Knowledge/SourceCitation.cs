// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Serialization;

namespace ContextIndex.Modules.Knowledge;

/// <summary>The indexed location shared by chat evidence and coding-assistant citations.</summary>
public record SourceCitation
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public string? ProjectName { get; init; }
    public required long DocumentId { get; init; }
    public required string Source { get; init; }
    public required string Path { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    public string? Branch { get; init; }
    public string? Commit { get; init; }
    public string Citation => CitationFormatter.Location(ProjectId, Source, Path, StartLine, EndLine);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RepositoryRelativePath { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Column { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Symbol { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Excerpt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResourceUri { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DashboardUrl { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LocalUri { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Freshness { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Markdown { get; init; }
}
