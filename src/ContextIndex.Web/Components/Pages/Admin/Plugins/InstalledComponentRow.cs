using ContextIndex.Infrastructure.Plugins;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

internal sealed record InstalledComponentRow(string Key, string Name, string SearchText, PluginInfo? Plugin = null,
    string? Category = null, string? SettingsHref = null);
