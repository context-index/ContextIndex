using ContextIndex.Analyzers.Code;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class PluginSettingsPage
{
    private IReadOnlyList<PluginApprovalInfo> approvals = [];
    private IReadOnlyList<TrustedPublisherInfo> publishers = [];
    private IReadOnlyList<PluginLicenseEntry> licenseEntries = [];
    private PluginPackagePolicy? policy;
    private string directory = "";
    private bool enabled;
    private bool busy;
    private int configurationApprovals;
    private IReadOnlyList<AnalyzerDescriptor> analyzers = [];

    private IReadOnlyList<LanguageAnalysis> languages = [];
    private bool treeSitterEnabled;
    private IReadOnlyList<string> treeSitterLoaded = [];
    private IReadOnlyDictionary<string, string> treeSitterFailed = new Dictionary<string, string>();

    private string TreeSitterSummary => !treeSitterEnabled ? "disabled" : treeSitterFailed.Count == 0 ? "active" : "unavailable";

    private static Tone LevelTone(CodeAnalysisLevel level) => level switch
    {
        CodeAnalysisLevel.Compiler or CodeAnalysisLevel.Parser => Tone.Success,
        CodeAnalysisLevel.Syntax => Tone.Accent,
        CodeAnalysisLevel.Structural => Tone.Info,
        _ => Tone.Neutral,
    };

    private string? revealed;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var fragment = new Uri(this.Navigation.Uri).Fragment.TrimStart('#');
        if (fragment.Length == 0 || this.revealed == fragment) return;
        try
        {
            if (await this.JS.InvokeAsync<bool>("ci.reveal", [Uri.UnescapeDataString(fragment)])) this.revealed = fragment;
        }
        catch (Microsoft.JSInterop.JSDisconnectedException) { }
        catch (InvalidOperationException) { }
    }

    protected override Task OnInitializedAsync() => LoadAsync();
    protected override Task OnPluginsChangedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        await TryAsync(async () =>
        {
            var overview = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(scope, ct));
            this.approvals = overview.Approvals;
            this.enabled = overview.LoadingEnabled;
            this.directory = overview.Directory;
            this.configurationApprovals = overview.ConfigurationApprovalCount;
            this.publishers = overview.TrustedPublishers ?? [];
            this.policy = overview.PackagePolicy;
            this.licenseEntries = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginLicenseService>().ListAsync(ct));
        });
        // Plugin analyzers first (what an administrator approved is on the first page, however many built-in analyzers there are), then by type and id.
        analyzers = Registry.Describe().OrderBy(a => a.Origin == "built-in").ThenBy(a => a.Type, StringComparer.Ordinal).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        // The level that applies on this machine: Tree-sitter languages fall back to the structural analyzer when the native library,
        // a grammar or the switch keeps Tree-sitter from running.
        treeSitterEnabled = CodeAnalysisCatalog.TreeSitterEnabled;
        (treeSitterLoaded, treeSitterFailed) = CodeAnalysisCatalog.TreeSitterGrammarStatus();
        languages = CodeAnalysisCatalog.Describe();
    }

    private async Task RevokeAsync(string sha256, string name)
    {
        if (!await Confirm.AskAsync(L["Revoke"], L["PluginRevokeConfirm", name], L["Revoke"], L["Cancel"])) return;
        busy = true;
        PluginActionResult? result = null;
        var ok = await TryAsync(async () => result = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().RevokeAsync(scope, sha256, ct)));
        busy = false;
        if (ok && result is not null)
        {
            Toast.Add(result.Message, result.Outcome == "restart-required" ? ToastLevel.Warning : ToastLevel.Success);

        }
        await LoadAsync();
    }

}
