using ContextIndex.Infrastructure.Extensions;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public sealed record FeatureSelectionChange(ExtensionPointInfo Point, IReadOnlyList<string> Before, IReadOnlyList<string> After);
