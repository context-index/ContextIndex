using ContextIndex.Modules.Notifications;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class NotificationsPage
{
    private string channelQuery = "";
    private string deliveryQuery = "";
    private string templateQuery = "";
    private string ruleQuery = "";

    private IReadOnlyList<NotificationTypeView> MatchingTypes(string query)
    {
        if (this.view is null) return [];
        var search = query.Trim();
        return this.view.Types.Where(type =>
            type.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
            || (type.Name ?? NotificationUi.TypeName(this.L, type.Id)).Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || (type.PluginName ?? type.PluginId ?? this.L["AccelerationSource_built-in"].Value).Contains(search, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }
}
