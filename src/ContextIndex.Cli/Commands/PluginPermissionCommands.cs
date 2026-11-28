using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex plugins permissions|permission-grant|permission-deny|credential-set|credential-remove</c>: the declared permissions of plugins
/// (plugin API 1.6) and their credentials, in both modes with the same validation and audit log as Administration → Plugins. Credential values
/// come from a prompt or <c>CONTEXTINDEX_SECRET</c> and are never printed.
/// </summary>
public static class PluginPermissionCommands
{
    private const string Permissions = "api/v1/admin/plugins/permissions";
    private const string Credentials = "api/v1/admin/plugins/credentials";
    private static AccessScope Scope => CliIdentity.Administrator;

    public static IEnumerable<CliCommand> All()
    {
        yield return new("plugins permissions", "[plugin-id]", "Declared plugin permissions (network hosts, credentials, sensitive capabilities) with the decisions.",
            CliModes.Both, [], "GET /api/v1/admin/plugins/permissions, GET /api/v1/admin/plugins/permissions/{pluginId}", [], ListAsync,
            Details: "States: granted, denied, pending. A plugin whose required permission is pending or denied is not loaded; one with an optional " +
                     "permission that is not granted runs limited. Credentials show only whether a value is stored.");
        yield return new("plugins permission-grant", "<plugin-id> <permission-id|all>", "Grant declared permissions (several ids separated by commas; all: every declared one).",
            CliModes.Both, [], "PUT /api/v1/admin/plugins/permissions/{pluginId}", ["plugin.permission.granted"], c => DecideAsync(c, granted: true),
            Details: "Permission ids: network:<host>, credential:<name>, capability:<name> (contextindex plugins permissions <plugin-id>). A plugin whose " +
                     "required permissions are all granted is activated when it is approved.");
        yield return new("plugins permission-deny", "<plugin-id> <permission-id|all>", "Deny declared permissions (a denied required permission keeps the plugin disabled).",
            CliModes.Both, [], "PUT /api/v1/admin/plugins/permissions/{pluginId}", ["plugin.permission.denied"], c => DecideAsync(c, granted: false), Confirm: true);
        yield return new("plugins credential-set", "<plugin-id> <name>", "Enter or replace a credential the plugin declares (value: prompt or CONTEXTINDEX_SECRET).",
            CliModes.Both, [], "PUT /api/v1/admin/plugins/credentials/{pluginId}/{name}", ["plugin.credential.set"], CredentialSetAsync,
            Details: "The value is encrypted with the server's Data Protection keys and never shown, logged or audited. The plugin reads it only while " +
                     "the credential permission is granted.");
        yield return new("plugins credential-remove", "<plugin-id> <name>", "Remove a stored plugin credential.", CliModes.Both, [],
            "DELETE /api/v1/admin/plugins/credentials/{pluginId}/{name}", ["plugin.credential.removed"], CredentialRemoveAsync, Confirm: true);
    }

