using ContextIndex.Core.Indexing;
using ContextIndex.Core.Settings;
using ContextIndex.IntegrationTests.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The runtime setting <see cref="SystemSettings.IndexingMaxCpuPercent"/> drives the process-wide indexing CPU budget: loading
/// and saving apply it at once (running jobs pick it up), out-of-range values are clamped. Not parallel: the budget is global.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class IndexingCpuLimitSettingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saving_the_setting_reconfigures_the_budget_and_clamps_the_value()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();
        try
        {
            var settings = await store.GetAsync(Ct);
            Assert.Equal(IndexingCpuBudget.DefaultPercent, settings.IndexingMaxCpuPercent);
            Assert.Equal(IndexingCpuBudget.DefaultPercent, IndexingCpuBudget.Percent);

            settings.IndexingMaxCpuPercent = 30;
            await store.SaveAsync(settings, "test", Ct);
            Assert.Equal(30, IndexingCpuBudget.Percent);
            Assert.Equal(IndexingCpuBudget.ThreadsFor(30, Environment.ProcessorCount), IndexingCpuBudget.MaxThreads);
            Assert.Equal(30, (await store.GetAsync(Ct)).IndexingMaxCpuPercent);

            settings.IndexingMaxCpuPercent = 3;
            await store.SaveAsync(settings, "test", Ct);
            Assert.Equal(IndexingCpuBudget.MinPercent, (await store.GetAsync(Ct)).IndexingMaxCpuPercent);
            Assert.Equal(IndexingCpuBudget.MinPercent, IndexingCpuBudget.Percent);
            Assert.True(IndexingCpuBudget.MaxThreads >= 1);
        }
        finally
        {
            IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        }
    }
}
