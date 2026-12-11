// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;

namespace ContextIndex.Infrastructure.Setup;

/// <summary>
/// The first-run setup token in the data directory (<c>setup-token.json</c>): the SHA-256 hash of the token (100 random bits, so a fast
/// hash is enough) with its issue and expiry time, never the token. The web host and the command-line tool share the file, so a token
/// issued by <c>contextindex setup-token --new</c> is accepted by a running server. The file is readable only by its owner (mode 0600
/// outside Windows; on Windows an ACL for the owner, SYSTEM, Administrators and the accounts the data directory grants access to
/// explicitly, such as the service account).
/// </summary>
public sealed class SetupTokenFile(string dataDirectory, TimeSpan lifetime, TimeProvider? time = null) : ISetupTokenStore
{
    public const string FileName = "setup-token.json";
    private const int TokenLength = 20;

    /// <summary>Tokens this process issued, by file and hash: an in-process restart (first-run database choice) shows the same token again.</summary>
    private static readonly ConcurrentDictionary<string, IssuedSetupToken> IssuedInProcess = new(StringComparer.Ordinal);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly object gate = new();

    public SetupTokenFile(DataPaths paths, ContextIndexOptions options, TimeProvider? time = null)
        : this(paths.DataDirectory, options.Setup.EffectiveTokenLifetime, time)
    {
    }

    public string FilePath => Path.Combine(dataDirectory, FileName);

    public TimeSpan Lifetime => lifetime;

    public IssuedSetupToken Issue()
    {
        lock (gate)
        {
            Span<char> chars = stackalloc char[TokenLength];
            for (var i = 0; i < TokenLength; i++) chars[i] = char.ToUpperInvariant(RecoveryCodeFormat.Alphabet[RandomNumberGenerator.GetInt32(RecoveryCodeFormat.Alphabet.Length)]);
            var raw = new string(chars);
            var value = string.Join('-', Enumerable.Range(0, TokenLength / 5).Select(i => raw.Substring(i * 5, 5)));
            var now = clock.GetUtcNow();
            var token = new IssuedSetupToken(value, now, now + lifetime);
            var record = new Record(Convert.ToHexStringLower(Hash(value)!), now, token.ExpiresAt);
            Write(record);
            IssuedInProcess[FilePath] = token;
            return token;
        }
    }

    /// <summary>The token this process issued for the current file, while it is valid (null otherwise: a new one has to be issued to show it).</summary>
    public IssuedSetupToken? ReusableFromThisProcess()
    {
        if (!IssuedInProcess.TryGetValue(FilePath, out var token)) return null;
        var record = Read();
        if (record is null || record.ExpiresAt <= clock.GetUtcNow() || !string.Equals(record.Hash, Convert.ToHexStringLower(Hash(token.Value)!), StringComparison.Ordinal))
            return null;
        return token;
    }

    public SetupTokenState GetState()
    {
        var record = Read();
        return record is null
            ? new SetupTokenState(false, null, null, false)
            : new SetupTokenState(true, record.IssuedAt, record.ExpiresAt, record.ExpiresAt <= clock.GetUtcNow());
    }

    public SetupTokenCheck Verify(string? candidate)
    {
        var record = Read();
        // The comparison runs in every case (against zeros without a stored token), so the time does not tell the cases apart.
        var expected = record is not null ? Convert.FromHexString(record.Hash) : new byte[32];
        var hash = Hash(candidate);
        var equal = CryptographicOperations.FixedTimeEquals(expected, hash ?? new byte[32]) && hash is not null;
        if (record is null) return SetupTokenCheck.Missing;
        if (!equal) return SetupTokenCheck.Invalid;
        return record.ExpiresAt <= clock.GetUtcNow() ? SetupTokenCheck.Expired : SetupTokenCheck.Valid;
    }

    public void Revoke()
    {
        lock (gate)
        {
            IssuedInProcess.TryRemove(FilePath, out _);
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
    }

    /// <summary>SHA-256 of the normalized token (upper case, without spaces and dashes), or null for input that cannot be a token.</summary>
    internal static byte[]? Hash(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length > 128) return null;
        var normalized = new string(candidate.Where(c => !char.IsWhiteSpace(c) && c != '-').Select(char.ToUpperInvariant).ToArray());
        return normalized.Length == TokenLength ? SHA256.HashData(Encoding.UTF8.GetBytes(normalized)) : null;
    }

    private sealed record Record(string Hash, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private Record? Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var record = JsonSerializer.Deserialize<Record>(File.ReadAllText(FilePath), Json);
            return record is { Hash.Length: 64 } ? record : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable (e.g. written by another account): no valid token; a new one can be issued.
            return null;
        }
    }

    private void Write(Record record)
    {
        Directory.CreateDirectory(dataDirectory);
        var temporary = Path.Combine(dataDirectory, $".{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = CreateOwnerOnly(temporary))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(JsonSerializer.Serialize(record, Json));
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private FileStream CreateOwnerOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            FileSecurity? security = null;
            try
            {
                security = OwnerOnlySecurity();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException or IdentityNotMappedException)
            {
                // The data directory's own access rules apply.
            }
            return security is null
                ? new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                : new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write | FileSystemRights.Read, FileShare.None, 4096, FileOptions.None, security);
        }
        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
    }

    /// <summary>
    /// Owner-only access without inheritance: the current user, SYSTEM and Administrators, plus the accounts the data directory grants
    /// access to explicitly (the service account of <c>contextindex service install</c>), so the server can read a token the CLI issued.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private FileSecurity OwnerOnlySecurity()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var accounts = new List<IdentityReference>
        {
            WindowsIdentity.GetCurrent().User!,
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
        };
        try
        {
            var directory = new DirectoryInfo(dataDirectory).GetAccessControl();
            foreach (FileSystemAccessRule rule in directory.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & FileSystemRights.ReadData) != 0) accounts.Add(rule.IdentityReference);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException)
        {
            // Only the owner, SYSTEM and Administrators.
        }
        foreach (var account in accounts.Distinct())
            security.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
