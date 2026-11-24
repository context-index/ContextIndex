namespace ContextIndex.Web.Components.UI;

public enum WarmupStepState
{
    Pending,
    Current,
    Done,
}

/// <summary>One phase in the list of <see cref="ModelWarmupMeter"/> ("Read the model file", done).</summary>
public sealed record WarmupStep(string Text, WarmupStepState State);
