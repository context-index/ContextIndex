// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>Retries transient I/O failures (locked files, network shares) with exponential back-off.</summary>
public static class RetryPolicy
{
    public static async Task<(T? Value, Exception? Error, int Attempts)> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action, int maxAttempts, CancellationToken cancellationToken)
    {
        maxAttempts = Math.Clamp(maxAttempts, 1, 10);
        Exception? last = null;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                return (await action(cancellationToken), null, attempt);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (IsTransient(ex))
            {
                last = ex;
                if (attempt == maxAttempts) break;
                await Task.Delay(TimeSpan.FromMilliseconds(200 * Math.Pow(3, attempt - 1)), cancellationToken);
            }
            catch (Exception ex)
            {
                return (default, ex, attempt);
            }
        }
        return (default, last, maxAttempts);
    }

    public static bool IsTransient(Exception ex) => ex is IOException and not FileNotFoundException and not DirectoryNotFoundException
        or TimeoutException or UnauthorizedAccessException;
}
