// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using ContextIndex.Agent.Tray;

namespace ContextIndex.Agent.Cli.Tray;

/// <summary>The item in the macOS menu bar (<c>NSStatusItem</c>), through the Objective-C runtime; no app bundle and no Xcode needed.</summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacTray
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    // One tray per process: the menu's target is a static function.
    private static TrayMenu menu = null!;
    private static IReadOnlyList<TrayItem> shown = [];

    public static void Run(TrayMenu trayMenu, string iconPath, CancellationToken cancellationToken)
    {
        menu = trayMenu;
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        var pool = objc_autoreleasePoolPush();
        var application = Send(Class("NSApplication"), "sharedApplication");
        if (application == 0) throw new TrayUnavailableException("macOS gives this process no menu bar.");
        Send(application, "setActivationPolicy:", (nint)1); // Accessory: no Dock icon.
        Send(application, "finishLaunching");
        var target = CreateTarget();
        var status = Send(Send(Send(Class("NSStatusBar"), "systemStatusBar"), "statusItemWithLength:", -2.0), "retain");
        var button = Send(status, "button");
        var image = Send(Send(Class("NSImage"), "alloc"), "initWithContentsOfFile:", Text(iconPath));
        if (image == 0) Send(button, "setTitle:", Text("CI"));
        else
        {
            Send(image, "setSize:", new Size { Width = 18, Height = 18 });
            Send(button, "setImage:", image);
        }
        Send(button, "setToolTip:", Text(TrayMenu.Title));
        var mode = Send(Text("kCFRunLoopDefaultMode"), "retain");
        objc_autoreleasePoolPop(pool);
        while (!cancellationToken.IsCancellationRequested && !menu.Hidden)
        {
            pool = objc_autoreleasePoolPush();
            var items = menu.Items();
            // Rebuilt only when something changed, so that an open menu is not replaced under the pointer.
            if (!items.SequenceEqual(shown)) Send(status, "setMenu:", Build(shown = items, target));
            var until = Send(Class("NSDate"), "dateWithTimeIntervalSinceNow:", 1.0);
            var @event = NextEvent(application, Selector("nextEventMatchingMask:untilDate:inMode:dequeue:"), ulong.MaxValue, until, mode, 1);
            if (@event != 0) Send(application, "sendEvent:", @event);
            objc_autoreleasePoolPop(pool);
        }
        Send(Send(Class("NSStatusBar"), "systemStatusBar"), "removeStatusItem:", status);
    }

    private static nint Build(IReadOnlyList<TrayItem> items, nint target)
    {
        var result = Send(Send(Class("NSMenu"), "new"), "autorelease");
        Send(result, "setAutoenablesItems:", (nint)0);
        if (menu.RightToLeft) Send(result, "setUserInterfaceLayoutDirection:", (nint)1);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Text.Length == 0)
            {
                Send(result, "addItem:", Send(Class("NSMenuItem"), "separatorItem"));
                continue;
            }
            var entry = Send(Send(Send(Class("NSMenuItem"), "alloc"), "initWithTitle:action:keyEquivalent:", Text(item.Text),
                item.Action == TrayAction.None ? 0 : Selector("clicked:"), Text("")), "autorelease");
            Send(entry, "setEnabled:", (nint)(item.Action == TrayAction.None ? 0 : 1));
            Send(entry, "setTarget:", target);
            Send(entry, "setTag:", (nint)i);
            Send(result, "addItem:", entry);
        }
        return result;
    }

    // An Objective-C class with one method, the action of every menu item.
    private static nint CreateTarget()
    {
        var type = objc_allocateClassPair(Class("NSObject"), "ContextIndexTrayTarget", 0);
        class_addMethod(type, Selector("clicked:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&Clicked, "v@:@");
        objc_registerClassPair(type);
        return Send(type, "new");
    }

    [UnmanagedCallersOnly]
    private static void Clicked(nint self, nint selector, nint sender)
    {
        try
        {
            var index = (int)Send(sender, "tag");
            if (index >= 0 && index < shown.Count) menu.Invoke(shown[index].Action);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: tray: {ex.Message}");
        }
    }

    private static nint Class(string name) => objc_getClass(name);
    private static nint Text(string value) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), value);
    private static nint Send(nint receiver, string selector) => Send0(receiver, Selector(selector));
    private static nint Send(nint receiver, string selector, nint argument) => Send1(receiver, Selector(selector), argument);
    private static nint Send(nint receiver, string selector, double argument) => SendDouble(receiver, Selector(selector), argument);
    private static nint Send(nint receiver, string selector, Size argument) => SendSize(receiver, Selector(selector), argument);
    private static nint Send(nint receiver, string selector, nint first, nint second, nint third) => Send3(receiver, Selector(selector), first, second, third);

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public double Width, Height;
    }

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint superclass, string name, nint extraBytes);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint type, nint selector, nint implementation, string types);

    [LibraryImport(ObjC)]
    private static partial void objc_registerClassPair(nint type);

    [LibraryImport(ObjC)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjC)]
    private static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send0(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send1(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send3(nint receiver, nint selector, nint first, nint second, nint third);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendDouble(nint receiver, nint selector, double argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendSize(nint receiver, nint selector, Size argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint NextEvent(nint receiver, nint selector, ulong mask, nint until, nint mode, byte dequeue);
}
