// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Agent.Tray;

/// <summary>A value of a <see cref="ValueWindowContent"/>: a label, a read-only (selectable) text and, optionally, a button that copies it.</summary>
public sealed record ValueWindowRow(string Label, string Value, string? CopyButton);

/// <summary>The texts of a small window that shows values to copy.</summary>
public sealed record ValueWindowContent(string Title, string Message, IReadOnlyList<ValueWindowRow> Rows, string CloseButton, bool RightToLeft = false,
    string? OpenButton = null, Action? Open = null, string? Note = null);

/// <summary>
/// A small native window (user32 and gdi32, no UI library) with read-only values and copy buttons, for example the first-run setup token
/// after an installation.
/// </summary>
[SupportedOSPlatform("windows")]
public static unsafe partial class WindowsValueWindow
{
    private const string ClassName = "ContextIndexValueWindow";
    private const uint Command = 0x0111, Close = 0x0010, Destroy = 0x0002;
    private const int OpenId = 100, CopyId = 200;

    // One window at a time: the window procedure is a static function.
    private static readonly Lock Gate = new();
    private static ValueWindowContent content = null!;
    private static bool registered;

    /// <summary>Shows the window and returns when it is closed.</summary>
    public static void Show(ValueWindowContent window)
    {
        lock (Gate)
        {
            content = window;
            SetThreadDpiAwarenessContext(-4);
            var scale = GetDpiForSystem() / 96.0;
            int S(int value) => (int)Math.Round(value * scale);
            var instance = GetModuleHandle(null);
            if (!registered)
            {
                fixed (char* name = ClassName)
                {
                    var windowClass = new WindowClass
                    {
                        Size = (uint)sizeof(WindowClass), Procedure = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WindowProcedure,
                        Instance = instance, ClassName = (nint)name, Background = 16 /* COLOR_BTNFACE + 1 */, Cursor = LoadCursor(0, 32512),
                    };
                    registered = RegisterClass(in windowClass) != 0;
                }
                if (!registered) throw new TrayUnavailableException("Windows did not register the window class.");
            }
            const int width = 560, rowHeight = 62;
            var height = 96 + window.Rows.Count * rowHeight + (window.Note is null ? 0 : 56) + 56;
            var rectangle = new Rect { Right = S(width), Bottom = S(height) };
            const uint style = 0x00C00000 | 0x00080000 | 0x00020000; // caption, system menu, minimize box
            var extended = window.RightToLeft ? 0x00400000u : 0u; // WS_EX_LAYOUTRTL mirrors the positions
            AdjustWindowRectEx(ref rectangle, style, 0, extended);
            var w = rectangle.Right - rectangle.Left;
            var h = rectangle.Bottom - rectangle.Top;
            var handle = CreateWindow(extended, ClassName, window.Title, style, (GetSystemMetrics(0) - w) / 2, (GetSystemMetrics(1) - h) / 2, w, h, 0, 0,
                instance, 0);
            if (handle == 0) throw new TrayUnavailableException("Windows did not create the window.");
            var font = CreateFont(-S(15), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
            var mono = CreateFont(-S(16), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Consolas");

            nint Add(string type, string text, uint childStyle, int x, int y, int cx, int cy, int id, nint childFont, uint childExtended = 0)
            {
                var child = CreateWindow(childExtended, type, text, 0x50000000 | childStyle, S(x), S(y), S(cx), S(cy), handle, id, instance, 0);
                SendMessage(child, 0x0030, childFont, 1);
                return child;
            }

            Add("STATIC", window.Message, 0, 20, 16, width - 40, 60, 0, font);
            var top = 84;
            nint first = 0;
            for (var i = 0; i < window.Rows.Count; i++)
            {
                var row = window.Rows[i];
                Add("STATIC", row.Label, 0, 20, top, width - 40, 20, 0, font);
                var valueWidth = row.CopyButton is null ? width - 40 : width - 40 - 130;
                // ES_READONLY | ES_AUTOHSCROLL | WS_TABSTOP; a token or an address is always read left to right.
                Add("EDIT", row.Value, 0x0800 | 0x0080 | 0x00010000, 20, top + 22, valueWidth, 28, 0, mono, 0x200);
                if (row.CopyButton is { } copy)
                {
                    var button = Add("BUTTON", copy, 0x00010000, width - 140, top + 21, 120, 30, CopyId + i, font);
                    if (first == 0) first = button;
                }
                top += rowHeight;
            }
            if (window.Note is { } note)
            {
                Add("STATIC", note, 0, 20, top, width - 40, 52, 0, font);
                top += 56;
            }
            if (window.OpenButton is { } open) Add("BUTTON", open, 0x00010000, width - 340, top + 12, 190, 32, OpenId, font);
            var close = Add("BUTTON", window.CloseButton, 0x00010000, width - 140, top + 12, 120, 32, 2 /* IDCANCEL */, font);
            ShowWindow(handle, 5);
            SetForegroundWindow(handle);
            SetFocus(first != 0 ? first : close);
            while (GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (IsDialogMessage(handle, ref message) != 0) continue;
                TranslateMessage(in message);
                DispatchMessage(in message);
            }
            DeleteObject(font);
            DeleteObject(mono);
        }
    }

    [UnmanagedCallersOnly]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam)
    {
        // An exception must not cross into Windows: it would end the process without a message.
        try
        {
            if (message == Command)
            {
                var id = (int)(wParam & 0xFFFF);
                if (id == 2) DestroyWindow(window);
                else if (id == OpenId) content.Open?.Invoke();
                else if (id >= CopyId && id - CopyId < content.Rows.Count) Copy(window, content.Rows[id - CopyId].Value);
                return 0;
            }
            if (message == Close)
            {
                DestroyWindow(window);
                return 0;
            }
            if (message == Destroy)
            {
                PostQuitMessage(0);
                return 0;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: window: {ex.Message}");
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>Puts <paramref name="text"/> on the clipboard (CF_UNICODETEXT).</summary>
    private static void Copy(nint window, string text)
    {
        if (OpenClipboard(window) == 0) return;
        try
        {
            EmptyClipboard();
            var memory = GlobalAlloc(0x0002, (nuint)((text.Length + 1) * sizeof(char)));
            if (memory == 0) return;
            var target = (char*)GlobalLock(memory);
            text.AsSpan().CopyTo(new Span<char>(target, text.Length));
            target[text.Length] = '\0';
            GlobalUnlock(memory);
            SetClipboardData(13, memory);
        }
        finally
        {
            CloseClipboard();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam, LParam;
        public uint Time;
        public Point Point;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background, MenuName, ClassName, SmallIcon;
    }

    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? name);

    [LibraryImport("kernel32")]
    private static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32")]
    private static partial int GlobalUnlock(nint memory);

    [LibraryImport("user32", EntryPoint = "RegisterClassExW")]
    private static partial ushort RegisterClass(in WindowClass windowClass);

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindow(uint extendedStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent,
        nint menuHandle, nint instance, nint parameter);

    [LibraryImport("user32")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out Message message, nint window, uint first, uint last);

    [LibraryImport("user32", EntryPoint = "IsDialogMessageW")]
    private static partial int IsDialogMessage(nint window, ref Message message);

    [LibraryImport("user32")]
    private static partial int TranslateMessage(in Message message);

    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(in Message message);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32")]
    private static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32")]
    private static partial int ShowWindow(nint window, int command);

    [LibraryImport("user32")]
    private static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32")]
    private static partial nint SetFocus(nint window);

    [LibraryImport("user32")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32")]
    private static partial int AdjustWindowRectEx(ref Rect rectangle, uint style, int menu, uint extendedStyle);

    [LibraryImport("user32", EntryPoint = "LoadCursorW")]
    private static partial nint LoadCursor(nint instance, nint name);

    [LibraryImport("user32")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("user32")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);

    [LibraryImport("user32")]
    private static partial int OpenClipboard(nint window);

    [LibraryImport("user32")]
    private static partial int EmptyClipboard();

    [LibraryImport("user32")]
    private static partial nint SetClipboardData(uint format, nint memory);

    [LibraryImport("user32")]
    private static partial int CloseClipboard();

    [LibraryImport("gdi32", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut,
        uint charSet, uint outputPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);

    [LibraryImport("gdi32")]
    private static partial int DeleteObject(nint handle);
}
