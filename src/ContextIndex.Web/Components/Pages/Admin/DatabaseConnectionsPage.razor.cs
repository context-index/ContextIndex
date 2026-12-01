// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class DatabaseConnectionsPage
{
    private string? savedProvider;
    private (string? Host, int Port, string? Username, string? RuntimeUsername, string SslMode, string CertificateValidation, string? RootCertificate, int ConnectTimeout, string? MaintenanceDatabase)? originalConnector;

    private (string? Host, int Port, string? Username, string? RuntimeUsername, string SslMode, string CertificateValidation, string? RootCertificate, int ConnectTimeout, string? MaintenanceDatabase) ConnectorValues =>
        (this.host, this.port, this.username, this.runtimeUsername, this.sslMode, this.certificateValidation, this.rootCertificate, this.connectTimeout, this.maintenanceDatabase);

    private bool ConnectorChanged => this.originalConnector.HasValue &&
        (this.ConnectorValues != this.originalConnector.Value || !string.IsNullOrEmpty(this.password) || !string.IsNullOrEmpty(this.runtimePassword));

    private void DiscardConnector()
    {
        if (this.originalConnector is not { } original) return;
        (this.host, this.port, this.username, this.runtimeUsername, this.sslMode, this.certificateValidation, this.rootCertificate, this.connectTimeout, this.maintenanceDatabase) = original;
        this.password = this.runtimePassword = null;
        this.report = this.profile?.LastTest;
        this.FieldErrors.Clear();
    }

    private void DiscardDefaults() => this.defaultProvider = this.savedProvider!;
}
