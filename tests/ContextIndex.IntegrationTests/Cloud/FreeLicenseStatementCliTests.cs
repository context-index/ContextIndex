// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Commands;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.IntegrationTests.Parity;
using ContextIndex.IntegrationTests.Plugins;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using ContextIndex.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Cloud;

/// <summary>
/// The free-licence declaration on every path of a running server (owner answer 22, 2026-12-12), like a tool that makes you accept its
/// licences on the command line: the HTTP API refuses a free licence request without it (400 with the field use); the CLI asks the two
/// questions on the terminal before it requests a free licence (also after installing a free plugin, whose licence the server held back),
/// and without a terminal it stops with exit code 2 and sends no request. The fake ContextIndex Cloud is the one of the cloud tests.
/// </summary>
[Collection(nameof(CliParityTests))]
public sealed class FreeLicenseStatementCliTests(FreeLicenseStatementCliTests.Factory factory) : IClassFixture<FreeLicenseStatementCliTests.Factory>
{
    private const string Id = "acme.free-statement";
    private const string FreePluginPath = "/api/v1/free-plugin-licenses";
    private static readonly PublisherKeyPair Publisher = PublisherKeys.Generate();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed class Factory : WebTestFactory, IAsyncLifetime
    {
        public FakeCloud Cloud { get; } = new(CloudClient.HostVersion);
        public string AdminKeyFile { get; } = Path.Combine(Path.GetTempPath(), "ci-statement-admin-" + Guid.NewGuid().ToString("N") + ".key");
        public string AdminKey { get; private set; } = "";

        public Factory() => Cloud.Plugins.Add(new FakeCloud.Plugin(Id, "Free statement", Personal: true, TrialDays: null, FreePlugin: true));

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Commerce:Enabled"] = "true",
            ["ContextIndex:Commerce:CloudUrl"] = FakeCloud.Origin,
            ["ContextIndex:Commerce:LicenseKeys:0"] = Cloud.Key.PublicKey,
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "1",
            ["ContextIndex:Plugins:Enabled"] = "true",
            ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:Name"] = "Acme Ltd",
            ["ContextIndex:Plugins:Signing:TrustedPublisherKeys:0:PublicKey"] = Publisher.PublicKey,
            ["ContextIndex:Plugins:Signing:FirstPartyKeyFingerprints:0"] = PublisherKeys.FormatFingerprint(Publisher.Fingerprint),
        };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.AddHttpClient(CloudClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
            services.AddHttpClient(CloudDownloadManager.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Cloud);
        }

        public async ValueTask InitializeAsync()
        {
            var admin = await EnsureAdminAsync();
            AdminKey = await CreateScopedKeyAsync(admin, [Core.Security.ApiKeyScopes.Admin]);
            await File.WriteAllTextAsync(AdminKeyFile, AdminKey);
        }

