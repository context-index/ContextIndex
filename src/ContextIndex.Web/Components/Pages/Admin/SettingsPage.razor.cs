using System.Text.Json;
using ContextIndex.Web.Components.UI;
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class SettingsPage
{
    private string? savedDraft;
    private string Draft => JsonSerializer.Serialize(new { this.settings, this.documentationExtensions, this.codeExtensions, this.excludePatterns, this.skipFolders });
    private bool IsDirty => this.settings is not null && this.savedDraft != this.Draft;

    internal static readonly PageTab[] Views =
    [
        new("general", "General"),
        new("indexing-search", "SettingsTabIndexingSearch"),
        new("privacy-retention", "PrivacyRetention"),
        new("code-extensions", "SettingsTabCodeExtensions"),
    ];

}
