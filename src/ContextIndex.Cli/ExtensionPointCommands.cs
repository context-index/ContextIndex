using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli;

/// <summary>
/// <c>contextindex plugins extensions|vector-spaces|compositions|catalog|analytics|savings|acceleration|branding|features</c>: the extension
/// points of plugin API 1.3 for operators with access to the server, with the same services, validation and audit log as the administration
/// page and the HTTP API (<c>/api/v1/admin/extension-points</c>, <c>/api/v1/admin/plugins/catalog</c>). Output is JSON.
/// </summary>
public static class ExtensionPointCommands
{
    public const string Usage = """
        Usage: contextindex plugins extensions [select <point> <key[,key...]|builtin> [project]]
               contextindex plugins vector-spaces <project> [build <profile-id> | rollback]
               contextindex plugins vector-spaces activate|cancel|remove <version-id>
               contextindex plugins compositions [set <id> <name> <member,member...> | delete <id> | propose <project>]
               contextindex plugins catalog [on <https-url> | off | refresh]
               contextindex plugins analytics [project] [limit]
               contextindex plugins savings [from yyyy-MM-dd] [to yyyy-MM-dd] [project]
               contextindex plugins acceleration | branding | features <project> [query]
        """;

    public static readonly IReadOnlySet<string> Subcommands =
        new HashSet<string>(["extensions", "vector-spaces", "compositions", "catalog", "analytics", "savings", "acceleration", "branding", "features"], StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static AccessScope Scope => CliIdentity.Administrator;

    public static async Task<int> RunAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var args = parsed.Arguments;
        string Arg(int i) => i < args.Count ? args[i] : "";
        var ct = CancellationToken.None;
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        switch (Arg(0))
        {
            case "extensions" when args.Count == 1:
                return Print(await sp.GetRequiredService<ExtensionPointHost>().DescribeAsync(Scope, ct));
            case "extensions" when Arg(1) == "select" && args.Count >= 4:
            {
                var keys = Arg(3) == "builtin" ? [] : Arg(3).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                return Print(await sp.GetRequiredService<ExtensionPointHost>().SelectAsync(Scope, Arg(2), new ExtensionSelectionRequest(keys, args.Count > 4 ? Arg(4) : null), ct));
            }
            case "vector-spaces" when Arg(1) is "activate" or "cancel" or "remove" && args.Count == 3:
            {
                var vectorSpaces = sp.GetRequiredService<VectorSpaceService>();
                if (Arg(1) == "remove")
                {
                    await vectorSpaces.RemoveAsync(Scope, Arg(2), ct);
                    Console.WriteLine("Removed.");
                    return 0;
                }
                return Print(Arg(1) == "activate" ? await vectorSpaces.ActivateAsync(Scope, Arg(2), ct) : await vectorSpaces.CancelAsync(Scope, Arg(2), ct));
            }
            case "vector-spaces" when args.Count == 2:
                return Print(await sp.GetRequiredService<VectorSpaceService>().ListAsync(Scope, Arg(1), ct));
            case "vector-spaces" when Arg(2) == "build" && args.Count == 4:
                return Print(await sp.GetRequiredService<VectorSpaceService>().CreateAsync(Scope, Arg(1), new VectorSpaceCreateRequest(Arg(3)), ct));
            case "vector-spaces" when Arg(2) == "rollback" && args.Count == 3:
                return Print(await sp.GetRequiredService<VectorSpaceService>().RollbackAsync(Scope, Arg(1), ct));
            case "compositions" when args.Count == 1:
                return Print(await sp.GetRequiredService<ProjectCompositionService>().ListAsync(Scope, ct));
            case "compositions" when Arg(1) == "set" && args.Count == 5:
                return Print(await sp.GetRequiredService<ProjectCompositionService>().SaveAsync(Scope, Arg(2),
                    new ProjectCompositionRequest(Arg(3), Arg(4).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)), ct));
            case "compositions" when Arg(1) == "delete" && args.Count == 3:
                await sp.GetRequiredService<ProjectCompositionService>().DeleteAsync(Scope, Arg(2), ct);
                Console.WriteLine("Deleted.");
                return 0;
            case "compositions" when Arg(1) == "propose" && args.Count == 3:
                return Print(await sp.GetRequiredService<ProjectCompositionService>().ProposeAsync(Scope, Arg(2), ct));
            case "catalog" when args.Count == 1:
                return Print(await sp.GetRequiredService<PluginCatalogService>().GetAsync(Scope, ct));
            case "catalog" when Arg(1) == "on" && args.Count == 3:
                return Print(await sp.GetRequiredService<PluginCatalogService>().SetAsync(Scope, new PluginCatalogSettingsRequest(true, Arg(2)), ct));
            case "catalog" when Arg(1) == "off" && args.Count == 2:
            {
                var current = await sp.GetRequiredService<PluginCatalogService>().GetAsync(Scope, ct);
                return Print(await sp.GetRequiredService<PluginCatalogService>().SetAsync(Scope, new PluginCatalogSettingsRequest(false, current.Url), ct));
            }
            case "catalog" when Arg(1) == "refresh" && args.Count == 2:
                return Print(await sp.GetRequiredService<PluginCatalogService>().RefreshAsync(Scope, ct));
            case "analytics" when args.Count <= 3:
                return Print(await sp.GetRequiredService<IndexRunAnalytics>().ListAsync(Scope, args.Count > 1 ? Arg(1) : null, null,
                    args.Count > 2 && int.TryParse(Arg(2), CultureInfo.InvariantCulture, out var limit) ? limit : null, ct));
            case "savings" when args.Count <= 4:
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var from = args.Count > 1 ? DateOnly.ParseExact(Arg(1), "yyyy-MM-dd", CultureInfo.InvariantCulture) : today.AddDays(-30);
                var to = args.Count > 2 ? DateOnly.ParseExact(Arg(2), "yyyy-MM-dd", CultureInfo.InvariantCulture) : today;
                return Print(await sp.GetRequiredService<SavingsMeter>().ListAsync(Scope, from, to, args.Count > 3 ? Arg(3) : null, false, ct));
            }
            case "acceleration" when args.Count == 1:
                return Print(sp.GetRequiredService<ExecutionProviderHost>().Describe());
            case "branding" when args.Count == 1:
            {
                var current = sp.GetRequiredService<BrandingService>().Current;
                return Print(new
                {
                    current.Source, current.ProductName, Logo = current.Logo is not null, Favicon = current.Favicon is not null, Theme = current.ThemeCss is not null,
                    current.Footer, current.Problems,
                });
            }
            case "features" when args.Count == 2:
                return Print(await sp.GetRequiredService<FeatureMapService>().GetAsync(Scope, Arg(1), "en", ct));
            case "features" when args.Count >= 3:
                return Print(await sp.GetRequiredService<FeatureMapService>().SearchAsync(Scope, Arg(1), string.Join(' ', args.Skip(2)), 20, ct));
            default:
                Console.Error.WriteLine("error: " + Usage);
                return 2;
        }
    }

    private static int Print<T>(T value)
    {
        Console.WriteLine(JsonSerializer.Serialize(value, Json));
        return 0;
    }

    /// <summary>The extension points this CLI knows (for the help).</summary>
    public static string Points => string.Join(", ", PluginExtensionPoints.All.Select(p => p.Name));
}
