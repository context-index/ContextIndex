using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>OpenAPI generation only needs keys for the lifetime of its in-memory server.</summary>
public class OpenApiTestFactory : ContextIndexWebFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
    }
}
