// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// SVG path data of the icon set (24×24 view box, drawn as 1.8 px strokes by <see cref="Icon"/>). The navigation and
/// status glyphs follow the design mockup; the rest use the same construction (simple geometric strokes).
/// </summary>
public static class Icons
{
    // GitHub mark, drawn on the same stroke grid as the navigation icons.
    public const string GitHub = "M8.5 21v-2.4c-2.8.6-3.7-.8-4.4-2.2-.3-.6-.8-1-1.4-1.3M15.5 21v-3.1c0-1-.3-1.7-.9-2.2 3.1-.3 5.8-1.6 5.8-6 0-1.3-.4-2.5-1.3-3.4.3-.9.3-2.1-.2-3.3-1.4 0-2.8.8-3.7 1.4a12 12 0 0 0-6.4 0C7.9 3.8 6.5 3 5.1 3c-.5 1.2-.5 2.4-.2 3.3-.9.9-1.3 2.1-1.3 3.4 0 4.4 2.7 5.7 5.8 6-.6.5-.9 1.2-.9 2.2v.7";

    // Navigation
    public const string Overview = "M4 4h6v8H4zM14 4h6v5h-6zM14 13h6v7h-6zM4 16h6v4H4z";
    public const string Folder = "M3 7.5A2.5 2.5 0 0 1 5.5 5H9l2 2h7.5A2.5 2.5 0 0 1 21 9.5v7a2.5 2.5 0 0 1-2.5 2.5h-13A2.5 2.5 0 0 1 3 16.5z";
    public const string Search = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4";
    public const string Explorer = "M6 4a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM18 4a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM12 16a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM7 7.8l4 8.4M17 7.8l-4 8.4M8 6h8";
    public const string Impact = "M13 3L5 13h6l-1 8 8-10h-6z";
    public const string Refresh = "M20 12a8 8 0 1 1-2.3-5.7M20 4v4h-4";
    public const string Chip = "M8 8h8v8H8zM10 4v4M14 4v4M10 16v4M14 16v4M4 10h4M4 14h4M16 10h4M16 14h4";
    public const string Plug = "M9 3v5M15 3v5M6 8h12v4a6 6 0 0 1-12 0zM12 18v3";
    public const string Link = "M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1";
    public const string Code = "M8 7l-5 5 5 5M16 7l5 5-5 5M13.5 5l-3 14";
    public const string Brackets = "M8 7l-5 5 5 5M16 7l5 5-5 5";
    public const string Chart = "M4 20V11M10 20V5M16 20v-6M3 20h18";
    public const string Users = "M15 19v-1a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v1M9 11a3.5 3.5 0 1 0 0-7a3.5 3.5 0 1 0 0 7zM21 19v-1a4 4 0 0 0-3-3.8M15.5 4.2a3.5 3.5 0 0 1 0 6.6";
    public const string User = "M19 20v-1a5 5 0 0 0-5-5h-4a5 5 0 0 0-5 5v1M12 11a3.5 3.5 0 1 0 0-7a3.5 3.5 0 1 0 0 7z";
    public const string Shield = "M12 3l7 3v5.5c0 4.5-3 7.8-7 9.5-4-1.7-7-5-7-9.5V6z";
    public const string ShieldCheck = "M12 3l7 3v5.5c0 4.5-3 7.8-7 9.5-4-1.7-7-5-7-9.5V6zM9 12l2 2 4-4";
    public const string Sliders = "M4 7h9M17 7h3M4 17h3M11 17h9M15 5v4M9 15v4";
    public const string Database = "M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3";
    public const string Pulse = "M3 12h4l3-7 4 14 3-7h4";
    public const string Key = "M14 10a4 4 0 1 0-1.2 2.8L20 20M17 17l2-2M15 15l1.5-1.5";
    public const string Book = "M5 4.5A1.5 1.5 0 0 1 6.5 3H19v15H6.5A1.5 1.5 0 0 0 5 19.5zM5 19.5A1.5 1.5 0 0 0 6.5 21H19M9 7h6";
    public const string Help = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM9.6 9.5a2.5 2.5 0 0 1 4.8 1c0 1.7-2.4 2-2.4 3.5M12 17v.5";
    public const string Tree = "M5 4h5v4H5zM14 10h5v4h-5zM14 17h5v4h-5zM7.5 8v11H14M7.5 12H14";
    public const string Table = "M4 5h16v14H4zM4 10h16M4 15h16M10 5v14";

