namespace ContextIndex.Infrastructure.Extensions;

/// <summary>Who hid a UI contribution for everyone and when (shown by the theme switch's dialog about the Dark Mode plugin).</summary>
public sealed class UiHiddenMark
{
    public string? By { get; set; }

    public DateTimeOffset At { get; set; }
}
