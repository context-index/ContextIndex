// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Security;

/// <summary>The caller is authenticated but lacks the permission for the operation.</summary>
public sealed class AccessDeniedException(string message) : Exception(message);

/// <summary>The requested resource does not exist (or is invisible to the caller).</summary>
public sealed class NotFoundException(string message) : Exception(message);
