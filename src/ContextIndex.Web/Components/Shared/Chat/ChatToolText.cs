// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Chat;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Localized one-line descriptions of the read-only project tool calls ("Looked up statistics for Shop").</summary>
public static class ChatToolText
{
    /// <summary>Where looked-up data comes from: the release notes, the documentation, else project data (resource keys and icon).</summary>
    public static (string LabelKey, string HintKey, string Icon) Origin(IReadOnlyList<ChatProjectData> data) =>
        data.Count > 0 && data.All(d => d.Tool == ChatTools.ReleaseNotes) ? ("ChatOriginReleaseNotes", "ChatOriginReleaseNotesHint", Icons.Megaphone)
        : data.Count > 0 && data.All(d => d.Tool == ChatTools.Documentation) ? ("ChatOriginDocumentation", "ChatOriginDocumentationHint", Icons.Help)
        : ("ChatOriginData", "ChatOriginDataHint", Icons.Database);

    public static string Label(IStringLocalizer localizer, ChatProjectData call, string projectName)
    {
        var project = string.IsNullOrWhiteSpace(call.ProjectId) ? null : projectName;
        var subject = call.Subject ?? "";
        return call.Tool switch
        {
            ChatTools.ListProjects => localizer["ChatToolListProjects", call.ResultCount],
            ChatTools.ProjectStatistics => localizer["ChatToolStatistics", project ?? "?"],
            ChatTools.FindEntities => project is null ? localizer["ChatToolEntitiesAll", subject] : localizer["ChatToolEntities", subject, project],
            ChatTools.FindFiles => project is null ? localizer["ChatToolFilesAll", subject] : localizer["ChatToolFiles", subject, project],
            ChatTools.ReadFile => project is null ? localizer["ChatToolReadAll", subject] : localizer["ChatToolRead", subject, project],
            ChatTools.ProjectStructure => localizer["ChatToolStructure", project ?? "?"],
            ChatTools.ReleaseNotes => subject.Length == 0 ? localizer["ChatToolReleaseNotes"] : localizer["ChatToolReleaseNotesFor", subject],
            ChatTools.Documentation => subject.Length == 0 ? localizer["ChatToolDocumentation"] : localizer["ChatToolDocumentationFor", subject],
            _ => localizer["ChatToolUnknown", call.Tool],
        };
    }
}
