using ContextIndex.E2ETests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public class PluginConfigurationFixture : ServerFixture
{
    private readonly IDataProtectionProvider provider = new EphemeralDataProtectionProvider();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton(this.provider),
    };
}
