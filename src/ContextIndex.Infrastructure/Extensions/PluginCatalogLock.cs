using Microsoft.Extensions.Configuration;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// Whether the address of the plugin catalog may be changed in the UI, the HTTP API and the CLI (owner security rule 2026-11-28). In the
/// official container image (<c>DOTNET_RUNNING_IN_CONTAINER=true</c>) the address is fixed: the configured
/// <c>ContextIndex:Plugins:Catalog:Url</c>, else the official catalog (<see cref="OfficialUrl"/>; none is published yet, then no address can be
/// set). A configured address fixes it outside containers too. Switching the catalog on and off stays allowed. Without a container and without
/// a configured address, administrators set it as before (a developer's local catalog keeps working).
/// </summary>
public sealed class PluginCatalogLock
{
    /// <summary>The configuration key of the fixed catalog address.</summary>
    public const string UrlKey = "ContextIndex:Plugins:Catalog:Url";

    /// <summary>The official plugin catalog of the container image; null until it is published.</summary>
    public const string? OfficialUrl = null;

    public PluginCatalogLock(IConfiguration? configuration)
        : this(configuration?[UrlKey], string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase))
    {
    }

    public PluginCatalogLock(string? configuredUrl, bool container)
    {
        Container = container;
        ConfiguredUrl = PluginCatalogService.Https(configuredUrl?.Trim()) is { Length: <= 500 } url ? url : null;
        Locked = container || ConfiguredUrl is not null;
        Url = ConfiguredUrl ?? (container ? OfficialUrl : null);
    }

    /// <summary>ContextIndex runs in a container (the official image sets <c>DOTNET_RUNNING_IN_CONTAINER</c>).</summary>
    public bool Container { get; }

    /// <summary>The configured address (https), null when none is configured.</summary>
    public string? ConfiguredUrl { get; }

    /// <summary>The address cannot be changed here.</summary>
    public bool Locked { get; }

    /// <summary>The fixed address while <see cref="Locked"/> (null: none is available, the catalog cannot be switched on).</summary>
    public string? Url { get; }

    /// <summary><c>container</c> or <c>configuration</c> while locked, else null.</summary>
    public string? Reason => !Locked ? null : ConfiguredUrl is null ? "container" : Container ? "container" : "configuration";
}
