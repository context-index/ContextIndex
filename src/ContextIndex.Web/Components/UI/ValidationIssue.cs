// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// A problem listed by <see cref="ErrorSummary"/>: the message, the label of the field it belongs to and the id of the
/// element that receives the focus (a control, or a container whose first invalid control is focused). Null target: the
/// problem is listed without a link (it is not tied to one field).
/// </summary>
public sealed record ValidationIssue(string Message, string? Label = null, string? TargetId = null, string? Group = null);

/// <summary>Maps a validation key reported by a service to the field that shows it (label and element id).</summary>
public sealed record ValidationField(string Key, string Label, string TargetId, string? Group = null);