    private static PluginAdministrationService Service(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<PluginAdministrationService>();

    private static async Task<int> ListAsync(CliContext c)
    {
        var id = c.OptionalArgument(0);
        IReadOnlyList<PluginPermissionsInfo> plugins;
        if (c.IsRemote)
        {
            var node = await c.Remote.GetAsync(id is null ? Permissions : $"{Permissions}/{E(id)}");
            if (c.Json) { c.PrintNode(node); return 0; }
            plugins = id is null ? node.Deserialize<List<PluginPermissionsInfo>>(CliOutput.Web) ?? [] : [node.Deserialize<PluginPermissionsInfo>(CliOutput.Web)!];
        }
        else
        {
            using var scope = c.CreateScope();
            plugins = id is null
                ? await Service(scope).ListPermissionsAsync(Scope, CancellationToken.None)
                : [await Service(scope).GetPermissionsAsync(Scope, id, CancellationToken.None)];
            if (c.Json) { c.Print(id is null ? plugins : plugins[0]); return 0; }
        }
        foreach (var plugin in plugins) Print(c, plugin);
        if (plugins.Count == 0) c.Line("No installed plugin declares permissions.");
        return 0;
    }

    private static void Print(CliContext c, PluginPermissionsInfo plugin)
    {
        c.Line($"{plugin.PluginId} {plugin.Version}: {plugin.Summary}{(plugin.Active ? " (running)" : "")}");
        foreach (var p in plugin.Permissions)
        {
            var extra = p.Kind == "network" ? $" [{p.Scope}]" : p.Kind == "credential" ? (p.CredentialSet == true ? " [value stored]" : " [no value]") : "";
            c.Line($"  {p.State,-8} {p.Id}{extra}{(p.Optional ? " (optional)" : "")}{(p.Purpose is { } purpose ? " - " + purpose : "")}");
        }
    }

    private static async Task<int> DecideAsync(CliContext c, bool granted)
    {
        var id = c.Argument(0, "plugin id");
        var wanted = c.Argument(1, "permission id or all");
        if (!granted) c.Confirm($"Deny {wanted} for '{id}'? A denied required permission keeps the plugin disabled.");
        IReadOnlyList<string> ids;
        if (wanted == "all")
        {
            var current = c.IsRemote
                ? (await c.Remote.GetAsync($"{Permissions}/{E(id)}")).Deserialize<PluginPermissionsInfo>(CliOutput.Web)!
                : await WithScope(c, s => Service(s).GetPermissionsAsync(Scope, id, CancellationToken.None));
            ids = current.Permissions.Select(p => p.Id).ToList();
        }
        else ids = wanted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var request = new DecidePluginPermissionsRequest(ids.Select(p => new PluginPermissionDecision(p, granted)).ToList());
        PluginPermissionsResult result;
        if (c.IsRemote)
        {
            var node = await c.Remote.PutAsync($"{Permissions}/{E(id)}", CliContext.ToNode(request));
            if (c.Json) { c.PrintNode(node); return 0; }
            result = node.Deserialize<PluginPermissionsResult>(CliOutput.Web)!;
        }
        else
        {
            result = await WithScope(c, s => Service(s).DecidePermissionsAsync(Scope, id, request, CancellationToken.None));
            if (c.Json) { c.Print(result); return 0; }
        }
        Print(c, result.Plugin);
        if (result.Message is { } message) c.Line(message);
        return 0;
    }

    private static async Task<int> CredentialSetAsync(CliContext c)
    {
        var id = c.Argument(0, "plugin id");
        var name = c.Argument(1, "credential name");
        var request = new SetPluginCredentialRequest(c.ReadSecret($"Value of {name}: ", "CONTEXTINDEX_SECRET"));
        if (c.IsRemote)
        {
            c.PrintNode(await c.Remote.PutAsync($"{Credentials}/{E(id)}/{E(name)}", CliContext.ToNode(request)));
            return 0;
        }
        var info = await WithScope(c, s => s.ServiceProvider.GetRequiredService<PluginCredentialService>().SetAsync(Scope, id, name, request, CancellationToken.None));
        c.Print(info, x => x.Line($"Credential '{name}' of '{id}' stored (encrypted)."));
        return 0;
    }

    private static async Task<int> CredentialRemoveAsync(CliContext c)
    {
        var id = c.Argument(0, "plugin id");
        var name = c.Argument(1, "credential name");
        c.Confirm($"Remove the credential '{name}' of '{id}'?");
        if (c.IsRemote) await c.Remote.DeleteAsync($"{Credentials}/{E(id)}/{E(name)}");
        else await WithScope(c, async s => { await s.ServiceProvider.GetRequiredService<PluginCredentialService>().RemoveAsync(Scope, id, name, CancellationToken.None); return 0; });
        c.Line($"Credential '{name}' of '{id}' removed.");
        return 0;
    }

    private static async Task<T> WithScope<T>(CliContext c, Func<IServiceScope, Task<T>> action)
    {
        using var scope = c.CreateScope();
        return await action(scope);
    }
}
