// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class ClientAgentsPage
{
    /// <summary>The editable form of <see cref="ClientAgentPolicy"/>: sizes in MB, lists one entry per line.</summary>
    internal sealed class PolicyForm
    {
        public bool Enabled { get; set; }
        public List<string> AllowedRoles { get; set; } = [];
        public string? AllowedGroups { get; set; }
        public string? AllowedUsers { get; set; }
        public string? GroupQuotas { get; set; }
        public long QuotaMb { get; set; }
        public long MaxFileMb { get; set; }
        public int MaxFilesPerSource { get; set; }
        public int MaxSourcesPerUser { get; set; }
        public int MaxDevicesPerUser { get; set; }
        public string? ExtraExcludePatterns { get; set; }
        public string SecretScan { get; set; } = ClientAgentSecretScanModes.Skip;
        public int EnrollmentCodeMinutes { get; set; }
        public int InstallerCodeDays { get; set; }
        public int TokenRotationDays { get; set; }
        public int DeviceInactiveDays { get; set; }
        public int OffboardingRetentionDays { get; set; }
        public int StaleDeviceDays { get; set; }
        public int QuotaWarningPercent { get; set; }
        public int MaxConcurrentRuns { get; set; }
        public int CpuLimitPercent { get; set; }
        public int DebounceSeconds { get; set; }
        public string StorageProvider { get; set; } = ClientAgentStorageProviders.Sqlite;
        public string AutoUpdate { get; set; } = ClientAgentAutoUpdateModes.Notify;
        public string? MinimumAgentVersion { get; set; }

        public static PolicyForm From(ClientAgentPolicy p) => new()
        {
            Enabled = p.Enabled, AllowedRoles = [.. p.AllowedRoles], AllowedGroups = Lines(p.AllowedGroups), AllowedUsers = Lines(p.AllowedUsers),
            GroupQuotas = Lines([.. p.GroupQuotaBytes.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} = {g.Value / ClientAgentPolicy.MiB}")]),
            QuotaMb = p.QuotaBytesPerUser / ClientAgentPolicy.MiB, MaxFileMb = p.MaxFileBytes / ClientAgentPolicy.MiB, MaxFilesPerSource = p.MaxFilesPerSource,
            MaxSourcesPerUser = p.MaxSourcesPerUser, MaxDevicesPerUser = p.MaxDevicesPerUser, ExtraExcludePatterns = Lines(p.ExtraExcludePatterns), SecretScan = p.SecretScan,
            EnrollmentCodeMinutes = p.EnrollmentCodeMinutes, InstallerCodeDays = p.InstallerCodeDays, TokenRotationDays = p.TokenRotationDays,
            DeviceInactiveDays = p.DeviceInactiveDays, OffboardingRetentionDays = p.OffboardingRetentionDays, StaleDeviceDays = p.StaleDeviceDays,
            QuotaWarningPercent = p.QuotaWarningPercent, MaxConcurrentRuns = p.PersonalIndexing.MaxConcurrentRuns,
            CpuLimitPercent = p.PersonalIndexing.CpuLimitPercent, DebounceSeconds = p.PersonalIndexing.DebounceSeconds, StorageProvider = p.PersonalIndexing.StorageProvider,
            AutoUpdate = p.AutoUpdate, MinimumAgentVersion = p.MinimumAgentVersion,
        };

        /// <summary>The policy to save; values the form does not show (break-glass content access) are kept from <paramref name="current"/>.</summary>
        public ClientAgentPolicy To(ClientAgentPolicy current) => current with
        {
            Enabled = Enabled, AllowedRoles = Roles.All.Where(AllowedRoles.Contains).ToList(), AllowedGroups = Split(AllowedGroups), AllowedUsers = Split(AllowedUsers),
            QuotaBytesPerUser = QuotaMb * ClientAgentPolicy.MiB, MaxFileBytes = MaxFileMb * ClientAgentPolicy.MiB, MaxFilesPerSource = MaxFilesPerSource,
            MaxSourcesPerUser = MaxSourcesPerUser, MaxDevicesPerUser = MaxDevicesPerUser, ExtraExcludePatterns = Split(ExtraExcludePatterns), SecretScan = SecretScan,
            EnrollmentCodeMinutes = EnrollmentCodeMinutes, InstallerCodeDays = InstallerCodeDays, TokenRotationDays = TokenRotationDays,
            DeviceInactiveDays = DeviceInactiveDays, OffboardingRetentionDays = OffboardingRetentionDays, StaleDeviceDays = StaleDeviceDays,
            QuotaWarningPercent = QuotaWarningPercent,
            PersonalIndexing = new ClientAgentPersonalIndexing
            {
                MaxConcurrentRuns = MaxConcurrentRuns, CpuLimitPercent = CpuLimitPercent, DebounceSeconds = DebounceSeconds, StorageProvider = StorageProvider,
            },
            AutoUpdate = AutoUpdate, MinimumAgentVersion = string.IsNullOrWhiteSpace(MinimumAgentVersion) ? null : MinimumAgentVersion.Trim(),
            GroupQuotaBytes = ParseGroupQuotas(GroupQuotas) ?? current.GroupQuotaBytes,
        };

        /// <summary>The lines "group = MB" (the last '=', a group name may contain one); null when a line is not that.</summary>
        internal static Dictionary<string, long>? ParseGroupQuotas(string? text)
        {
            var quotas = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var line in Split(text))
            {
                var at = line.LastIndexOf('=');
                if (at < 1 || !long.TryParse(line[(at + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var mb) || mb > long.MaxValue / ClientAgentPolicy.MiB
                    || !quotas.TryAdd(line[..at].Trim(), mb * ClientAgentPolicy.MiB))
                    return null;
            }
            return quotas;
        }

        private static string Lines(IReadOnlyList<string> values) => string.Join("\n", values);

        private static List<string> Split(string? text) =>
            (text ?? "").Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static readonly IReadOnlyList<PageTab> Views =
    [
        new("overview", "AgentTabOverview") { Icon = Icons.Overview },
        new("devices", "AgentTabDevices") { Icon = Icons.Server },
        new("areas", "AgentTabAreas") { Icon = Icons.Users },
        new("usage", "AgentTabUsage") { Icon = Icons.Activity },
        new("policy", "AgentTabPolicy") { Icon = Icons.Sliders },
        new("downloads", "AgentTabDownloads") { Icon = Icons.Download },
    ];

    private ClientAgentAdminView? view;
    private PolicyForm? form;
    private string? savedForm;
    private bool showRevoked;
    // The usage report is read (and counted) when its tab is opened, not with the page.
    private bool usageViewed;
    private bool saving;
    private bool dismissing;
    private string? deviceFilter;
    private bool quotaOpen;
    private bool quotaUsePolicy;
    private long quotaMb;
    private long quotaPolicyBytes;
    private bool savingQuota;
    private string? quotaOwner;
    private string quotaOwnerName = "";
    private bool diagnosticsOpen;
    private bool diagnosticsLoading;
    private string diagnosticsName = "";
    private ClientAgentDeviceDiagnostics? deviceDiagnostics;
    private ClientAgentUserDiagnostics? userDiagnostics;

    private IReadOnlyList<ClientAgentProblem> DiagnosticsProblems => userDiagnostics?.Problems ?? deviceDiagnostics?.Problems ?? [];

    private ClientAgentSessionStats? DiagnosticsSessions => userDiagnostics?.Sessions ?? deviceDiagnostics?.Sessions;

    private IReadOnlyList<ClientAgentFolderDiagnostics> DiagnosticsFolders =>
        userDiagnostics is { } user ? user.Devices.SelectMany(d => d.Folders).ToList() : deviceDiagnostics?.Folders ?? [];

    private string? DocsUrl => DocumentationLinks.ForPage(Options.Documentation.BaseUrl, "administration/client-agents", CircuitCulture.UiCulture, Options.Documentation.ResolveVersion());

    private bool IsDirty => form is not null && savedForm is not null && JsonSerializer.Serialize(form) != savedForm;

    private IReadOnlyList<AgentDeviceInfo> FilteredDevices => view is null ? [] : string.IsNullOrWhiteSpace(deviceFilter) ? view.Devices
        : view.Devices.Where(d => OwnerLabel(d).Contains(deviceFilter.Trim(), StringComparison.CurrentCultureIgnoreCase)
                                  || d.Name.Contains(deviceFilter.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();

    private IReadOnlyList<ValidationIssue> Issues => IssuesFor(
        new("AllowedRoles", L["AgentPolicyAllowedRoles"], "agent-policy-roles"),
        new("AllowedGroups", L["AgentPolicyAllowedGroups"], "agent-policy-groups"),
        new("AllowedUsers", L["AgentPolicyAllowedUsers"], "agent-policy-users"),
        new("QuotaBytesPerUser", L["AgentPolicyQuota"], "agent-policy-quota"),
        new("GroupQuotaBytes", L["AgentPolicyGroupQuotas"], "agent-policy-group-quotas"),
        new("MaxFileBytes", L["AgentPolicyMaxFileSize"], "agent-policy-max-file"),
        new("MaxFilesPerSource", L["AgentPolicyMaxFiles"], "agent-policy-max-files"),
        new("MaxSourcesPerUser", L["AgentPolicyMaxFolders"], "agent-policy-max-folders"),
        new("MaxDevicesPerUser", L["AgentPolicyMaxDevices"], "agent-policy-max-devices"),
        new("ExtraExcludePatterns", L["AgentPolicyExclusions"], "agent-policy-exclusions"),
        new("SecretScan", L["AgentPolicySecretScan"], "agent-policy-secret-scan"),
        new("EnrollmentCodeMinutes", L["AgentPolicyCodeMinutes"], "agent-policy-code-minutes"),
        new("InstallerCodeDays", L["AgentPolicyInstallerDays"], "agent-policy-installer-days"),
        new("TokenRotationDays", L["AgentPolicyTokenRotation"], "agent-policy-rotation"),
        new("DeviceInactiveDays", L["AgentPolicyInactiveDays"], "agent-policy-inactive"),
        new("OffboardingRetentionDays", L["AgentPolicyOffboarding"], "agent-policy-offboarding"),
        new("StaleDeviceDays", L["AgentPolicyStaleDays"], "agent-policy-stale-days"),
        new("QuotaWarningPercent", L["AgentPolicyQuotaWarning"], "agent-policy-quota-warning"),
        new("MaxConcurrentRuns", L["AgentPolicyConcurrentRuns"], "agent-policy-runs"),
        new("CpuLimitPercent", L["AgentPolicyCpu"], "agent-policy-cpu"),
        new("DebounceSeconds", L["AgentPolicyDebounce"], "agent-policy-debounce"),
        new("StorageProvider", L["AgentPolicyStorage"], "agent-policy-storage"),
        new("AutoUpdate", L["AgentPolicyAutoUpdate"], "agent-policy-auto-update"),
        new("MinimumAgentVersion", L["AgentPolicyMinimumVersion"], "agent-policy-minimum-version"));

    protected override async Task OnInitializedAsync()
    {
        if (Prerendering) return;
        await LoadAsync(resetForm: true);
    }

    private void TabViewed(string key) => usageViewed |= key == "usage";

    private async Task LoadAsync(bool resetForm)
    {
        var revoked = showRevoked;
        await TryAsync(async () =>
        {
            view = await QueryAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().GetAdminAsync(scope, revoked, ct));
            if (resetForm || form is null) ResetForm(view.Policy);
        });
    }

    private void ResetForm(ClientAgentPolicy policy)
    {
        form = PolicyForm.From(policy);
        savedForm = JsonSerializer.Serialize(form);
    }

    private Task DiscardAsync()
    {
        FieldErrors.Clear();
        if (view is not null) ResetForm(view.Policy);
        return Task.CompletedTask;
    }

    private async Task SaveAsync()
    {
        if (form is null || view is null) return;
        if (PolicyForm.ParseGroupQuotas(form.GroupQuotas) is null)
        {
            FieldErrors.Clear();
            FieldErrors["GroupQuotaBytes"] = [L["AgentPolicyGroupQuotasInvalid"]];
            ValidationFailed();
            return;
        }
        saving = true;
        var policy = form.To(view.Policy);
        ClientAgentPolicy? saved = null;
        var ok = await TryAsync(async () => saved = await QueryAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().SavePolicyAsync(scope, policy, ct)),
            L["AgentPolicySaved"]);
        saving = false;
        if (!ok || saved is null) return;
        await LoadAsync(resetForm: true);
    }

    private void ToggleRole(string role, bool on)
    {
        if (form is null) return;
        if (on && !form.AllowedRoles.Contains(role)) form.AllowedRoles.Add(role);
        else if (!on) form.AllowedRoles.Remove(role);
    }

    private async Task ShowRevokedChangedAsync(bool value)
    {
        showRevoked = value;
        await LoadAsync(resetForm: false);
    }

    private async Task DismissNoticeAsync()
    {
        dismissing = true;
        if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().DismissNoticeAsync(scope, ct))))
            await LoadAsync(resetForm: false);
        dismissing = false;
    }

    private async Task RevokeAsync(AgentDeviceInfo device)
    {
        if (!await Confirm.AskAsync(L["Revoke"], L["AgentAdminRevokeConfirm", device.Name, OwnerLabel(device)], L["Revoke"], L["Cancel"])) return;
        if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().RevokeDeviceAsync(scope, device.Id, ct)),
                L["AgentDeviceRevokedToast", device.Name]))
            await LoadAsync(resetForm: false);
    }

    // ---------------------------------------------------------------------------------------------------------------- personal areas

    private string AreaName(PersonalAreaMetadata area) => area.OwnerName ?? OwnerName(area.OwnerUserId);

    private async Task SuspendAreaAsync(PersonalAreaMetadata area)
    {
        if (!await Confirm.AskAsync(L["AgentAreaSuspend"], L["AgentAreaSuspendConfirm", AreaName(area)], L["AgentAreaSuspend"], L["Cancel"])) return;
        if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().SuspendAreaAsync(scope, area.OwnerUserId, ct)),
                L["AgentAreaSuspendedToast", AreaName(area)]))
            await LoadAsync(resetForm: false);
    }

    private async Task ResumeAreaAsync(PersonalAreaMetadata area)
    {
        if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().ResumeAreaAsync(scope, area.OwnerUserId, ct)),
                L["AgentAreaResumedToast", AreaName(area)]))
            await LoadAsync(resetForm: false);
    }

    private async Task DeleteAreaAsync(PersonalAreaMetadata area)
    {
        if (!await Confirm.AskAsync(L["Delete"], L["AgentAreaDeleteConfirm", AreaName(area), area.ProjectCount], L["Delete"], L["Cancel"])) return;
        if (await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().DeleteAreaAsync(scope, area.OwnerUserId, ct)),
                L["AgentAreaDeletedToast", AreaName(area)]))
            await LoadAsync(resetForm: false);
    }

    private string QuotaSourceText(PersonalAreaMetadata area) => area.QuotaSource switch
    {
        ClientAgentQuotaSources.User => L["AgentAreaQuotaOwn"],
        ClientAgentQuotaSources.Group => L["AgentAreaQuotaFromGroup", area.QuotaGroup ?? ""],
        _ => L["AgentAreaQuotaFromPolicy"],
    };

    private void OpenQuota(PersonalAreaMetadata area)
    {
        FieldErrors.Clear();
        quotaOwner = area.OwnerUserId;
        quotaOwnerName = AreaName(area);
        quotaUsePolicy = area.QuotaOverrideBytes is null;
        quotaMb = (area.QuotaOverrideBytes ?? area.QuotaBytes) / ClientAgentPolicy.MiB;
        quotaPolicyBytes = area.PolicyQuotaBytes;
        quotaOpen = true;
    }

    private async Task SaveQuotaAsync()
    {
        if (quotaOwner is not { } owner) return;
        savingQuota = true;
        long? bytes = quotaUsePolicy ? null : quotaMb * ClientAgentPolicy.MiB;
        var ok = await TryAsync(() => ExecuteAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().SetAreaQuotaAsync(scope, owner, bytes, ct)),
            L["AgentAreaQuotaSaved", quotaOwnerName]);
        savingQuota = false;
        if (!ok) return;
        quotaOpen = false;
        await LoadAsync(resetForm: false);
    }

    // ---------------------------------------------------------------------------------------------------------------- diagnostics

    private async Task OpenDeviceDiagnosticsAsync(AgentDeviceInfo device)
    {
        userDiagnostics = null;
        deviceDiagnostics = null;
        diagnosticsName = device.Name;
        diagnosticsLoading = true;
        diagnosticsOpen = true;
        await TryAsync(async () => deviceDiagnostics = await QueryAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().DeviceDiagnosticsAsync(scope, device.Id, ct)));
        diagnosticsLoading = false;
    }

    private async Task OpenUserDiagnosticsAsync(PersonalAreaMetadata area)
    {
        userDiagnostics = null;
        deviceDiagnostics = null;
        diagnosticsName = AreaName(area);
        diagnosticsLoading = true;
        diagnosticsOpen = true;
        await TryAsync(async () => userDiagnostics = await QueryAdminAsync((sp, scope, ct) => sp.Get<IClientAgentDashboard>().UserDiagnosticsAsync(scope, area.OwnerUserId, ct)));
        diagnosticsLoading = false;
    }

    /// <summary>The text of a problem: its localized description, with the device or the count where it names one.</summary>
    private string ProblemText(ClientAgentProblem problem)
    {
        var text = L["AgentProblem_" + problem.Code.Replace('-', '_'), problem.Count].Value;
        var device = problem.DeviceId is { } id && userDiagnostics?.Devices.FirstOrDefault(d => d.Device.Id == id) is { } match ? match.Device.Name : null;
        return device is null ? text : $"{device}: {text}";
    }

    private static Tone ProblemTone(string severity) => severity switch
    {
        Core.Notifications.NotificationSeverities.Critical => Tone.Error,
        Core.Notifications.NotificationSeverities.Warning => Tone.Warning,
        _ => Tone.Info,
    };

    private static string ProblemIcon(string severity) => severity == Core.Notifications.NotificationSeverities.Info ? Icons.Info : Icons.Warning;

    private string OwnerName(string userId) => view?.OwnerNames.GetValueOrDefault(userId) ?? userId;

    /// <summary>A device's owner as the table shows it: the display name, else the user id.</summary>
    private static string OwnerLabel(AgentDeviceInfo device) => device.OwnerName ?? device.OwnerUserId;

    /// <summary>The owner of a diagnosed personal area: the display name, else the user id.</summary>
    private static string OwnerLabel(ClientAgentUserDiagnostics user) => user.OwnerName ?? user.OwnerUserId;

    private static string N(long value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
