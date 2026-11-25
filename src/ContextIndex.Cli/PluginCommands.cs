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
    public const string Usage = "Usage: contextindex plugins list | install <package.cipkg> [--allow-unverified] | uninstall <plugin-id> | licenses | license <plugin-id> | " +
                                "license-set | license-remove | license-settings | seat-claim | seat-request | seat-activate-online | seat-import | seat-deactivate | seat-receipt " +
                                "(contextindex plugins license --help)";

    private static AccessScope Scope => CliIdentity.Administrator;

    public static async Task<int> RunAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var sub = parsed.Arguments.FirstOrDefault() ?? "list";
        if (LicenseCommands.Commands.Contains(sub)) return await LicenseCommands.RunAsync(services, parsed);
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
                    .InstallAsync(Scope, stream, Path.GetFileName(file), parsed.Has("allow-unverified"), CancellationToken.None);
                Console.WriteLine($"{result.Outcome}: {result.PluginId} {result.Version}" + (result.PreviousVersion is null ? "" : $" (was {result.PreviousVersion})"));
                Console.WriteLine($"Publisher: {result.Verification.State}" + (result.Verification.Publisher is null ? "" : $" '{result.Verification.Publisher}'") +
                                  (result.Verification.FormattedFingerprint is null ? "" : $", key {result.Verification.FormattedFingerprint}"));
                if (result.Sha256 is not null) Console.WriteLine($"SHA-256: {result.Sha256}");
                Console.WriteLine(result.Message);
                foreach (var warning in result.Warnings) Console.Error.WriteLine("warning: " + warning);
                Console.WriteLine("Approve it under Administration → Plugins; it runs only after the approval.");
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
