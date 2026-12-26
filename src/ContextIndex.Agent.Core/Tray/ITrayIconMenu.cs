// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Agent.Tray;

/// <summary>One line of a tray menu: an empty text is a separator, a line that is not enabled is a status line.</summary>
public sealed record TrayLine(string Text, bool Enabled);

/// <summary>What a tray icon shows and does; the same for the client agent and the host's own tray (<c>contextindex tray</c>).</summary>
public interface ITrayIconMenu
{
    /// <summary>The tooltip of the icon; a change is shown within a second.</summary>
    string Title { get; }

    bool RightToLeft { get; }

    /// <summary>True ends the icon.</summary>
    bool Hidden { get; }

    /// <summary>The lines of the menu, read at each opening.</summary>
    IReadOnlyList<TrayLine> Lines();

    /// <summary>The user chose the line at <paramref name="index"/> of the last <see cref="Lines"/>.</summary>
    void Choose(int index);
}

/// <summary>The desktop cannot show a tray icon (no tray, no display, a missing library).</summary>
public sealed class TrayUnavailableException(string message) : Exception(message);
