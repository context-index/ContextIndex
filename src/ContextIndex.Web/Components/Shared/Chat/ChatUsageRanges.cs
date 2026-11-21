using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>Periods of the chat analytics.</summary>
public static class ChatUsageRanges
{
    public static IReadOnlyList<UiOption<string>> Options(IStringLocalizer localizer) =>
    [
        new("24h", localizer["Range24h"]), new("7d", localizer["Range7d"]), new("30d", localizer["Range30d"]), new("90d", localizer["Range90d"]),
        new("365d", localizer["ChatRange365d"]),
    ];
}
