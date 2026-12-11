// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Web.Localization;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>bUnit context with the UI services (toasts, confirmations, shell state) and the real localization resources.</summary>
internal static class TestHost
{
    /// <summary>
    /// Bound of bUnit's WaitFor operations (bUnit's default is one second) and of the tests' own waits for a render. A wait returns as soon as
    /// its condition holds, so the bound only decides when a failing test gives up: the test thread blocks in the wait while the renders run
    /// on the thread pool, and on a loaded machine (every suite in parallel, other processes) a render can take seconds. bUnit reports an
    /// expired wait as a timeout, which the test run listed as cancelled after a few seconds.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    public static BunitContext Create()
    {
        BunitContext.DefaultWaitTimeout = Wait;
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(new Infrastructure.Plugins.HostBuildState("development"));
        context.Services.AddUiLocalization();
        context.Services.AddScoped<ToastService>();
        context.Services.AddScoped<ConfirmService>();
        context.Services.AddScoped<ShellState>();
        return context;
    }

    /// <summary>Repository root (the folder containing ContextIndex.sln).</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
