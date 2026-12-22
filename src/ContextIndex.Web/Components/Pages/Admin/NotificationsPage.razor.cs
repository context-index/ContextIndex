// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Web.Components.UI;
using ContextIndex.Modules.Notifications;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class NotificationsPage
{
    private string? savedMatrix;
    private string MatrixDraft => System.Text.Json.JsonSerializer.Serialize(new { this.rows, this.channels });
    private bool MatrixDirty => this.view is not null && this.MatrixDraft != this.savedMatrix;
    private bool ChannelsDirty => this.view is not null && (this.removeSmtpPassword || this.removeTelegramToken ||
        !string.IsNullOrEmpty(this.smtpPassword) || !string.IsNullOrEmpty(this.telegramToken) ||
        this.channelBaseline != System.Text.Json.JsonSerializer.Serialize(this.form));
    private string? channelBaseline;

    private void DiscardChannels()
    {
        this.FieldErrors.Clear();
        this.BindChannels(this.view!);
    }

    private void DiscardMatrix() => this.BindMatrix(this.view!);

    internal static readonly PageTab[] Views =
    [
        new("channels", "NtfTabChannels") { Icon = Icons.Send },
        new("types", "NtfTabRules") { Icon = Icons.Sliders },
        new("log", "NtfTabHistory") { Icon = Icons.History },
        new("templates", "NtfTabTemplates"),
    ];

    private string channelQuery = "";
    private string deliveryQuery = "";
    private string templateQuery = "";
    private string ruleQuery = "";

    private IReadOnlyList<NotificationTypeView> MatchingTypes(string query)
    {
        if (this.view is null) return [];
        var search = query.Trim();
        return this.view.Types.Where(type =>
            type.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
            || NameText.Or(type.Name, NotificationUi.TypeName(this.L, type.Id)).Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || NameText.Or(type.PluginName, NameText.Or(type.PluginId, this.L["AccelerationSource_built-in"].Value)).Contains(search, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }
}
