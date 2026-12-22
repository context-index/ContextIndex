// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Net;
using ContextIndex.Core.Versioning;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.Pages.Account;

public partial class ClientAgentPage
{
    private ClientAgentAccountView? view;
    private ClientAgentOwnUsage? usage;
    private int usageDays = ClientAgentUsageReportService.DefaultDays;
    private IReadOnlyList<string> groups = [];
    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    private CreatedEnrollmentCode? issued;
    private Infrastructure.ClientAgents.AgentPackageMirror? mirror;
    private bool includeCode;
    private bool preparingSettings;

    private const string DownloadsRoute = "/api/v1/account/agent/downloads/";
    private const string ChecksumsFileName = Infrastructure.ClientAgents.ClientAgentPackageService.ChecksumsFileName;

    /// <summary>The settings file next to an agent installer (P2-02, P2-03): the server address and, when asked for, a one-time installer code.</summary>
    internal const string SettingsFileName = "contextindex-agent.json";

    private static string PackageUrl(Infrastructure.ClientAgents.AgentPackageFile file) => DownloadsRoute + Uri.EscapeDataString(file.FileName);

    /// <summary>The package of the browser's system on the mirror: the installer when there is one (msi, pkg), else the archive.</summary>
    private Infrastructure.ClientAgents.AgentPackageFile? PrimaryPackage
    {
        get
        {
            if (mirror is null || browserOs is null) return null;
            var preferred = ClientAgentDownloads.Platforms.First(p => p.Os == browserOs).Rid;
            var candidates = mirror.Files.Where(f => f.Os == browserOs).OrderBy(f => f.RuntimeIdentifier == preferred ? 0 : 1)
                .ThenBy(f => f.Kind is "msi" or "pkg" ? 0 : f.Kind == "archive" ? 1 : 2).ToList();
            return candidates.FirstOrDefault();
        }
    }

    private string KindLabel(Infrastructure.ClientAgents.AgentPackageFile file) => file.Kind switch
    {
        "archive" => L["AgentKindArchive", file.RuntimeIdentifier],
        var kind => L["AgentKindInstaller", kind.ToUpperInvariant(), file.RuntimeIdentifier],
    };

    private string BrowserCommand => $"contextindex-agent enroll {ServerAddress}";

    /// <summary>Installing the primary package with the server address, then connecting in the browser.</summary>
    private string? InstallCommand => PrimaryPackage is not { } package ? null : package.Kind switch
    {
        "msi" => $"msiexec /i {package.FileName} SERVER_URL={ServerAddress}\ncontextindex-agent enroll",
        "pkg" => $"sudo installer -pkg {package.FileName} -target /\ncontextindex-agent enroll {ServerAddress}",
        "deb" => $"sudo apt install ./{package.FileName}\ncontextindex-agent enroll {ServerAddress}",
        "rpm" => $"sudo dnf install ./{package.FileName}\ncontextindex-agent enroll {ServerAddress}",
        _ => null,
    };

