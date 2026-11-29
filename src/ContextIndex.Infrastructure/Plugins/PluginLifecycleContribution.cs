using ContextIndex.Core.Extensions;

namespace ContextIndex.Infrastructure.Plugins;

public sealed record PluginLifecycleContribution(
    string Point, string Key, string Title, bool Selected, bool InUse, IReadOnlyList<UiContributionView> Items);
