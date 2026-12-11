// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.Agent.Security;

/// <summary>Keeps the device token (<c>cid_…</c>) of this OS user. The token never appears in a log, an output or a configuration file.</summary>
public interface IDeviceTokenStore
{
    /// <summary>How the token is protected (<c>dpapi</c>, <c>file-0600</c>), for <c>status</c>.</summary>
    string Protection { get; }

    /// <summary>The stored token, or null when none is stored.</summary>
    string? Read();

    void Write(string token);

    /// <summary>Removes the token; no error when none is stored.</summary>
    void Delete();
}

/// <summary>The token store of the operating system: DPAPI (CurrentUser) on Windows, a file readable only by the owner (0600) elsewhere.</summary>
public static class DeviceTokenStore
{
    public static IDeviceTokenStore ForCurrentUser(AgentPaths paths) =>
        OperatingSystem.IsWindows() ? new DpapiTokenStore(paths.TokenFile) : new FileTokenStore(paths.TokenFile);

    internal static void CheckToken(string token)
    {
        if (!ClientAgentProtocol.LooksLikeDeviceToken(token) || token.Any(char.IsWhiteSpace))
            throw new AgentException("The server returned a device token of an unexpected format.");
    }

    internal static void WriteAtomically(string path, byte[] content, UnixFileMode? mode)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        AgentPaths.CreatePrivateDirectory(directory);
        var temp = path + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (mode is { } unixMode && !OperatingSystem.IsWindows()) options.UnixCreateMode = unixMode;
        using (var stream = new FileStream(temp, options))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }
        if (mode is { } m && !OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, m);
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>Linux and macOS (phase 1): the token in a file with mode 0600 in the 0700 state directory. Keychain and libsecret follow later.</summary>
public sealed class FileTokenStore(string path) : IDeviceTokenStore
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public string Protection => "file-0600";

    public string? Read()
    {
        if (!File.Exists(path)) return null;
        if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & ~OwnerOnly) != 0)
            throw new AgentException($"The device token file {path} is readable by other users; remove it and enroll again (or chmod 600 it).");
        var token = File.ReadAllText(path, Encoding.UTF8).Trim();
        return token.Length == 0 ? null : token;
    }

    public void Write(string token)
    {
        DeviceTokenStore.CheckToken(token);
        DeviceTokenStore.WriteAtomically(path, Encoding.UTF8.GetBytes(token), OwnerOnly);
    }

    public void Delete()
    {
        if (File.Exists(path)) File.Delete(path);
    }
}

/// <summary>Windows: the token encrypted with DPAPI for the current user (CryptProtectData, no UI), so only this OS user on this computer can read it.</summary>
[SupportedOSPlatform("windows")]
public sealed partial class DpapiTokenStore(string path) : IDeviceTokenStore
{
    // Binds the ciphertext to this purpose: another program's DPAPI blob of the same user cannot be passed off as the token.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ContextIndex Agent device token v1");
    private const int UiForbidden = 0x1;

    public string Protection => "dpapi";

    public string? Read()
    {
        if (!File.Exists(path)) return null;
        var protectedBytes = File.ReadAllBytes(path);
        if (protectedBytes.Length == 0) return null;
        try
        {
            return Encoding.UTF8.GetString(Unprotect(protectedBytes));
        }
        catch (InvalidOperationException ex)
        {
            throw new AgentException($"The device token cannot be decrypted ({ex.Message}); it belongs to another user or computer. Enroll again.", AgentExitCodes.Failed, ex);
        }
    }

    public void Write(string token)
    {
        DeviceTokenStore.CheckToken(token);
        DeviceTokenStore.WriteAtomically(path, Protect(Encoding.UTF8.GetBytes(token)), null);
    }

    public void Delete()
    {
        if (File.Exists(path)) File.Delete(path);
    }

    internal static byte[] Protect(byte[] data) => Protect(data, Entropy);

    internal static byte[] Unprotect(byte[] data) => Unprotect(data, Entropy);

    /// <summary>Encrypts for the current user; <paramref name="purpose"/> binds the ciphertext to one use (the entropy).</summary>
    internal static unsafe byte[] Protect(byte[] data, byte[] purpose)
    {
        fixed (byte* input = data)
        fixed (byte* entropy = purpose)
        {
            var inBlob = new DataBlob { Size = data.Length, Data = (nint)input };
            var entropyBlob = new DataBlob { Size = purpose.Length, Data = (nint)entropy };
            if (!CryptProtectData(ref inBlob, null, ref entropyBlob, 0, 0, UiForbidden, out var outBlob))
                throw new InvalidOperationException($"CryptProtectData failed (error {Marshal.GetLastPInvokeError()}).");
            return Take(outBlob);
        }
    }

    internal static unsafe byte[] Unprotect(byte[] data, byte[] purpose)
    {
        fixed (byte* input = data)
        fixed (byte* entropy = purpose)
        {
            var inBlob = new DataBlob { Size = data.Length, Data = (nint)input };
            var entropyBlob = new DataBlob { Size = purpose.Length, Data = (nint)entropy };
            if (!CryptUnprotectData(ref inBlob, 0, ref entropyBlob, 0, 0, UiForbidden, out var outBlob))
                throw new InvalidOperationException($"CryptUnprotectData failed (error {Marshal.GetLastPInvokeError()}).");
            return Take(outBlob);
        }
    }

    private static byte[] Take(DataBlob blob)
    {
        try
        {
            var result = new byte[blob.Size];
            Marshal.Copy(blob.Data, result, 0, blob.Size);
            return result;
        }
        finally
        {
            LocalFree(blob.Data);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public nint Data;
    }

    [LibraryImport("crypt32.dll", EntryPoint = "CryptProtectData", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(ref DataBlob dataIn, string? description, ref DataBlob entropy, nint reserved, nint prompt, int flags, out DataBlob dataOut);

    [LibraryImport("crypt32.dll", EntryPoint = "CryptUnprotectData", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(ref DataBlob dataIn, nint description, ref DataBlob entropy, nint reserved, nint prompt, int flags, out DataBlob dataOut);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