    // Status
    public const string Check = "M5 12l5 5 9-10";
    public const string Warning = "M12 8v5M12 16.5v.5M10.3 3.9L2.5 17.5A2 2 0 0 0 4.2 20.5h15.6a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z";
    public const string Clock = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM12 8v4l3 2";
    public const string ErrorCircle = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM9.5 9.5l5 5M14.5 9.5l-5 5";
    public const string Info = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM12 11v5M12 8v.5";
    public const string Ban = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM6.3 6.3l11.4 11.4";
    public const string Exclamation = "M12 7v6M12 16.5v.5";
    public const string Lightbulb = "M9 18h6M10 21h4M12 3a6 6 0 0 0-3.6 10.8c.7.5 1.1 1.3 1.1 2.2h5c0-.9.4-1.7 1.1-2.2A6 6 0 0 0 12 3z";
    public const string Sparkle = "M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z";
    public const string Dot = "M12 10a2 2 0 1 0 0 4a2 2 0 1 0 0-4z";

    // Objects
    public const string File = "M6 3h8l4 4v14H6zM14 3v4h4";
    public const string FileText = "M6 3h8l4 4v14H6zM14 3v4h4M9 13h6M9 17h4";
    /// <summary>A picture (image attachments).</summary>
    public const string Image = "M4 5h16v14H4zM4 16l5-5 4 4 2-2 5 5M15.5 8.5a1 1 0 1 0 0 2a1 1 0 1 0 0-2z";
    /// <summary>A presentation board (PowerPoint attachments).</summary>
    public const string Presentation = "M3 4h18M5 4v11h14V4M12 15v3M8 21l4-3 4 3";
    public const string Lines = "M4 6h16M4 12h16M4 18h10";
    public const string Cube = "M12 3l8 4.5v9L12 21l-8-4.5v-9zM12 12l8-4.5M12 12v9M12 12L4 7.5";
    public const string Relation = "M6 4a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM18 16a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM7.5 7.5l9 9";
    public const string Branch = "M6 3v12M18 9a3 3 0 1 0 0-6a3 3 0 1 0 0 6zM6 21a3 3 0 1 0 0-6a3 3 0 1 0 0 6zM18 9a9 9 0 0 1-9 9";
    public const string Commit = "M12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6zM3 12h6M15 12h6";
    public const string Server = "M4 4h16v6H4zM4 14h16v6H4zM8 7h.01M8 17h.01";
    public const string Terminal = "M4 5h16v14H4zM8 10l2.5 2L8 14M13 14h3";
    /// <summary>A fingerprint (passkeys).</summary>
    public const string Fingerprint = "M7.5 4.8A8 8 0 0 1 20 11.5M4 9.5a8 8 0 0 1 1.6-2.7M4 13.5v-1.5M8 18.5A10 10 0 0 0 8 12a4 4 0 0 1 8 0v1M12 12v2a8 8 0 0 1-1.5 6M16 16.5a14 14 0 0 1-1 3.5M19.8 15a15 15 0 0 1-.3 2";
    /// <summary>A mobile phone (SMS codes).</summary>
    public const string Phone = "M8 3h8a1.5 1.5 0 0 1 1.5 1.5v15A1.5 1.5 0 0 1 16 21H8a1.5 1.5 0 0 1-1.5-1.5v-15A1.5 1.5 0 0 1 8 3zM11 18h2";
    public const string Lock = "M7 11V8a5 5 0 0 1 10 0v3M5 11h14v10H5z";
    /// <summary>An open padlock (unlock an account).</summary>
    public const string Unlock = "M7 11V8a5 5 0 0 1 9.6-2M5 11h14v10H5z";
    public const string Globe = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM3 12h18M12 3c2.5 2.5 3.5 5.5 3.5 9s-1 6.5-3.5 9c-2.5-2.5-3.5-5.5-3.5-9s1-6.5 3.5-9z";
    public const string Eye = "M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6z";
    public const string History = "M4 12a8 8 0 1 0 2.3-5.7M4 4v4h4M12 8v4l3 2";
    public const string Layers = "M12 3l9 5-9 5-9-5zM3 13l9 5 9-5";
    public const string Graph = "M5 5a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM19 5a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM12 15a2 2 0 1 0 0 4a2 2 0 1 0 0-4zM6.5 8.5l4.5 6.5M17.5 8.5l-4.5 6.5M7 7h10";
    public const string ListIcon = "M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01";

