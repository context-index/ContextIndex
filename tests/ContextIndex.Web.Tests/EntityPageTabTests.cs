using ContextIndex.Web.Components.Pages.Browse;

namespace ContextIndex.Web.Tests;

public sealed class EntityPageTabTests
{
    [Theory]
    [InlineData("", "overview")]
    [InlineData("?tab=diagram&range=24h", "diagram")]
    [InlineData("#incoming", "relationships")]
    [InlineData("", "diagram", "diagram")]
    public Task Opens_requested_or_remembered_panel_in_Arabic(string suffix, string expected, string? remembered = null) =>
        PageTabAssertions.CheckAsync("/explore/entity", "explore.entity", EntityPage.Views,
            suffix, expected, remembered);
}
