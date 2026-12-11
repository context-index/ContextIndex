// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ContextIndex.Agent.Security;

/// <summary>An enrollment the installer could not finish because the server was unreachable: <c>run</c> completes it later.</summary>
public sealed record PendingEnrollment(string Server, string Code, string? DeviceName, DateTimeOffset CreatedAt);

[JsonSerializable(typeof(PendingEnrollment))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class PendingEnrollmentJsonContext : JsonSerializerContext;

/// <summary>
/// Keeps a pending installer enrollment of this OS user (<c>enroll --installer</c> while the server is unreachable). The one-time code is
/// protected like the device token (DPAPI for the current user on Windows, a 0600 file elsewhere) and deleted once the enrollment succeeded
/// or the server refused the code. An installer code is valid for days (7 by default), so a computer that is set up offline enrolls when
/// it first reaches the server.
/// </summary>
public sealed class PendingEnrollmentStore(string path)
{
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("ContextIndex Agent pending enrollment v1");

    public static PendingEnrollmentStore ForCurrentUser(AgentPaths paths) => new(paths.PendingEnrollmentFile);

    public bool Exists => File.Exists(path);

    public PendingEnrollment? Read()
    {
        if (!File.Exists(path)) return null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (OperatingSystem.IsWindows()) bytes = DpapiTokenStore.Unprotect(bytes, Purpose);
            return JsonSerializer.Deserialize(bytes, PendingEnrollmentJsonContext.Default.PendingEnrollment);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or IOException)
        {
            return null;
        }
    }

    public void Write(PendingEnrollment enrollment)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(enrollment, PendingEnrollmentJsonContext.Default.PendingEnrollment);
        if (OperatingSystem.IsWindows()) bytes = DpapiTokenStore.Protect(bytes, Purpose);
        DeviceTokenStore.WriteAtomically(path, bytes, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    public void Delete()
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
