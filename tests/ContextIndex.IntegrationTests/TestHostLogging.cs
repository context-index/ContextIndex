// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;

namespace ContextIndex.IntegrationTests;

/// <summary>Logging of the test hosts (WebApplicationFactory of the real web host).</summary>
internal static class TestHostLogging
{
    /// <summary>
    /// Removes the Windows event log provider that <c>WebApplication.CreateBuilder</c> adds on Windows. Test hosts must not write their
    /// warnings into the machine's Application log, and the provider fails every later log call once its <c>EventLog</c> is disposed
    /// ("Cannot access a disposed object. Object name: 'EventLogInternal'"), which turned a late log call during a host's shutdown into a
    /// failing fixture. The console provider (test output) and the tests' own providers stay.
    /// </summary>
    public static IWebHostBuilder WithoutEventLog(this IWebHostBuilder builder) =>
        builder.ConfigureServices(services =>
        {
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(ILoggerProvider) && d.ImplementationType == typeof(EventLogLoggerProvider)).ToList())
                services.Remove(descriptor);
        });
}

public sealed class TestHostLoggingTests
{
    [Fact]
    public async Task Test_hosts_do_not_log_to_the_windows_event_log()
    {
        await using var web = new WebTestFactory();
        Assert.DoesNotContain(web.Services.GetServices<ILoggerProvider>(), p => p is EventLogLoggerProvider);
        await using var fixture = new ContextIndexWebFactory();
        Assert.DoesNotContain(fixture.Services.GetServices<ILoggerProvider>(), p => p is EventLogLoggerProvider);
        // The console provider (test output) is kept.
        Assert.Contains(web.Services.GetServices<ILoggerProvider>(), p => p is Microsoft.Extensions.Logging.Console.ConsoleLoggerProvider);
    }
}
