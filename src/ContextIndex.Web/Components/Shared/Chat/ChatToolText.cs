using ContextIndex.Modules.Chat;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Localized one-line descriptions of the read-only project tool calls ("Looked up statistics for Shop").</summary>
public static class ChatToolText
{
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
            _ => localizer["ChatToolUnknown", call.Tool],
        };
    }
}