    /// <summary>The settings file: the server address, and the code only when the user asked for one (an installer code, valid for days).</summary>
    internal static string SettingsFile(string server, string? enrollmentCode)
    {
        var json = new System.Text.Json.Nodes.JsonObject { ["server"] = server };
        if (enrollmentCode is not null) json["enrollmentCode"] = enrollmentCode;
        return json.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private async Task DownloadSettingsAsync()
    {
        preparingSettings = true;
        string? code = null;
        var ok = true;
        if (includeCode)
        {
            var sessionGroups = groups;
            CreatedEnrollmentCode? created = null;
            ok = await TryAsync(async () => created = await QueryAsync((sp, scope, ct) =>
                sp.Get<IClientAgentDashboard>().CreateCodeAsync(scope, AgentEnrollmentPurposes.Installer, sessionGroups, ct)));
            code = created?.Code;
            ok = ok && code is not null;
        }
        preparingSettings = false;
        if (!ok) return;
        CountFeature(ClientAgentUsage.DownloadSettingsFile);
        try
        {
            await JS.InvokeVoidAsync("ci.downloadText", SettingsFileName, "application/json", SettingsFile(ServerAddress, code));
        }
        catch (JSException) { }
        catch (JSDisconnectedException) { }
    }

    private void CountPackage(Infrastructure.ClientAgents.AgentPackageFile file) => CountFeature(ClientAgentUsage.Download(file.FileName));
    private string? browserOs;
    private bool creating;
    private bool showRevoked;
    private bool renameOpen;
    private bool renaming;
    private bool localTimesPending;
    private AgentDeviceInfo? renameTarget;
    private string? newName;

    /// <summary>The build whose agent archives are offered (the agent of the server's own version).</summary>
    internal ProductBuild Build { get; set; } = ProductInfo.Current;

    private IReadOnlyList<ClientAgentDownloads.Archive> Archives => ClientAgentDownloads.For(Build.Version, Build.Repository, Build.IsDevelopmentBuild);

    /// <summary>The archive of the browser's operating system (the usual architecture), or null when the browser does not say.</summary>
    private ClientAgentDownloads.Archive? Primary => browserOs is null ? null : Archives.FirstOrDefault(a => a.Os == browserOs);

    private string? DocsUrl => DocumentationLinks.ForPage(Options.Documentation.BaseUrl, "user-guide/client-agent", CircuitCulture.UiCulture, Options.Documentation.ResolveVersion());

    private IReadOnlyList<AgentDeviceInfo> VisibleDevices => view is null ? [] : showRevoked ? view.Devices : view.Devices.Where(d => d.RevokedAt is null).ToList();

    private int ActiveDevices => view?.Devices.Count(d => d.RevokedAt is null) ?? 0;

    private double QuotaShare => view is null || view.QuotaBytes <= 0 ? 0 : Math.Clamp((double)view.StoredBytes / view.QuotaBytes, 0, 1);

    private string EnrollCommand => issued is null ? "" : $"contextindex-agent enroll {ServerAddress} --code {issued.Code}";

    /// <summary>The address the agent enrolls against: the public base URL, else the address of this page.</summary>
    private string ServerAddress => !string.IsNullOrWhiteSpace(Options.PublicBaseUrl) ? Options.PublicBaseUrl.TrimEnd('/') : Navigation.BaseUri.TrimEnd('/');

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        groups = user is null ? [] : user.FindAll("groups").Concat(user.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();
        if (Prerendering) return;
        await LoadAsync();
        // Once per visit (and on a new period): reading it is counted.
        await LoadUsageAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !Prerendering)
        {
            try
            {
                browserOs = ClientAgentDownloads.OsFromBrowser(await JS.InvokeAsync<string?>("ci.clientPlatform"));
                StateHasChanged();
            }
            catch (JSException)
            {
                // No platform: every archive is listed under "Other platforms".
            }
            catch (JSDisconnectedException)
            {
            }
        }
        if (localTimesPending)
        {
            localTimesPending = false;
            try { await JS.InvokeVoidAsync("ci.localTimes"); }
            catch (JSException) { }
            catch (JSDisconnectedException) { }
        }
    }

    private Task UsagePeriodAsync(int days)
    {
        usageDays = days;
        return LoadUsageAsync();
    }

