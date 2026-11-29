using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginInstalledList
{
    /// <summary>The installed plugins (one row each).</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<PluginInfo> Plugins { get; set; } = [];
    [Parameter]
    public bool Loading { get; set; }
    [Parameter]
    public bool Busy { get; set; }
    [Parameter]
    public EventCallback<PluginInfo> OnApprove { get; set; }
    [Parameter]
    public EventCallback<PluginInfo> OnRevoke { get; set; }
    [Parameter]
    public EventCallback<PluginInfo> OnUninstall { get; set; }

    /// <summary>Rows per page by default; the pager offers <see cref="PageSizes"/>.</summary>
    public const int DefaultPageSize = 25;
    private static readonly IReadOnlyList<int> PageSizes = [25, 50, 100];

    private static readonly string[] Filters = ["all", "attention", "in-use", "switched-off", "updates", "failed"];
    private string filter = "all";
    private string sort = "name";
    private string? text;
    private bool searchCounted;
    private int page = 1;
    private int pageSize = DefaultPageSize;
    private IReadOnlyList<PluginInfo>? filtered;
    private IReadOnlyList<PluginInfo>? filteredSource;
    private string? filteredKey;

    internal static string IdOf(PluginInfo plugin) => plugin.PluginId ?? plugin.ExpectedPluginId;
    private static string Key(PluginInfo plugin) => plugin.Sha256 + "|" + plugin.Path;
    private static string? PublisherOf(PluginInfo plugin) => plugin.Verification?.Publisher ?? plugin.Publisher;

    /// <summary>What a plugin contributes: its manifest's capabilities, else the kinds of its active contributions.</summary>
    private static IEnumerable<string> CapabilitiesOf(PluginInfo plugin) =>
        plugin.Capabilities is { Count: > 0 } declared ? declared : plugin.Contributions.Select(c => c.Split(':')[0]);

    /// <summary>The rows after search and filters: pending plugins first (they need the administrator), then by name.</summary>
    private IReadOnlyList<PluginInfo> Filtered
    {
        get
        {
            var key = string.Join("|", this.text, this.filter, this.sort);
            if (this.filtered is not null && ReferenceEquals(this.filteredSource, Plugins) && this.filteredKey == key) return this.filtered;
            var words = (this.text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var matches = this.Plugins.Where(p => Matches(p, this.filter) && words.All(w =>
                string.Join(" ", p.DisplayName, IdOf(p), PublisherOf(p), string.Join(" ", CapabilitiesOf(p)),
                    string.Join(" ", p.Lifecycle.Contributions.Select(c => c.Title))).Contains(w, StringComparison.CurrentCultureIgnoreCase)));
            this.filtered = (this.sort == "recent" ? matches.OrderByDescending(p => p.InstalledAt) : matches.OrderBy(p => p.DisplayName ?? IdOf(p),
                StringComparer.CurrentCultureIgnoreCase)).ThenBy(p => p.Path, StringComparer.Ordinal).ToList();
            filteredSource = Plugins;
            filteredKey = key;
            return filtered;
        }
    }

    private int PageCount => Math.Max(1, (int)Math.Ceiling(Filtered.Count / (double)pageSize));
    private IEnumerable<PluginInfo> PageItems => Filtered.Skip((page - 1) * pageSize).Take(pageSize);

    protected override void OnParametersSet()
    {
        if (page > PageCount) page = PageCount;
    }

    private static bool Matches(PluginInfo plugin, string kind) => kind switch
    {
        "attention" => PluginAttentionStrip.Kinds(plugin).Any(),
        "updates" => plugin.Lifecycle.UpdateVersion is not null,
        "all" => true,
        _ => plugin.Lifecycle.State == kind,
    };

    private void Open(PluginInfo plugin) => this.Navigation.NavigateTo(PluginStoreLinks.Installed(IdOf(plugin)));

    private Task NextAsync(PluginInfo plugin, string action)
    {
        CountFeature("plugins.installed.next-action." + action);
        if (action == "approve") return this.OnApprove.InvokeAsync(plugin);
        var href = PluginStoreLinks.Installed(IdOf(plugin));
        this.Navigation.NavigateTo(action switch
        {
            "update" => PluginStoreLinks.For(IdOf(plugin)),
            "settings" => "admin/plugins#plugin-loading",
            "permissions" or "licence" or "technical" => href + "?tab=" + action,
            _ => href,
        });
        return Task.CompletedTask;
    }

    private Task SetTextAsync(string? value)
    {
        text = value;
        page = 1;
        if (!searchCounted && !string.IsNullOrWhiteSpace(value))
        {
            searchCounted = true;
            CountFeature("plugins.installed.search.used");
        }
        return Task.CompletedTask;
    }

    private void SelectFilter(string kind)
    {
        this.filter = kind;
        this.page = 1;
        CountFeature("plugins.installed.filter." + kind);
    }

    private void SetSort(string value)
    {
        this.sort = value;
        this.page = 1;
        CountFeature("plugins.installed.sort." + value);
    }

    private void ClearFilters()
    {
        this.text = null;
        this.filter = "all";
        this.page = 1;
    }

    private void GoTo(int target)
    {
        page = Math.Clamp(target, 1, PageCount);
        CountFeature("plugins.installed.page");
    }

    private void ChangePageSize(int size)
    {
        pageSize = Math.Clamp(size, 1, 100);
        page = 1;
    }


    private static Tone VerificationTone(string state) => state switch
    {
        PluginPackageVerificationInfo.Trusted => Tone.Success,
        PluginPackageVerificationInfo.Invalid => Tone.Error,
        _ => Tone.Warning,
    };

}
