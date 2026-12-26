// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using ContextIndex.Agent.Tray;

namespace ContextIndex.Agent.Cli.Tray;

/// <summary>
/// The StatusNotifierItem of a Linux panel, through GTK 3 and (Ayatana) AppIndicator. Both belong to the distribution and are loaded at run
/// time: without them (servers, a minimal desktop) there is no icon and the agent works as before.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe partial class LinuxTray
{
    private const string Gtk = "libgtk-3.so.0";
    private const string GObject = "libgobject-2.0.so.0";
    private const string GLib = "libglib-2.0.so.0";

    // One tray per process: the GTK callbacks are static functions.
    private static TrayMenu menu = null!;
    private static IReadOnlyList<TrayItem> shown = [];

    public static void Run(TrayMenu trayMenu, string iconPath, CancellationToken cancellationToken)
    {
        menu = trayMenu;
        nint indicatorLibrary = 0;
        foreach (var name in new[] { "libayatana-appindicator3.so.1", "libappindicator3.so.1" })
            if (indicatorLibrary == 0 && NativeLibrary.TryLoad(name, out var handle)) indicatorLibrary = handle;
        if (indicatorLibrary == 0) throw new TrayUnavailableException("install the distribution's libayatana-appindicator3 package.");
        if (gtk_init_check(0, 0) == 0) throw new TrayUnavailableException("GTK cannot open the display.");
        if (menu.RightToLeft) gtk_widget_set_default_direction(2);
        var create = (delegate* unmanaged<byte*, byte*, int, byte*, nint>)NativeLibrary.GetExport(indicatorLibrary, "app_indicator_new_with_path");
        var setStatus = (delegate* unmanaged<nint, int, void>)NativeLibrary.GetExport(indicatorLibrary, "app_indicator_set_status");
        var setMenu = (delegate* unmanaged<nint, nint, void>)NativeLibrary.GetExport(indicatorLibrary, "app_indicator_set_menu");
        nint indicator;
        var id = Marshal.StringToCoTaskMemUTF8("contextindex-agent");
        var icon = Marshal.StringToCoTaskMemUTF8(Path.GetFileNameWithoutExtension(iconPath));
        var directory = Marshal.StringToCoTaskMemUTF8(Path.GetDirectoryName(iconPath));
        indicator = create((byte*)id, (byte*)icon, 0, (byte*)directory);
        setStatus(indicator, 1); // Active.
        // Wakes the loop once a second for the refresh and the cancellation.
        g_timeout_add(1000, (nint)(delegate* unmanaged<nint, int>)&Tick, 0);
        while (!cancellationToken.IsCancellationRequested && !menu.Hidden)
        {
            var items = menu.Items();
            if (!items.SequenceEqual(shown)) setMenu(indicator, Build(shown = items));
            gtk_main_iteration_do(1);
        }
        setStatus(indicator, 0);
    }

    private static nint Build(IReadOnlyList<TrayItem> items)
    {
        var result = gtk_menu_new();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var entry = item.Text.Length == 0 ? gtk_separator_menu_item_new() : gtk_menu_item_new_with_label(item.Text);
            if (item.Action == TrayAction.None) gtk_widget_set_sensitive(entry, 0);
            else g_signal_connect_data(entry, "activate", (nint)(delegate* unmanaged<nint, nint, void>)&Activate, i, 0, 0);
            gtk_menu_shell_append(result, entry);
        }
        gtk_widget_show_all(result);
        return result;
    }

    [UnmanagedCallersOnly]
    private static int Tick(nint data) => 1;

    [UnmanagedCallersOnly]
    private static void Activate(nint widget, nint index)
    {
        try
        {
            if (index >= 0 && index < shown.Count) menu.Invoke(shown[(int)index].Action);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: tray: {ex.Message}");
        }
    }

    [LibraryImport(Gtk)]
    private static partial int gtk_init_check(nint argc, nint argv);

    [LibraryImport(Gtk)]
    private static partial void gtk_widget_set_default_direction(int direction);

    [LibraryImport(Gtk)]
    private static partial nint gtk_menu_new();

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint gtk_menu_item_new_with_label(string label);

    [LibraryImport(Gtk)]
    private static partial nint gtk_separator_menu_item_new();

    [LibraryImport(Gtk)]
    private static partial void gtk_menu_shell_append(nint shell, nint child);

    [LibraryImport(Gtk)]
    private static partial void gtk_widget_set_sensitive(nint widget, int sensitive);

    [LibraryImport(Gtk)]
    private static partial void gtk_widget_show_all(nint widget);

    [LibraryImport(Gtk)]
    private static partial int gtk_main_iteration_do(int blocking);

    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    private static partial ulong g_signal_connect_data(nint instance, string signal, nint handler, nint data, nint destroy, int flags);

    [LibraryImport(GLib)]
    private static partial uint g_timeout_add(uint interval, nint function, nint data);
}