    // Actions
    public const string Plus = "M12 5v14M5 12h14";
    public const string Minus = "M5 12h14";
    public const string Close = "M6 6l12 12M18 6L6 18";
    public const string ArrowRight = "M5 12h14M13 6l6 6-6 6";
    public const string ArrowLeft = "M19 12H5M11 6l-6 6 6 6";
    public const string ArrowUp = "M12 19V5M6 11l6-6 6 6";
    public const string ArrowDown = "M12 5v14M6 13l6 6 6-6";
    public const string ChevronDown = "M6 9l6 6 6-6";
    public const string ChevronUp = "M6 15l6-6 6 6";
    public const string ChevronRight = "M9 6l6 6-6 6";
    public const string ChevronLeft = "M15 6l-6 6 6 6";
    public const string ChevronsUpDown = "M8 9l4-4 4 4M8 15l4 4 4-4";
    public const string Copy = "M9 9h10v10H9zM5 15V5h10";
    public const string Download = "M12 4v11M7 10l5 5 5-5M5 20h14";
    public const string Upload = "M12 20V9M7 14l5-5 5 5M5 4h14";
    public const string Heart = "M12 20s-7-4.4-9.2-8.6C1.3 8.5 3 5 6.4 5c2 0 3.3 1.1 4 2.3h3.2C14.3 6.1 15.6 5 17.6 5 21 5 22.7 8.5 21.2 11.4 19 15.6 12 20 12 20z";
    /// <summary>A five-pointed star (favourites; filled by the caller's CSS when on).</summary>
    public const string Star = "M12 3.5l2.6 5.3 5.9.9-4.25 4.1 1 5.8L12 16.9l-5.25 2.7 1-5.8L3.5 9.7l5.9-.9z";
    public const string Coffee = "M4 9h13v5a5 5 0 0 1-5 5H9a5 5 0 0 1-5-5V9zM17 10h1.5a2.5 2.5 0 0 1 0 5H17M8 3v3M12 3v3";
    public const string Card = "M3 7a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7zM3 10h18M7 15h4";
    public const string External = "M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5";
    public const string Trash = "M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3";
    public const string Edit = "M4 20h4L19 9l-4-4L4 16zM13.5 6.5l4 4";
    public const string Play = "M7 5l12 7-12 7z";
    public const string Stop = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM9.5 9.5h5v5h-5z";
    public const string Pause = "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16zM10 9v6M14 9v6";
    public const string Filter = "M4 5h16l-6 7.5V19l-4 2v-8.5z";
    public const string Menu = "M4 7h16M4 12h16M4 17h16";
    public const string More = "M5 12h.01M12 12h.01M19 12h.01";
    public const string Sun = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4";
    public const string Moon = "M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z";
    public const string Logout = "M15 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3M10 17l-5-5 5-5M5 12h11";
    public const string ZoomIn = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4M11 8v6M8 11h6";
    public const string ZoomOut = "M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4M8 11h6";
    public const string Fit = "M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5";
    public const string Collapse = "M15 6l-6 6 6 6M20 4v16";
    public const string Expand = "M9 6l6 6-6 6M4 4v16";
    public const string Save = "M5 4h11l3 3v13H5zM8 4v5h7V4M8 20v-6h8v6";
    public const string Send = "M4 12l16-8-6 16-3-7z";
    /// <summary>Speech bubble (AI chat).</summary>
    public const string Chat = "M5 5h14a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-7l-5 4v-4H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2zM8 10h8M8 13h5";
    /// <summary>
    /// The AI assistant as a line icon: the simplified brand mark (open frame, one index line) with the sparkle instead of the dot
    /// (docs/brand/contextindex-assistant-small.svg). The full assistant mark is the <c>AssistantMark</c> component.
    /// </summary>
    public const string Assistant = "M17 4.5H9A4.5 4.5 0 0 0 4.5 9v6A4.5 4.5 0 0 0 9 19.5h8M9 12h3.5M18.5 7.5Q19 11.5 22 12Q19 12.5 18.5 16.5Q18 12.5 15 12Q18 11.5 18.5 7.5z";
    public const string ThumbUp = "M7 11v9H4v-9zM7 11l4-7a2 2 0 0 1 3 2l-1 4h5a2 2 0 0 1 2 2.3l-1.2 6A2 2 0 0 1 16.8 20H7";
    public const string ThumbDown = "M7 13V4H4v9zM7 13l4 7a2 2 0 0 0 3-2l-1-4h5a2 2 0 0 0 2-2.3l-1.2-6A2 2 0 0 0 16.8 4H7";
    public const string Language = "M4 6h9M8.5 4v2M11 6c-1 4-3.5 7-7 9M6.5 9.5c1 2 2.6 3.6 4.5 4.5M13 20l3.5-8 3.5 8M14 17.5h5";
    // Monitoring
    public const string Bell = "M6 16V11a6 6 0 0 1 12 0v5l1.5 2h-15zM10 20.5a2.2 2.2 0 0 0 4 0";
    public const string Mail = "M3.5 6.5A1.5 1.5 0 0 1 5 5h14a1.5 1.5 0 0 1 1.5 1.5v11A1.5 1.5 0 0 1 19 19H5a1.5 1.5 0 0 1-1.5-1.5zM4 7l8 6 8-6";
    public const string Gauge = "M4.5 17a8 8 0 1 1 15 0M12 13l3.5-4M12 13h.01";
    public const string Activity = "M3 12h3l2-5 3 10 3-7 2 2h5";
    public const string Timer = "M12 6a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM12 9.5v3.5l2 1.5M10 3h4";
    // Release notes
    /// <summary>Announcement (release notes, "What's new").</summary>
    public const string Megaphone = "M4 10v4h3l9 4.5V5.5L7 10zM7 14l1.5 5.5h3L10 15M19 9.5a3.5 3.5 0 0 1 0 5";
    /// <summary>Bug (bug fixes).</summary>
    public const string Bug = "M9 7.5a3 3 0 0 1 6 0M8 9h8v5a4 4 0 0 1-8 0zM12 10v8M4 10.5l4 .5M20 10.5l-4 .5M4 18l4.2-2M20 18l-4.2-2M3.5 14H8M16 14h4.5M9.5 4.5L10.5 6M14.5 4.5L13.5 6";
    /// <summary>Wrench (a chat model that uses the project tools).</summary>
    public const string Wrench = "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.8-3.8a6 6 0 0 1-7.9 7.9l-6.9 6.9a2.1 2.1 0 0 1-3-3l6.9-6.9a6 6 0 0 1 7.9-7.9z";

    /// <summary>
    /// Icons that point in the reading direction (arrows, chevrons, collapse/expand, send, sign-out): <see cref="Icon"/> marks
    /// them so right-to-left pages mirror them (css/rtl.css).
    /// </summary>
    private static readonly HashSet<string> Directional = new(StringComparer.Ordinal)
    {
        ArrowRight, ArrowLeft, ChevronRight, ChevronLeft, Collapse, Expand, Send, Logout,
    };

    /// <summary>True for an icon that is mirrored in right-to-left layouts.</summary>
    public static bool IsDirectional(string? path) => path is not null && Directional.Contains(path);
}
