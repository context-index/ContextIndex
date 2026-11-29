namespace ContextIndex.Web.Components.UI;

/// <summary>A tab of <see cref="TabBar"/>.</summary>
public sealed record TabItem(string Key, string Label, int? Count = null, string? Icon = null, string? UiId = null, string? PanelId = null);
