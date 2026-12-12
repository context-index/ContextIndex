// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli;

/// <summary>
/// <c>contextindex plugins list|install|uninstall</c>: the package operations of Administration → Plugins for operators with access
/// to the server (same validation, signature policy and audit log). A running server shows an installed package immediately
/// (no restart); it still has to be approved under Administration → Plugins before it runs.
/// </summary>
public static class PluginCommands
{
    public const string Usage = "Usage: contextindex plugins list | install <package.cipkg> | uninstall <plugin-id> " +
                                "(licenses and seats: contextindex plugins --help)";

    private static AccessScope Scope => CliIdentity.Administrator;

    public static async Task<int> RunAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var sub = parsed.Arguments.FirstOrDefault() ?? "list";
        using var scope = services.CreateScope();
        switch (sub)
        {
            case "list":
            {
                var overview = await scope.ServiceProvider.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(Scope, CancellationToken.None);
                Console.WriteLine($"Plugin loading: {(overview.LoadingEnabled ? "enabled" : "disabled (ContextIndex__Plugins__Enabled=true)")}; directory: {overview.Directory}");
                if (overview.InstanceId is { } instance) Console.WriteLine($"Installation id: {instance}");
                foreach (var plugin in overview.Plugins)
                {
                    var publisher = plugin.Verification is { } v ? $"{v.State}{(v.Publisher is null ? "" : " " + v.Publisher)}" : "no manifest";
                    Console.WriteLine($"{plugin.PluginId ?? plugin.ExpectedPluginId}  {plugin.Version}  {plugin.Status}  publisher: {publisher}  {plugin.Path}");
                }
                if (overview.Plugins.Count == 0) Console.WriteLine("No plugins installed.");
                return 0;
            }
            case "install":
            {
                if (parsed.Arguments.Count < 2) return Fail(Usage);
                var file = Path.GetFullPath(parsed.Arguments[1]);
                if (!File.Exists(file)) return Fail($"'{file}' does not exist.");
                await using var stream = File.OpenRead(file);
                var result = await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>()
                    .InstallAsync(Scope, stream, Path.GetFileName(file), CancellationToken.None,
                        parsed.Has("accept-free-terms") ? FreePluginTerms.Version : null);
                Console.WriteLine($"{result.Outcome}: {result.PluginId} {result.Version}" + (result.PreviousVersion is null ? "" : $" (was {result.PreviousVersion})"));
                Console.WriteLine($"Publisher: {result.Verification.State}" + (result.Verification.Publisher is null ? "" : $" '{result.Verification.Publisher}'") +
                                  (result.Verification.FormattedFingerprint is null ? "" : $", key {result.Verification.FormattedFingerprint}"));
                if (result.Sha256 is not null) Console.WriteLine($"SHA-256: {result.Sha256}");
                Console.WriteLine(result.Message);
                foreach (var warning in result.Warnings) Console.Error.WriteLine("warning: " + warning);
                Console.WriteLine("Approve it under Administration → Plugins; it runs only after the approval.");
                if (result.FreeLicense == "statement-required")
                {
                    // Owner answer 22: no free licence without the free-licence declaration; local mode cannot ask the server's administrators.
                    Console.Error.WriteLine("The free licence was not requested: no free-licence declaration is stored. Make it with " +
                                            "'contextindex cloud free-license-declare --use person-private|person-project|organisation' (or on the ContextIndex Cloud page); " +
                                            "the licence is then requested automatically. Nothing was sent to the ContextIndex Cloud.");
                    return 2;
                }
                return 0;
            }
            case "uninstall":
            {
                if (parsed.Arguments.Count < 2) return Fail(Usage);
                var result = await scope.ServiceProvider.GetRequiredService<PluginPackageInstaller>().UninstallAsync(Scope, parsed.Arguments[1], CancellationToken.None);
                Console.WriteLine(result.Message);
                return 0;
            }
            default:
                return Fail(Usage);
        }
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
