using ContextIndex.Web.Components.UI;
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class SettingsPage
{
    internal static readonly PageTab[] Views =
    [
        new("general", "General"),
        new("indexing-search", "SettingsTabIndexingSearch"),
        new("privacy-retention", "PrivacyRetention"),
        new("code-extensions", "SettingsTabCodeExtensions"),
    ];

}
