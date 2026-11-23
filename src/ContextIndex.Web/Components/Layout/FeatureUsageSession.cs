namespace ContextIndex.Web.Components.Layout;

/// <summary>Per circuit (scoped): whether the session's theme and UI language were counted for the feature usage already.</summary>
public sealed class FeatureUsageSession
{
    public bool Counted { get; set; }
}
