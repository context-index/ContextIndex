// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Sockets;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

// logs/entry: a real error entry of the application log, on a host of its own.
public sealed partial class DocsPartC
{
    /// <summary>
    /// <c>logs/entry</c>: an embedding model download on a server that cannot reach the download host. The host's model download client
    /// connects to a closed local port instead (an offline server: the connection is refused for real), the product's download service
    /// fails and logs its error with the exception and the trace; the Logs page then shows that entry in its drawer. A host of its own
    /// (fresh data directory <c>data-offline</c>) keeps the failed download away from the other screenshots.
    /// </summary>
    public async Task CaptureLogEntryAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-offline");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Log entry of a failed download (fresh data directory data-offline, no route to the download host)");
        await using var offline = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            // Every connection of the model downloads ends at a closed local port: refused, as on a server without internet access.
            services.AddHttpClient("models").ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // A proxy of the machine that runs the generator would otherwise be named in the logged error instead of the host.
                UseProxy = false,
                ConnectCallback = async (_, cancellationToken) =>
                {
                    var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, UnreachableOtlpPort), cancellationToken);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                },
            });
        }, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
        });
        await offline.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, null);

        var downloads = offline.Services.GetRequiredService<ModelDownloadService>();
        downloads.StartDownload(ModelCatalog.Fp16ModelId, licenseAccepted: true);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (downloads.GetState(ModelCatalog.Fp16ModelId) is { Error: null } && DateTime.UtcNow < deadline) await Task.Delay(300);
        log($"    download of {ModelCatalog.Fp16ModelId}: {downloads.GetState(ModelCatalog.Fp16ModelId).Error ?? "no error within a minute"}");
        await offline.Services.GetRequiredService<ContextIndex.Infrastructure.Logging.LogStore>().FlushAsync();

        string state;
        await using (var signIn = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = offline.BaseUrl, Locale = "en-US" }))
        {
            var login = await signIn.NewPageAsync();
            await login.GotoAsync("/account/login");
            await login.Locator("#userName").FillAsync(DocsScenario.AdminUserName);
            await login.Locator("#password").FillAsync(DemoHost.AdminPassword);
            await login.Locator("form[action='/account/login'] button[type=submit]").ClickAsync();
            await login.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
            state = await signIn.StorageStateAsync();
        }

        foreach (var variant in DocsVariant.All)
        {
            try
            {
                await using var context = await AdminCentralContextAsync(browser, offline, variant, state);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/logs");
                await page.Locator("[data-testid=logs-count]").WaitForAsync(new() { Timeout = 60_000 });
                await SearchLogsAsync(page, "Error", ModelCatalog.Fp16ModelId);
                if (await page.Locator("[data-testid=logs-open-entry]").CountAsync() == 0)
                {
                    Fail($"logs/entry [{variant}]", new InvalidOperationException("no error entry of the failed download in the log store"));
                    continue;
                }
                await page.Locator("[data-testid=logs-open-entry]").First.ClickAsync();
                await page.Locator("[data-testid=logs-entry-exception]").WaitForAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "logs/entry", "[data-testid=logs-entry]", new Regions
                {
                    { "facts", "dl.logs-facts" },
                    { "message", "[data-testid=logs-entry-message]" },
                    { "exception", "[data-testid=logs-entry-exception]" },
                    { "related", ".ci-drawer-body > .ci-cluster" },
                }, focus: true);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException) { Fail($"logs/entry [{variant}]", ex); }
        }
    }
}
