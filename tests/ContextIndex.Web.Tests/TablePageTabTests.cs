using ContextIndex.Web.Components.Pages.Browse;

namespace ContextIndex.Web.Tests;

public sealed class TablePageTabTests
{
    [Theory]
    [InlineData("", "columns")]
    [InlineData("?tab=definitions&range=24h", "definitions")]
    [InlineData("#foreign-keys", "relationships")]
    [InlineData("", "definitions", "definitions")]
    public Task Opens_requested_or_remembered_panel_in_Arabic(string suffix, string expected, string? remembered = null) =>
        PageTabAssertions.CheckAsync("/explore/table", "explore.table", TablePage.Views,
            suffix, expected, remembered);
}
