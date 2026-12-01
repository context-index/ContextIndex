// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>Enter or replace a plugin credential. The value is encrypted at once and never shown, logged or audited.</summary>
public sealed record SetPluginCredentialRequest(string? Value);

/// <summary>Whether a credential is stored (the value is never returned).</summary>
public sealed record PluginCredentialInfo(string PluginId, string Name, bool Set, string? UpdatedBy, DateTimeOffset? UpdatedAt);

/// <summary>
/// The credentials administrators enter for plugins (plugin API 1.6): only names a plugin's manifest declares, encrypted with ASP.NET Core Data
/// Protection (purpose per plugin and name), audited without the value ("not set → set"), never logged and never sent to MCP. A plugin reads
/// a credential through <see cref="IPluginHost.Credentials"/> only while the administrator grants it.
/// </summary>
public sealed class PluginCredentialService(ContextIndexDbContext db, PluginRuntime runtime, IDataProtectionProvider dataProtection, IAuditLog audit)
{
    public const int MaxValueLength = 8 * 1024;

    public async Task<PluginCredentialInfo> SetAsync(AccessScope scope, string pluginId, string name, SetPluginCredentialRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var value = request.Value ?? "";
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxValueLength)
            throw ValidationException.For("value", $"Enter the credential (at most {MaxValueLength} characters).");
        if (value.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
            throw ValidationException.For("value", "The credential contains control characters.");
        EnsureDeclared(pluginId, name);
        var protectedValue = Convert.ToBase64String(PluginCredentialProtection.Protector(dataProtection, pluginId, name).Protect(Encoding.UTF8.GetBytes(value)));
        var row = await db.PluginCredentials.FirstOrDefaultAsync(c => c.PluginId == pluginId && c.Name == name, cancellationToken);
        var replaced = row is not null;
        if (row is null) db.PluginCredentials.Add(row = new PluginCredentialEntry { PluginId = pluginId, Name = name });
        row.ProtectedValue = protectedValue;
        row.UpdatedBy = scope.DisplayName;
        row.UpdatedById = scope.UserId;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        PluginPermissionUsage.Count(runtime.Services, "plugin-credential.set");
        await PluginAccess.AuditAsync(audit, scope, "plugin.credential.set", $"{pluginId} {PluginPermissionRules.CredentialId(name)}", true,
            (replaced ? "set → replaced" : "not set → set") + " (the value is encrypted and never recorded)", cancellationToken);
        return new PluginCredentialInfo(pluginId, name, true, row.UpdatedBy, row.UpdatedAt);
    }

    public async Task RemoveAsync(AccessScope scope, string pluginId, string name, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var row = await db.PluginCredentials.FirstOrDefaultAsync(c => c.PluginId == pluginId && c.Name == name, cancellationToken)
                  ?? throw new NotFoundException($"No credential '{name}' is stored for the plugin '{pluginId}'.");
        db.PluginCredentials.Remove(row);
        await db.SaveChangesAsync(cancellationToken);
        PluginPermissionUsage.Count(runtime.Services, "plugin-credential.removed");
        await PluginAccess.AuditAsync(audit, scope, "plugin.credential.removed", $"{pluginId} {PluginPermissionRules.CredentialId(name)}", true,
            "set → not set", cancellationToken);
    }

    private void EnsureDeclared(string pluginId, string name)
    {
        var declarations = PluginAdministrationService.Declarations(runtime.Scan(), pluginId);
        if (declarations?.Credentials.Any(c => c.Name == name) != true)
            throw new NotFoundException($"No installed version of the plugin '{pluginId}' declares the credential '{name}'.");
    }
}
