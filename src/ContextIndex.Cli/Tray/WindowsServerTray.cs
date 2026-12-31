// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Cli.Tray;

/// <summary>
/// The icon in the Windows notification area: a hidden window, <c>Shell_NotifyIcon</c> and a popup menu built at each click. The same native
/// plumbing as the client agent's own tray (ContextIndex.Agent/Cli/Tray/WindowsTray.cs), kept as its own copy rather than shared so that a
/// change here can never affect the agent's tray (ponytail: a shared native-tray engine is reasonable once a third consumer needs it).
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsServerTray
{
    private const uint CallbackMessage = 0x8001, TimerMessage = 0x0113, CloseMessage = 0x0010, DestroyMessage = 0x0002, LeftUp = 0x0202, RightUp = 0x0205;

    // One tray per process: the window procedure is a static function.
    private static ServerTrayMenu menu = null!;
    private static NotifyIconData data;
    private static uint taskbarCreated;

    public static void Run(ServerTrayMenu trayMenu, string iconPath, CancellationToken cancellationToken)
    {
        menu = trayMenu;
        taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        var instance = GetModuleHandle(null);
        fixed (char* className = "ContextIndexServerTray")
        {
            var windowClass = new WindowClass
            {
                Size = (uint)sizeof(WindowClass), Procedure = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WindowProcedure,
                Instance = instance, ClassName = (nint)className,
            };
            RegisterClass(in windowClass);
        }
        var window = CreateWindow(0, "ContextIndexServerTray", ServerTrayMenu.Title, 0, 0, 0, 0, 0, 0, 0, instance, 0);
        if (window == 0) throw new TrayUnavailableException("Windows did not create the tray window.");
        data = new NotifyIconData
        {
            Size = (uint)sizeof(NotifyIconData), Window = window, Id = 1, Flags = 0x01 | 0x02 | 0x04, Callback = CallbackMessage,
            Icon = LoadImage(0, iconPath, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0x10),
        };
        var title = ServerTrayMenu.Title;
        for (var i = 0; i < title.Length; i++) data.Tip[i] = title[i];
        // At sign-in the taskbar may not be there yet: the TaskbarCreated message adds the icon then (and after an Explorer restart).
        Shell_NotifyIcon(0, in data);
        menu.Items();
        SetTimer(window, 1, 1000, 0);
        using var stop = cancellationToken.Register(() => PostMessage(window, CloseMessage, 0, 0));
        while (!menu.Hidden && GetMessage(out var message, 0, 0, 0) > 0)
        {
            TranslateMessage(in message);
            DispatchMessage(in message);
        }
        Shell_NotifyIcon(2, in data);
        DestroyWindow(window);
    }

    [UnmanagedCallersOnly]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam)
    {
        // An exception must not cross into Windows: it would end the process without a message.
        try
        {
            if (message == taskbarCreated && taskbarCreated != 0) Shell_NotifyIcon(0, in data);
            else if (message == CallbackMessage && (uint)lParam is LeftUp or RightUp) Show(window);
            else if (message is CloseMessage or DestroyMessage)
            {
                PostQuitMessage(0);
                return 0;
            }
            else if (message == TimerMessage) return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: server tray: {ex.Message}");
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    private static void Show(nint window)
    {
        var items = menu.Items();
        var popup = CreatePopupMenu();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var flags = item.Text.Length == 0 ? 0x800u : item.Action == ServerTrayAction.None ? 0x1u : 0u;
            // '&' marks a shortcut letter in a Windows menu; doubled it is shown.
            AppendMenu(popup, flags, i + 1, item.Text.Replace("&", "&&", StringComparison.Ordinal));
        }
        GetCursorPos(out var point);
        // Without the foreground the menu would stay open when the user clicks elsewhere.
        SetForegroundWindow(window);
        var chosen = TrackPopupMenuEx(popup, 0x100 | 0x80 | 0x02 | (menu.RightToLeft ? 0x8000u : 0), point.X, point.Y, window, 0);
        PostMessage(window, 0, 0, 0);
        DestroyMenu(popup);
        if (chosen > 0 && chosen <= items.Count) menu.Invoke(items[chosen - 1].Action);
        if (menu.Hidden) PostQuitMessage(0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [LibraryImport("shell32", EntryPoint = "Shell_NotifyIconW")]
    private static partial int Shell_NotifyIcon(uint message, in NotifyIconData data);

    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? name);

    [LibraryImport("user32", EntryPoint = "RegisterClassExW")]
    private static partial ushort RegisterClass(in WindowClass windowClass);

    [LibraryImport("user32", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindow(uint extendedStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent,
        nint menuHandle, nint instance, nint parameter);

    [LibraryImport("user32", EntryPoint = "DestroyWindow")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out Message message, nint window, uint first, uint last);

    [LibraryImport("user32", EntryPoint = "TranslateMessage")]
    private static partial int TranslateMessage(in Message message);

    [LibraryImport("user32", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(in Message message);

    [LibraryImport("user32", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32", EntryPoint = "PostQuitMessage")]
    private static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32", EntryPoint = "SetTimer")]
    private static partial nint SetTimer(nint window, nint id, uint milliseconds, nint procedure);

    [LibraryImport("user32", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint LoadImage(nint instance, string name, uint type, int width, int height, uint flags);

    [LibraryImport("user32", EntryPoint = "GetSystemMetrics")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32", EntryPoint = "CreatePopupMenu")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AppendMenu(nint popup, uint flags, nint id, string text);

    [LibraryImport("user32", EntryPoint = "TrackPopupMenuEx")]
    private static partial int TrackPopupMenuEx(nint popup, uint flags, int x, int y, nint window, nint parameters);

    [LibraryImport("user32", EntryPoint = "DestroyMenu")]
    private static partial int DestroyMenu(nint popup);

    [LibraryImport("user32", EntryPoint = "GetCursorPos")]
    private static partial int GetCursorPos(out Point point);

    [LibraryImport("user32", EntryPoint = "SetForegroundWindow")]
    private static partial int SetForegroundWindow(nint window);
}
