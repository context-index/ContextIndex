// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Localized texts of <see cref="SourcePathViolation"/>. The English resources are identical to
/// <see cref="SourcePathViolation.Message"/> (the text of the API and of validation errors); German is a translation.
/// Resource keys are <c>SourcePath{Reason}</c> with the placeholders {0} path, {1} resolved path (or remote host),
/// {2} allowed roots (or hosts), {3} denied path and {4} the environment variable that allows the location.
/// </summary>
public static class SourcePolicyText
{
    public const string KeyPrefix = "SourcePath";

    public static string Describe(IStringLocalizer localizer, SourcePathViolation violation)
    {
        var roots = violation.AllowedRoots.Count == 0 ? localizer["SourceRootsNone"].Value : violation.RootList;
        var text = localizer[KeyPrefix + violation.Reason, violation.Path, violation.ResolvedPath ?? "", roots, violation.DeniedPath ?? "",
            violation.SuggestedEnvironmentVariable ?? ""];
        return text.ResourceNotFound ? violation.Message : text.Value;
    }
}
