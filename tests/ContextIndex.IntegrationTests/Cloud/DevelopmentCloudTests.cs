using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.Configuration;

namespace ContextIndex.IntegrationTests.Cloud;

public sealed class DevelopmentCloudTests
{
    [Theory]
    [InlineData("off", "")]
    [InlineData("local", "http://127.0.0.1:8790")]
    [InlineData("dev", "https://account-dev.contextindex.ch")]
    [InlineData("staging", "https://account-staging.contextindex.ch")]
    public void Startup_replaces_production_settings(string choice, string url)
    {
        var publicKey = PublisherKeys.Generate().PublicKey;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DevelopmentCloudKeys:" + choice] = publicKey,
        }).Build();
        var options = new CommerceOptions { Enabled = true, LicenseKeys = ["production"] };
        DevelopmentCloud.Apply(options, configuration, choice);
        Assert.Equal(url, options.CloudUrl);
        Assert.Equal(choice != "off", options.Enabled);
        Assert.Equal(choice == "local", options.AllowLocalDevelopment);
        if (choice == "off") Assert.Empty(options.LicenseKeys);
        else Assert.Equal(choice == "staging" ? DevelopmentCloud.StagingVerifier : publicKey, Assert.Single(options.LicenseKeys));
        Assert.Throws<ArgumentException>(() => DevelopmentCloud.Apply(options, configuration, "production"));
    }
}
