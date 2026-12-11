// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text.Json;

namespace ContextIndex.Infrastructure.Embeddings;

internal static class EmbeddingCalibrationCache
{
    internal static string Key(params string?[] identity) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity)));

    internal static EmbeddingCalibration? Read(string? path)
    {
        if (path is null) return null;
        try
        {
            var result = JsonSerializer.Deserialize<EmbeddingCalibration>(File.ReadAllBytes(path));
            return result is { Device.Length: > 0, Complete: true, CpuTextsPerSecond: > 0, GpuTextsPerSecond: > 0 }
                ? result with { Cached = true } : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal static void Write(string? path, EmbeddingCalibration result)
    {
        if (path is null || !result.Complete) return;
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(result));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read-only and shared model volumes can still use the in-memory decision for this load.
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
