// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginInstalledList
{
    [Inject]
    private AnalyzerRegistry Registry { get; set; } = default!;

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
    /// <summary>A plugin's "Share this plugin's usage statistics" switch was changed (the page reloads its plugins).</summary>
    [Parameter]
    public EventCallback OnUsageSharingChanged { get; set; }

    /// <summary>Rows per page by default; the pager offers <see cref="PageSizes"/>.</summary>
    public const int DefaultPageSize = 25;
    private static readonly IReadOnlyList<int> PageSizes = [25, 50, 100];

    private static readonly string[] Filters = ["all", "built-in", "attention", "in-use", "switched-off", "updates", "failed"];
    private string filter = "all";
    private string sort = "name";
    private string? text;
    private bool searchCounted;
    private bool builtInsShown;
    private int page = 1;
    private int pageSize = DefaultPageSize;
    private IReadOnlyList<InstalledComponentRow> inventory = [];
    private IReadOnlyList<InstalledComponentRow> searched = [];
    private IReadOnlyList<InstalledComponentRow> filtered = [];

    internal static string IdOf(PluginInfo plugin) => plugin.PluginId ?? plugin.ExpectedPluginId;
    private static string Key(PluginInfo plugin) => plugin.Sha256 + "|" + plugin.Path;
    private static string? PublisherOf(PluginInfo plugin) => plugin.Verification?.Publisher ?? plugin.Publisher;

    /// <summary>What a plugin contributes: its manifest's capabilities, else the kinds of its active contributions.</summary>
    private static IEnumerable<string> CapabilitiesOf(PluginInfo plugin) =>
        plugin.Capabilities is { Count: > 0 } declared ? declared : plugin.Contributions.Select(c => c.Split(':')[0]);

    private IEnumerable<InstalledComponentRow> BuiltIns()
    {
        foreach (var analyzer in this.Registry.Describe().Where(a => a.Origin == "built-in"))
        {
            var name = analyzer.Id switch
            {
                "csharp-syntax" => "C#",
                "csharp-roslyn" => "C# (Roslyn)",
                "sql" => "SQL",
                "html" => "HTML / SVG",
                "dart" => "Dart / Flutter",
                "markdown" => "Markdown",
                "mermaid-file" => "Mermaid · " + this.L["FilesDiscovered"],
                "mermaid" => "Mermaid",
                "text" => this.L["CodeLevel_Text"].Value,
                "config" => this.L["CodeLevel_Configuration"].Value,
                "code" => this.L["CodeLevel_Structural"].Value,
                "tree-sitter" => "Tree-sitter",
                "tree-sitter-calls" => "Tree-sitter · " + this.L["LanguageFeatureCalls"],
                "manifests" => this.L["PluginBuildManifests"].Value,
                "html-fragment" => "HTML · " + this.L["PluginCodeFragment"],
                "sql-fragment" => "SQL · " + this.L["PluginCodeFragment"],
                "attachment-image" => this.L["AttachmentType_image"].Value,
                "attachment-pdf" => "PDF",
                "attachment-docx" => "Word",
                "attachment-pptx" => "PowerPoint",
                "attachment-xlsx" => "Excel",
                _ => analyzer.DisplayName,
            };
            yield return this.BuiltIn("analyzer." + analyzer.Id, name, "LanguageAnalyzer",
                "admin/settings#analyzer-registry", analyzer.DisplayName);
        }

        const string sources = "projects?settings=project-folders";
        yield return this.BuiltIn("filesystem", this.L["MonFileSystem"], "PluginStoreCategory_connectors", sources);
        yield return this.BuiltIn("git-worktree", "Git · " + this.L["GitModeWorkingTree"], "PluginStoreCategory_connectors", sources);
        yield return this.BuiltIn("git-ref", "Git · " + this.L["GitModeRef"], "PluginStoreCategory_connectors", sources);
        const string providers = "admin/models?tab=providers";
        yield return this.BuiltIn("onnx", "ONNX", "EmbeddingProviders", providers);
        yield return this.BuiltIn("ollama", "Ollama", "EmbeddingProviders", providers);
        yield return this.BuiltIn("openai-compatible", this.L["AiOpenAiCompatible"], "EmbeddingProviders", providers);
        foreach (var backend in new[] { "DirectML", "CoreML", "CPU" })
            yield return this.BuiltIn(backend.ToLowerInvariant(), backend, "PluginStoreCategory_acceleration", "admin/models?tab=hardware");
        const string vectorSpaces = "projects?settings=vector-spaces";
        yield return this.BuiltIn("sqlite", "SQLite", "ExtensionPoint_vector-search", vectorSpaces);
        yield return this.BuiltIn("pgvector", "pgvector (PostgreSQL)", "ExtensionPoint_vector-search", vectorSpaces);
        yield return this.BuiltIn("light", this.L["ThemeLight"], "ThemeSwitchLabel", "admin/plugins#theme-switch");
    }

    private InstalledComponentRow BuiltIn(string id, string name, string categoryKey, string href, string? aliases = null)
    {
        string category = this.L[categoryKey];
        return new(id, name, string.Join(" ", name, id, category, this.L["ExtensionPointBuiltIn"], aliases),
            Category: category, SettingsHref: href);
    }

    private int PageCount => Math.Max(1, (int)Math.Ceiling(this.filtered.Count / (double)this.pageSize));
    private IEnumerable<InstalledComponentRow> PageItems => this.filtered.Skip((this.page - 1) * this.pageSize).Take(this.pageSize);

    protected override void OnParametersSet()
    {
        this.inventory = this.Plugins.Select(p => new InstalledComponentRow(Key(p), p.DisplayName ?? IdOf(p),
            string.Join(" ", p.DisplayName, IdOf(p), PublisherOf(p), string.Join(" ", CapabilitiesOf(p)),
                string.Join(" ", p.Lifecycle.Contributions.Select(c => c.Title))), p)).Concat(this.BuiltIns()).ToList();
        this.ApplyFilters();
    }

    private void ApplyFilters()
    {
        var words = (this.text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        this.searched = this.inventory.Where(row => words.All(word => row.SearchText.Contains(word, StringComparison.CurrentCultureIgnoreCase))).ToList();
        var matches = this.searched.Where(row => Matches(row, this.filter));
        this.filtered = matches.OrderByDescending(row => row.Plugin?.Lifecycle.NextStep == "approve")
            .ThenBy(row => row.Plugin is null)
            .ThenByDescending(row => this.sort == "recent" ? row.Plugin?.InstalledAt : null)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Key, StringComparer.Ordinal).ToList();
        this.page = Math.Min(this.page, this.PageCount);
    }

    protected override void OnAfterRender(bool firstRender)
    {
        base.OnAfterRender(firstRender);
        if (this.builtInsShown || this.Loading || !this.PageItems.Any(row => row.Plugin is null)) return;
        this.builtInsShown = true;
        this.CountFeature("plugins.installed.built-in.shown");
    }

    private static bool Matches(InstalledComponentRow row, string kind) =>
        row.Plugin is { } plugin ? Matches(plugin, kind) : kind is "all" or "built-in";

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
        this.text = value;
        this.page = 1;
        this.ApplyFilters();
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
        this.ApplyFilters();
        CountFeature("plugins.installed.filter." + kind);
    }

    private void SetSort(string value)
    {
        this.sort = value;
        this.page = 1;
        this.ApplyFilters();
        CountFeature("plugins.installed.sort." + value);
    }

    private void ClearFilters()
    {
        this.text = null;
        this.filter = "all";
        this.page = 1;
        this.ApplyFilters();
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