        public override async ValueTask DisposeAsync()
        {
            File.Delete(AdminKeyFile);
            await base.DisposeAsync();
        }
    }

    private sealed record Result(int ExitCode, string Output, string Error);

    /// <summary>The tool in this process against the test server; <paramref name="input"/> null: no terminal (input redirected).</summary>
    private async Task<Result> CliAsync(string? input, params string[] args)
    {
        var previous = RemoteApi.HandlerFactory;
        RemoteApi.HandlerFactory = () => factory.Server.CreateHandler();
        try
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var exit = await CliApplication.RunAsync([.. args, "--server", "http://localhost", "--api-key-file", factory.AdminKeyFile], output, error,
                new StringReader(input ?? ""), inputRedirected: input is null);
            return new Result(exit, output.ToString(), error.ToString());
        }
        finally
        {
            RemoteApi.HandlerFactory = previous;
        }
    }

    private static byte[] Package()
    {
        var host = PluginCompatibility.CurrentHostVersion;
        return TestPackages.LinesPackage(Id, host, "s:", new PackageSigningKey(Publisher.PrivateKeyPem, "Acme Ltd"), manifest: $$"""
            {
              "schemaVersion": 1, "id": "{{Id}}", "name": "Free statement", "version": "{{host}}", "hostVersion": "{{host}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
              "pluginApiVersion": 1, "pluginApiMinorVersion": 6, "host": { "minVersion": "0.0.1" }, "capabilities": [ "content-analyzer" ],
              "activation": { "requiresRestart": false }, "pricing": { "model": "free" }
            }
            """);
    }

    private int FreePluginCalls => factory.Cloud.Calls.Count(c => c.Path == FreePluginPath);

    [Fact]
    public void The_held_back_plugins_are_found_at_any_depth_of_an_install_answer()
    {
        // plugins host-version-update: the install results are items of the answer; other commands may nest them in objects.
        var answer = JsonNode.Parse("""
            {
              "hostVersion": "0.9.0", "updated": 2, "failed": 0,
              "items": [
                { "pluginId": "acme.one", "outcome": "updated", "freeLicense": "statement-required" },
                { "pluginId": "acme.two", "outcome": "updated", "freeLicense": "issued" }
              ],
              "result": { "install": { "pluginId": "acme.three", "freeLicense": "statement-required" } },
              "other": { "pluginId": 7, "freeLicense": "statement-required" }
            }
            """);
        Assert.Equal(["acme.one", "acme.three"], FreeLicenseStatement.Pending(answer).ToArray());
        Assert.Empty(FreeLicenseStatement.Pending(JsonNode.Parse("""{ "pluginId": "acme.one", "freeLicense": null }""")));
    }

    [Fact]
    public async Task Without_the_declaration_the_API_refuses_and_the_CLI_asks_or_stops()
    {
        // The CLI installs the free plugin; the server held its free licence back and there is no terminal: exit code 2, nothing requested.
        var package = Path.Combine(factory.Root, "free-statement.cipkg");
        await File.WriteAllBytesAsync(package, Package(), Ct);
        var install = await CliAsync(null, "plugins", "install", package);
        Assert.Equal(CliExitCodes.Failed, install.ExitCode);
        Assert.Contains("was not requested: no free-licence declaration is stored", install.Error, StringComparison.Ordinal);
        Assert.Contains("--use", install.Error, StringComparison.Ordinal);
        Assert.Equal(0, FreePluginCalls);

        // The HTTP API (the plugin is installed now): refused with a problem detail naming the field use; nothing reaches the cloud.
        using var client = factory.CreateKeyClient(factory.AdminKey);
        using (var response = await client.PostAsync($"/api/v1/admin/cloud/free-plugin-licenses/{Id}", null, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("use", out _), problem.RootElement.ToString());
        }
        Assert.Equal(0, FreePluginCalls);

        // The same for the explicit request without a terminal.
        var request = await CliAsync(null, "cloud", "free-plugin-license", Id);
        Assert.Equal(CliExitCodes.Failed, request.ExitCode);
        Assert.Contains("Repeat with --use person-private, person-project or organisation", request.Error, StringComparison.Ordinal);
        Assert.Equal(0, FreePluginCalls);

        // A wrong answer on the terminal is asked again; an empty one cancels without a request.
        var cancelled = await CliAsync("3\n\n", "cloud", "free-plugin-license", Id);
        Assert.Equal(CliExitCodes.Negative, cancelled.ExitCode);
        Assert.Contains("Who uses ContextIndex?", cancelled.Error, StringComparison.Ordinal);
        Assert.Equal(0, FreePluginCalls);

        // On a terminal: the two questions (a private person, for a project), then the licence is requested with the declaration.
        var asked = await CliAsync("1\n2\n", "cloud", "free-plugin-license", Id);
        Assert.True(asked.ExitCode == 0, asked.Error);
        Assert.Contains("As a private person, I use it", asked.Error, StringComparison.Ordinal);
        Assert.Contains("Free-licence declaration saved: person-project", asked.Error, StringComparison.Ordinal);
        var sent = factory.Cloud.Calls.Last(c => c.Path == FreePluginPath);
        Assert.Equal("person-project", JsonNode.Parse(sent.Body)!["declaration"]!["use"]!.GetValue<string>());
        var declaration = JsonNode.Parse((await CliAsync(null, "cloud", "free-license-declaration", "--json")).Output)!;
        Assert.Equal("person-project", declaration["use"]!.GetValue<string>());
        Assert.False(declaration["required"]!.GetValue<bool>());

        // Stored now: no question any more; --use changes it without a question.
        var again = await CliAsync(null, "cloud", "free-plugin-license", Id, "--use", "organisation");
        Assert.True(again.ExitCode == 0, again.Error);
        Assert.Equal("organisation", JsonNode.Parse(factory.Cloud.Calls.Last(c => c.Path == FreePluginPath).Body)!["declaration"]!["use"]!.GetValue<string>());
        var wrong = await CliAsync(null, "cloud", "free-plugin-license", Id, "--use", "company");
        Assert.Equal(CliExitCodes.Failed, wrong.ExitCode);
    }
}
