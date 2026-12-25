// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Cloud;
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
                var use = parsed.Value("use")?.Trim().ToLowerInvariant();
                if (use is not null && !CloudFreeLicenseUses.IsValid(use)) return Fail("--use must be person-private, person-project or organisation.");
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
                // Held back now, or before (the same package installed again with --use, as the message below suggests).
                var heldBack = result.FreeLicense == CloudService.StatementRequired
                               || use is not null && result.Outcome == "unchanged" && result.PluginId is { Length: > 0 } installedId
                               && (await scope.ServiceProvider.GetRequiredService<CloudService>().GetFreeLicenseStatusAsync(Scope, installedId, CancellationToken.None))
                                   .Attempt?.Error == CloudService.StatementRequired;
                if (heldBack)
                {
                    // Owner answers 2 and 22: no free licence without the free-licence declaration for the current licence terms. --use makes it here
                    // (audited), then the licence is requested with it; without --use the tool stops (exit code 2) and nothing is sent.
                    if (use is null)
                    {
                        Console.Error.WriteLine("The free licence was not requested: no free-licence declaration is stored for the current licence terms. Repeat with " +
                                                "--use person-private|person-project|organisation (or make it on the ContextIndex Cloud page); the licence is then " +
                                                "requested automatically. Nothing was sent to the ContextIndex Cloud.");
                        return 2;
                    }
                    var cloud = scope.ServiceProvider.GetRequiredService<CloudService>();
                    var licence = await cloud.RequestFreePluginLicenseAsync(Scope, result.PluginId, new CloudFreeLicenseDeclarationRequest(use), CancellationToken.None);
                    Console.Error.WriteLine($"Free-licence declaration saved: {use}.");
                    Console.WriteLine($"Free licence of {result.PluginId}: {licence.LicenseId ?? "requested"}.");
                }
                return 0;
            }
            case "uninstall":
            {
                if (parsed.Arguments.Count < 2) return Fail(Usage);
                var service = scope.ServiceProvider.GetRequiredService<PluginUninstallService>();
                if (parsed.Has("dry-run"))
                {
                    var preview = await service.PreviewAsync(Scope, parsed.Arguments[1], CancellationToken.None);
                    foreach (var kind in preview.Data)
                        Console.WriteLine($"{kind.Kind}  {kind.Count}" + (kind.Bytes is { } bytes ? $"  {bytes} bytes" : ""));
                    return 0;
                }
                var kinds = UninstallKinds(parsed.Value("delete-data"));
                var result = await service.UninstallAsync(Scope, parsed.Arguments[1], kinds, parsed.Value("confirm-id"), CancellationToken.None);
                Console.WriteLine(result.Message);
                return result.Failed.Count == 0 ? 0 : 1;
            }
            default:
                return Fail(Usage);
        }
    }

    /// <summary>The kinds of <c>--delete-data</c>: a comma separated list, or <c>all</c>.</summary>
    public static IReadOnlyList<string> UninstallKinds(string? value) => value?.Trim() switch
    {
        null or "" => [],
        "all" => PluginDataKindNames.All,
        var list => list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
    };

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
