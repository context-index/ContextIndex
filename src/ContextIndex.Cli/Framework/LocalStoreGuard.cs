// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security;
using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Win32;

namespace ContextIndex.Cli.Framework;

/// <summary>A ContextIndex web host installed as a service; no data directory means the default of the service account.</summary>
public sealed record InstalledService(string Name, string? DataDirectory);

/// <summary>
/// Keeps local mode from working on another data directory than the installed service without saying so. The default data directory
/// belongs to the account (<c>%LOCALAPPDATA%\ContextIndex</c>), a service has its own (<c>%ProgramData%\ContextIndex</c>): every local
/// command says which directory it uses, and a command that changes data is refused when a service uses another one and no directory
/// was chosen. The default is not switched to the service's directory: its key ring and file permissions belong to the service account.
/// </summary>
public static class LocalStoreGuard
{
    private const string WebHost = "ContextIndex.Web";

    /// <summary>False when the command must not run; the reason has been written to <paramref name="error"/>.</summary>
    public static bool Check(CliCommand command, IConfiguration configuration, TextWriter error, Func<IReadOnlyList<InstalledService>>? installedServices = null)
    {
        // These open no data directory.
        if (command.Noun is "service" or "version") return true;
        var configured = configuration["ContextIndex:DataDirectory"];
        var data = DataPaths.Resolve(configured);
        error.WriteLine($"Local mode, data directory: {data}");

        var services = (installedServices ?? Discover)();
        if (services.Count == 0 || services.Any(s => s.DataDirectory is { } directory && SameDirectory(directory, data))) return true;

        var service = services[0];
        var theirs = service.DataDirectory is { } path ? $"the data directory '{Printable(path)}'" : "the default data directory of its service account";
        var mismatch = $"the ContextIndex service '{Printable(service.Name)}' installed on this computer uses {theirs}, not '{data}'";
        var remote = command.Modes.HasFlag(CliModes.Remote) ? "pass --server <url> with an API key, or " : "";
        var reach = service.DataDirectory is { } target
            ? $"To reach the service's installation, {remote}pass --data \"{Printable(target)}\" as an account that may access it."
            : $"To reach the service's installation, {remote}set ContextIndex__DataDirectory for the service and pass the same directory with --data.";

        var chosen = ServiceDefinition.DataDirectoryConfigured(configured, Environment.GetEnvironmentVariable("CONTEXTINDEX_DATA"));
        if (chosen || command.ReadOnly)
        {
            error.WriteLine($"warning: {mismatch}. The service does not see what this command reads or changes. {reach}");
            return true;
        }
        error.WriteLine($"error: '{command.Name}' was not run: {mismatch}. {reach} To work on the other installation on purpose, pass --data \"{data}\".");
        return false;
    }

    private static bool SameDirectory(string left, string right)
    {
        static string Normal(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return string.Equals(Normal(left), Normal(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string Printable(string value) => new(value.Where(c => !char.IsControl(c)).ToArray());

    /// <summary>The installed services: Windows services, systemd units or launchd daemons that start the web host. Never throws.</summary>
    public static IReadOnlyList<InstalledService> Discover()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return DiscoverWindows();
            if (OperatingSystem.IsLinux())
                return Files(ServiceDefinition.SystemdUnitDirectory, "*.service")
                    .Select(f => FromSystemdUnit(Path.GetFileNameWithoutExtension(f.Path), f.Text)).OfType<InstalledService>().ToList();
            if (OperatingSystem.IsMacOS())
                return Files(ServiceDefinition.LaunchDaemonDirectory, "*.plist")
                    .Where(f => f.Text.Contains(WebHost, StringComparison.Ordinal))
                    .Select(f => new InstalledService(Path.GetFileNameWithoutExtension(f.Path),
                        ServiceDefinition.LaunchdValue(f.Text, ServiceDefinition.DataDirectoryVariable, "EnvironmentVariables")))
                    .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or System.Xml.XmlException)
        {
            // Unknown: the command still says which data directory it uses.
        }
        return [];
    }

    private static IEnumerable<(string Path, string Text)> Files(string directory, string pattern)
    {
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateFiles(directory, pattern))
        {
            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            yield return (path, text);
        }
    }

    /// <summary>The service of a systemd unit, or null when the unit does not start the web host.</summary>
    public static InstalledService? FromSystemdUnit(string name, string unit)
    {
        var lines = unit.Split('\n', StringSplitOptions.TrimEntries);
        if (!lines.Any(l => l.StartsWith("ExecStart=", StringComparison.Ordinal) && l.Contains(WebHost, StringComparison.Ordinal))) return null;
        var prefix = $"Environment={ServiceDefinition.DataDirectoryVariable}=";
        var line = lines.LastOrDefault(l => l.Replace("\"", "").StartsWith(prefix, StringComparison.Ordinal));
        return new InstalledService(name, line?.Replace("\"", "")[prefix.Length..]);
    }

    /// <summary>
    /// The data directory a service is configured with, as the web host resolves it: <c>ContextIndex__DataDirectory</c> of the service,
    /// else of the machine, else <c>ContextIndex:DataDirectory</c> of its appsettings.json, else <c>CONTEXTINDEX_DATA</c>.
    /// </summary>
    public static string? ConfiguredDirectory(IReadOnlyList<string> serviceEnvironment, Func<string, string?> machineVariable, string? appSettings)
    {
        string? Variable(string name) =>
            serviceEnvironment.FirstOrDefault(e => e.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..] is { Length: > 0 } own
                ? own : machineVariable(name) is { Length: > 0 } machine ? machine : null;

        var value = Variable(ServiceDefinition.DataDirectoryVariable) ?? FromAppSettings(appSettings) ?? Variable("CONTEXTINDEX_DATA");
        return value is null ? null : Environment.ExpandEnvironmentVariables(value);
    }

    private static string? FromAppSettings(string? json)
    {
        if (json is null) return null;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("ContextIndex", out var section)
                   && section.ValueKind == JsonValueKind.Object && section.TryGetProperty("DataDirectory", out var value)
                   && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
                ? value.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static List<InstalledService> DiscoverWindows()
    {
        var found = new List<InstalledService>();
        using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        foreach (var name in services?.GetSubKeyNames() ?? [])
        {
            try
            {
                using var key = services!.OpenSubKey(name);
                if (key?.GetValue("ImagePath") is not string image || !image.Contains(WebHost, StringComparison.OrdinalIgnoreCase)) continue;
                found.Add(new InstalledService(name, ConfiguredDirectory(key.GetValue("Environment") as string[] ?? [],
                    variable => Environment.GetEnvironmentVariable(variable, EnvironmentVariableTarget.Machine), AppSettingsNextTo(image))));
            }
            catch (SecurityException) { /* another product's protected key */ }
        }
        return found;
    }

    private static string? AppSettingsNextTo(string imagePath)
    {
        var executable = imagePath.StartsWith('"') ? imagePath.Split('"')[1] : imagePath;
        if (Path.GetDirectoryName(executable) is not { Length: > 0 } folder) return null;
        var file = Path.Combine(folder, "appsettings.json");
        try { return File.Exists(file) ? File.ReadAllText(file) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
