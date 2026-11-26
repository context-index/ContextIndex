using System.Globalization;
using System.Resources;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Tests;

/// <summary>Administration → Observability and → Logs: every metric group, set, level and channel has a text in every UI language.</summary>
public sealed class ObservabilityUiTests
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    [Theory]
    [MemberData(nameof(Languages))]
    public void Metric_groups_sets_levels_and_channels_are_translated(string code)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        var keys = TelemetryCatalog.Groups.SelectMany(g => new[] { "ObsGroup_" + g.Id, "ObsGroupHint_" + g.Id })
            .Concat(TelemetryCatalog.Sets.SelectMany(s => new[] { "ObsSet_" + s.Id.Replace('.', '_'), "ObsSetHint_" + s.Id.Replace('.', '_') }))
            .Concat(ObservabilityLogLevels.All.Select(l => "LogLevel_" + l))
            .Concat(new[] { "ui", "api", "mcp", "oauth", "background" }.Select(c => "LogsChannel_" + c))
            .Concat(["NavObservability", "NavLogs"]).ToList();
        // A text that is pending in the language shows the English one (checked by the English row): reported, not checked here.
        var pending = PendingTranslations.PendingKeys("SharedResource", code, keys);
        PendingTranslations.Report($"{code}: observability texts", pending);
        var english = CultureInfo.GetCultureInfo("en");
        foreach (var key in keys.Except(pending))
        {
            var text = Resources.GetString(key, culture);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: {key} missing");
            if (code != "en" && key.StartsWith("ObsSetHint_", StringComparison.Ordinal))
                Assert.NotEqual(Resources.GetString(key, english), text);
        }
    }

    [Fact]
    public void The_pages_are_administrator_entries_of_the_administration_section()
    {
        var administration = NavCatalog.Sections.Single(s => s.LabelKey == "Administration");
        Assert.Contains(administration.Entries, e => e.Href == "/admin/observability" && e.AdminOnly);
        Assert.Contains(administration.Entries, e => e.Href == "/admin/logs" && e.AdminOnly);
    }
}
