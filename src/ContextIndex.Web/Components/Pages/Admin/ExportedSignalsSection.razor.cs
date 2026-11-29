using ContextIndex.Web.Observability;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ExportedSignalsSection
{
    private string metricSearch = "";

    private IEnumerable<ExportedMetricGroup> FilteredGroups
    {
        get
        {
            foreach (var group in this.Signals!.Groups)
            {
                var search = this.metricSearch.Trim();
                if (this.L["ObsGroup_" + group.Id].Value.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                {
                    yield return group;
                    continue;
                }
                var matches = group.Metrics.Where(m => m.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Meter.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Description?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
                if (matches.Count > 0) yield return group with { Metrics = matches };
            }
        }
    }
}
