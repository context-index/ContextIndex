// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Security;

/// <summary>
/// Decides whether an exception message may be shown to a caller. Messages of exceptions thrown by ContextIndex code
/// (validation, not found, access denied, invalid arguments) are written for users; messages of framework or library
/// exceptions can contain SQL, file paths or internals and are replaced by a generic message (and logged).
/// </summary>
public static class SafeErrors
{
    public const string GenericMessage = "The request could not be completed. The error has been logged.";

    public static bool IsUserFacing(Exception exception) => exception switch
    {
        NotFoundException or AccessDeniedException => true,
        ArgumentException or InvalidOperationException or FormatException or IOException => IsThrownByContextIndex(exception),
        _ => false,
    };

    /// <summary>The exception's message when it is user-facing, otherwise <see cref="GenericMessage"/>.</summary>
    public static string MessageFor(Exception exception) => IsUserFacing(exception) ? exception.Message : GenericMessage;

    private static bool IsThrownByContextIndex(Exception exception)
    {
        if (exception.GetType().Assembly.GetName().Name?.StartsWith("ContextIndex.", StringComparison.Ordinal) == true) return true;
        var name = exception.TargetSite?.DeclaringType?.Assembly.GetName().Name;
        return name is not null && name.StartsWith("ContextIndex.", StringComparison.Ordinal) && !name.StartsWith("ContextIndex.Samples.", StringComparison.Ordinal);
    }
}
