// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// The classes of the free-licence declaration (owner decisions 2026-12-12): who uses ContextIndex - a private person (for private purposes or
/// for a project: work, a client or a business) or a company or other organisation. Recorded with the free licences only; it changes nothing.
/// </summary>
public static class CloudFreeLicenseUses
{
    public const string PersonPrivate = "person-private";
    public const string PersonProject = "person-project";
    public const string Organisation = "organisation";

    public static IReadOnlyList<string> All { get; } = [PersonPrivate, PersonProject, Organisation];

    public static bool IsValid(string? use) => use is PersonPrivate or PersonProject or Organisation;

    /// <summary>The class of the two questions: <c>person</c> or <c>organisation</c>, and for a person <c>private</c> or <c>project</c>.</summary>
    public static string? Of(string? who, string? purpose) => who switch
    {
        "organisation" => Organisation,
        "person" => purpose switch { "private" => PersonPrivate, "project" => PersonProject, _ => null },
        _ => null,
    };
}

/// <summary>The stored free-licence declaration of this installation (<see cref="CloudConnectionState.FreeLicenseDeclaration"/>).</summary>
public sealed record CloudFreeLicenseDeclarationState
{
    /// <summary><see cref="CloudFreeLicenseUses"/>.</summary>
    public string Use { get; init; } = "";
    /// <summary>The version of the ContextIndex Cloud's licence terms shown when the statement was made; null when none were published.</summary>
    public string? TermsVersion { get; init; }
    public DateTimeOffset DeclaredAt { get; init; }
    public string DeclaredBy { get; init; } = "";

    /// <summary>The statement as sent (use and terms version), to see whether a licence was requested with the current one.</summary>
    internal string Key => $"{Use}|{TermsVersion}";
}

/// <summary>The free-licence declaration of this installation as shown to administrators.</summary>
/// <param name="Enabled">The release switch of the ContextIndex Cloud is on (off: nothing is asked or sent).</param>
/// <param name="Use"><see cref="CloudFreeLicenseUses"/>; null while it was not made.</param>
/// <param name="TermsVersion">The licence-terms version the statement was made for.</param>
/// <param name="CurrentTermsVersion">The licence terms the ContextIndex Cloud has published now (null when unknown).</param>
/// <param name="Required">The statement must be made (again) before the next free licence is requested in the user interface: none was made,
/// or the licence terms changed since.</param>
/// <param name="Licenses">The free licences of this installation (free-plugin and Personal) that are still kept (not those of a plugin that became paid).</param>
/// <param name="LicensesSent">How many of <paramref name="Licenses"/> were last requested with the current statement.</param>
public sealed record CloudFreeLicenseDeclaration(bool Enabled, string? Use, string? TermsVersion, DateTimeOffset? DeclaredAt, string? DeclaredBy, string? CurrentTermsVersion,
    bool Required, int Licenses, int LicensesSent)
{
    public static readonly CloudFreeLicenseDeclaration Off = new(false, null, null, null, null, null, false, 0, 0);
}

/// <summary>Body that makes or changes the free-licence declaration.</summary>
/// <param name="Use"><c>person-private</c>, <c>person-project</c> or <c>organisation</c>.</param>
/// <param name="TermsVersion">The version of the licence terms that were shown (optional: the current version).</param>
public sealed record CloudFreeLicenseDeclarationRequest(string? Use, string? TermsVersion = null);

/// <summary>The declaration member of a free licence answer (contract §8b): what the cloud recorded and whether it is for the current terms.</summary>
public sealed record CloudDeclarationAnswer
{
    public string? Use { get; init; }
    public string? TermsVersion { get; init; }
    public DateTimeOffset? DeclaredAt { get; init; }
    public bool Current { get; init; }
    public string? CurrentTermsVersion { get; init; }
}
