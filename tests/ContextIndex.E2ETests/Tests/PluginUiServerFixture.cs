using ContextIndex.E2ETests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public sealed class PluginUiServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()),
    };
}
