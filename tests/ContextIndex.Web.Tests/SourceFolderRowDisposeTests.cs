// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Leaving the new-project wizard while a folder path is being checked ("Checking..."): the row cancels the check and does not
/// dispose the token source the check still observes, so nothing throws (no <see cref="ObjectDisposedException"/>) and nothing is
/// logged as an error.
/// </summary>
public sealed class SourceFolderRowDisposeTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly ErrorLog log = new();

    public SourceFolderRowDisposeTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddLogging(logging => logging.AddProvider(log));
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    private static string SamplePath => OperatingSystem.IsWindows() ? @"C:\repos\shop\src" : "/srv/repos/shop/src";

    private IRenderedComponent<SourceFolderRow> RenderRow(Func<SourceFolder, CancellationToken, Task<SourcePathViolation?>> validate, Action changed) =>
        context.Render<SourceFolderRow>(p => p
            .Add(c => c.Folder, new SourceFolder { Kind = SourceKind.Code, Path = "", Name = "" })
            .Add(c => c.Validate, validate)
            .Add(c => c.Changed, changed)
            .Add(c => c.PathLabel, "Code folder"));

    private static Task TypeAsync(IRenderedComponent<SourceFolderRow> cut, string path) =>
        cut.InvokeAsync(() => cut.Find("input.ci-path-input").InputAsync(new ChangeEventArgs { Value = path }));

    [Fact]
    public async Task Leaving_during_a_running_check_cancels_it_without_an_exception_or_error_log()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = default(CancellationToken);
        var changes = 0;
        var cut = RenderRow(async (folder, token) =>
        {
            started.TrySetResult();
            await release.Task;
            // The check is still running after the row was disposed and keeps using its token (as a real check does when it
            // registers a callback or waits on it): the token source must not have been disposed under it.
            observed = token;
            using (token.Register(() => { })) { }
            _ = token.WaitHandle;
            return new SourcePathViolation { Reason = SourcePathViolationReason.OutsideAllowedRoots, Path = SamplePath };
        }, () => changes++);

        var typing = TypeAsync(cut, SamplePath);
        await started.Task.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken); // the delay has passed; the row shows "Checking..."
        Assert.Equal("checking", cut.Find("[data-testid=path-input]").GetAttribute("data-state"));
        var changesBeforeLeaving = changes;

        await context.DisposeComponentsAsync(); // the user leaves the wizard
        release.SetResult();

        var error = await Record.ExceptionAsync(() => typing.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken));
        Assert.Null(error);
        Assert.True(observed.IsCancellationRequested, "The running check was not cancelled when the row was disposed.");
        Assert.Equal(changesBeforeLeaving, changes); // the result of the abandoned check is dropped
        Assert.Empty(log.Errors);
    }

    [Fact]
    public async Task Leaving_before_the_check_starts_skips_it()
    {
        var calls = 0;
        var cut = RenderRow((_, _) => { calls++; return Task.FromResult<SourcePathViolation?>(null); }, () => { });

        var typing = TypeAsync(cut, SamplePath); // waits for the validation delay before checking
        await context.DisposeComponentsAsync();

        var error = await Record.ExceptionAsync(() => typing.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken));
        Assert.Null(error);
        Assert.Equal(0, calls);
        Assert.Empty(log.Errors);
    }

    [Fact]
    public async Task A_newer_edit_cancels_the_running_check_and_its_result_wins()
    {
        var first = new TaskCompletionSource<SourcePathViolation?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tokens = new List<CancellationToken>();
        var cut = RenderRow((folder, token) =>
        {
            tokens.Add(token);
            firstStarted.TrySetResult();
            return tokens.Count == 1 ? first.Task : Task.FromResult<SourcePathViolation?>(null);
        }, () => { });

        var firstTyping = TypeAsync(cut, SamplePath + "-old");
        await firstStarted.Task.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
        await TypeAsync(cut, SamplePath).WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(2, tokens.Count);
        Assert.True(tokens[0].IsCancellationRequested);
        first.SetResult(new SourcePathViolation { Reason = SourcePathViolationReason.OutsideAllowedRoots, Path = SamplePath + "-old" });
        await firstTyping.WaitAsync(TestHost.Wait, Xunit.TestContext.Current.CancellationToken);

        cut.WaitForAssertion(() => Assert.Equal("ok", cut.Find("[data-testid=path-input]").GetAttribute("data-state")), TestHost.Wait);
        Assert.Empty(log.Errors);
    }

    /// <summary>Collects every log entry at Error level or above.</summary>
    private sealed class ErrorLog : ILoggerProvider
    {
        public ConcurrentQueue<string> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose() { }

        private sealed class Logger(ErrorLog owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel)) owner.Errors.Enqueue($"{category}: {formatter(state, exception)} {exception}");
            }
        }
    }
}
