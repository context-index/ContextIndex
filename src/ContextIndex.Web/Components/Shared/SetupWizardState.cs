// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Security;

namespace ContextIndex.Web.Components.Shared;

/// <summary>What the first-run setup page shows (<see cref="SetupWizard"/>): the step, the token state, the browser's draft and the database facts.</summary>
public sealed record SetupWizardState
{
    /// <summary>One of <see cref="SetupSteps.All"/>.</summary>
    public string Step { get; init; } = SetupSteps.Token;

    /// <summary>This browser entered the current token already (<see cref="SetupTokenProof"/>): the later steps are open.</summary>
    public bool TokenProven { get; init; }

    public SetupTokenState? Token { get; init; }

    /// <summary><c>issued</c> or <c>wait</c>: the answer to "Request a new token".</summary>
    public string? TokenRequest { get; init; }

    /// <summary>A known error code of the address (token, token-expired, username, mismatch, validation, models); others show "unexpected error".</summary>
    public string? Error { get; init; }

    /// <summary>The values entered so far (defaults when the browser has no draft).</summary>
    public SetupDraft Draft { get; init; } = new();

    /// <summary>The address names the draft's last post (<c>result=n</c>): its problems and test result are shown.</summary>
    public bool ShowResult { get; init; }

    public bool DatabaseLocked { get; init; }

    /// <summary>Display name of the database in use ("SQLite (local file)").</summary>
    public string ProviderName { get; init; } = "";

    public bool CurrentIsSqlite { get; init; } = true;

    /// <summary>This build includes the PostgreSQL provider.</summary>
    public bool PostgresAvailable { get; init; }

    /// <summary>The PostgreSQL form of the database step (<c>database=postgresql</c>).</summary>
    public bool ShowPostgres { get; init; }

    /// <summary>ContextIndex runs in a container: localhost names the container (the hint of the PostgreSQL form).</summary>
    public bool InContainer { get; init; }

    /// <summary>The documentation page of the first-run setup in the UI language (null without a documentation address).</summary>
    public string? DocsUrl { get; init; }

    /// <summary>What the models step offers (set for that step only).</summary>
    public SetupModelsView? Models { get; init; }

    public int StepIndex => SetupSteps.IndexOf(Step);
}
