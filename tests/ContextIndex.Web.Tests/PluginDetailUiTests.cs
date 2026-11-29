using Bunit;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;

namespace ContextIndex.Web.Tests;

public sealed class PluginDetailUiTests
{
    [Theory]
    [InlineData(PluginStatuses.NotApproved, "approve")]
    [InlineData(PluginStatuses.PermissionsPending, "permissions")]
    [InlineData(PluginStatuses.Failed, "technical")]
    [InlineData(PluginStatuses.Approved, "activate")]
    [InlineData(PluginStatuses.BlockedByConfiguration, "settings")]
    public async Task Next_action_uses_the_shared_lifecycle(string status, string expected)
    {
        await using var context = TestHost.Create();
        var plugin = new PluginInfo("advanced-calculator", "", 0, "", status, null, "advanced-calculator",
            null, null, null, null, null, null, [], [], false, true, false, false, false);
        string? action = null;
        var cut = context.Render<PluginNextActionButton>(p => p.Add(c => c.Plugin, plugin)
            .Add(c => c.UiId, "admin.plugins.detail.next-action").Add(c => c.OnAction, (string value) => action = value));
        cut.Find("button").Click();
        Assert.Equal(expected, action);
    }
}