    private async Task LoadUsageAsync()
    {
        var days = usageDays;
        await TryAsync(async () => usage = await QueryAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().OwnUsageAsync(scope, days, ct)));
    }

    private async Task LoadAsync()
    {
        var sessionGroups = groups;
        await TryAsync(async () => view = await QueryAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().GetAccountAsync(scope, sessionGroups, ct)));
        mirror = Services.GetService(typeof(Infrastructure.ClientAgents.ClientAgentPackageService)) is Infrastructure.ClientAgents.ClientAgentPackageService packages
            ? packages.Mirror() is { Files.Count: > 0 } stored ? stored : null
            : null;
    }

    private static string OsName(string os) => os switch
    {
        "windows" => "Windows",
        "macos" => "macOS",
        _ => "Linux",
    };

    internal static string PlatformLabel(AgentDeviceInfo device)
    {
        var os = ClientAgentDownloads.Platforms.FirstOrDefault(p => string.Equals(p.Rid, device.Platform, StringComparison.OrdinalIgnoreCase)).Os;
        if (os is null) return device.OsDescription ?? device.Platform;
        return $"{OsName(os)} ({device.Platform})" + (string.IsNullOrWhiteSpace(device.OsDescription) ? "" : $" · {device.OsDescription}");
    }

    internal static StatusKind StateKind(string state) => state switch
    {
        ClientSourceStates.Active => StatusKind.Success,
        ClientSourceStates.Paused => StatusKind.Disabled,
        ClientSourceStates.Suspended => StatusKind.Stale,
        ClientSourceStates.QuotaExceeded => StatusKind.Failed,
        ClientSourceStates.ResyncRequired => StatusKind.Warning,
        _ => StatusKind.Neutral,
    };

    /// <summary>"Valid until {0}" with {0} as a &lt;time&gt; that js/ci.js shows in the browser's time zone (the server's time with its offset without script).</summary>
    private MarkupString ValidUntil(DateTimeOffset expires)
    {
        const string Marker = "__CI_TIME__";
        var sentence = WebUtility.HtmlEncode(L["AgentCodeValidUntil", Marker].Value);
        var local = expires.ToLocalTime();
        var fallback = WebUtility.HtmlEncode(local.ToString("HH:mm", CultureInfo.InvariantCulture) + " (UTC" + local.ToString("zzz", CultureInfo.InvariantCulture) + ")");
        var at = expires.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        return new MarkupString(sentence.Replace(Marker, $"<time datetime=\"{at}\" data-ci-local-time>{fallback}</time>", StringComparison.Ordinal));
    }

    private async Task CreateCodeAsync()
    {
        creating = true;
        var sessionGroups = groups;
        CreatedEnrollmentCode? created = null;
        await TryAsync(async () => created = await QueryAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().CreateCodeAsync(scope, null, sessionGroups, ct)));
        creating = false;
        if (created is null) return;
        issued = created;
        localTimesPending = true;
    }

    private async Task WithdrawCodeAsync()
    {
        if (issued is not { } current) return;
        if (await TryAsync(() => ExecuteAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().RevokeCodeAsync(scope, current.Id, ct)), L["AgentCodeWithdrawn"]))
            issued = null;
    }

    /// <summary>The code was used or written down: forget it (it is never shown again) and show the new device.</summary>
    private async Task DoneAsync()
    {
        issued = null;
        await LoadAsync();
    }

    private void CountCopiedCommand() => CountFeature(ClientAgentUsage.CodeCopiedCommand);

    private void CountDownload() => CountFeature(ClientAgentUsage.DownloadArchive);

    private void OpenRename(AgentDeviceInfo device)
    {
        FieldErrors.Clear();
        renameTarget = device;
        newName = device.Name;
        renameOpen = true;
    }

    private async Task RenameAsync()
    {
        if (renameTarget is not { } device) return;
        renaming = true;
        var name = newName ?? "";
        var ok = await TryInlineAsync(() => ExecuteAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().RenameDeviceAsync(scope, device.Id, name, ct)),
            L["AgentDeviceRenamed", name]);
        renaming = false;
        if (!ok) return;
        renameOpen = false;
        await LoadAsync();
    }

    private async Task RevokeAsync(AgentDeviceInfo device)
    {
        if (!await Confirm.AskAsync(L["Revoke"], L["AgentRevokeConfirm", device.Name], L["Revoke"], L["Cancel"])) return;
        if (await TryAsync(() => ExecuteAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().RevokeDeviceAsync(scope, device.Id, ct)), L["AgentDeviceRevokedToast", device.Name]))
            await LoadAsync();
    }
}
