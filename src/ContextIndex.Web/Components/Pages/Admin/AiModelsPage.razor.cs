using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class AiModelsPage
{
    private string catalogQuery = "";
    protected override string PageKey => "ai-models";
    protected override TabItem[] PageTabs =>
    [
        new("loaded", this.L["AiRtFilterLoaded"]),
        new("installed", this.L["AiInstalled"]),
        new("find", this.L["AiModelsTabFind"]),
        new("settings", this.L["AiSettings"])
    ];

    protected override string? LegacyTab(string value) => value switch
    {
        "runtime" or "ai-status" => "loaded",
        "ai-catalog" or "ai-huggingface" => "find",
        "ai-other-models" or "ai-installed-catalog" => "installed",
        "hardware" or "plugin-acceleration" or "web-search" or "ai-settings" or "ai-offline" or "ai-secrets" => "settings",
        _ when RuntimeSettingAnchors.IsRuntimeField(value) => "settings",
        _ => null
    };

    private IEnumerable<ChatCatalogEntryView> CatalogForTab => (this.overview?.Catalog ?? [])
        .Where(entry => this.ActiveTab != "installed" || entry.Installed is not null);

    private IReadOnlyList<InstalledChatModel> InstalledWithLicence =>
        (this.overview?.Catalog.Select(entry => entry.Installed).OfType<InstalledChatModel>() ?? [])
        .Concat(this.overview?.OtherInstalled ?? []).Where(model => !string.IsNullOrWhiteSpace(model.License))
        .OrderBy(model => model.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    private bool MatchesSearch(string? name, string id) =>
        name?.Contains(this.catalogQuery, StringComparison.OrdinalIgnoreCase) == true ||
        id.Contains(this.catalogQuery, StringComparison.OrdinalIgnoreCase);
}
