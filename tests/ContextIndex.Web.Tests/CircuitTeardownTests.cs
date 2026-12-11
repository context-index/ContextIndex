// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using Bunit;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.ReleaseNotes;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Web.Chat;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.ReleaseNotes;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Regression (full E2E runs logged about twenty <see cref="ObjectDisposedException"/> warnings): a Blazor circuit ends while the layout's
/// per-circuit states still load, and a circuit can outlive its host (disconnected circuits are kept, the host's services are disposed before
/// the circuit is torn down, and the teardown renders the page title again). The release notes state and the chat activity disposed their
/// gate under a running load (the release in its <c>finally</c> threw into <c>MainLayout.OnAfterRenderAsync</c>), and the brand components
/// resolved the branding from the disposed provider while rendering. Each case here ends the circuit or disposes the host's services first,
/// then lets the callback or the render run: nothing throws and nothing is logged as a warning.
/// </summary>
public sealed class CircuitTeardownTests : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TestHost.Wait;
    private readonly WarningLog log = new();
    private readonly SwitchableAuthentication authentication = new();
    private readonly BlockingStore store = new();

    public CircuitTeardownTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    public ValueTask DisposeAsync()
    {
        store.Release();
        authentication.Release();
        return ValueTask.CompletedTask;
    }

    /// <summary>A host's root services and one circuit's scope, as the web host registers the per-circuit states.</summary>
    private ServiceProvider Host()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(log));
        services.AddSingleton<IReleaseNotesSeenStore>(store);
        services.AddScoped<AuthenticationStateProvider>(_ => authentication);
        services.AddSingleton(new ReleaseNotesCatalog("# Changelog\n\n## [0.9.0] - 2026-12-01\n\n### Added\n\n- New.\n",
            ProductInfo.Parse("0.9.0", null, null, null, null)));
        services.AddScoped<WhatsNewState>();
        services.AddSingleton(_ => new ChatAnswerManager(_.GetRequiredService<IServiceScopeFactory>(), null!, NullLoggerOf<ChatAnswerManager>()));
        services.AddSingleton(new ChatOptions());
        services.AddScoped<ChatActivityState>();
        return services.BuildServiceProvider();
    }

    private static ILogger<T> NullLoggerOf<T>() => Microsoft.Extensions.Logging.Abstractions.NullLogger<T>.Instance;

    [Fact]
    public async Task A_release_notes_load_running_when_the_circuit_ends_finishes_quietly()
    {
        await using var host = Host();
        var circuit = host.CreateAsyncScope();
        var state = circuit.ServiceProvider.GetRequiredService<WhatsNewState>();
        var changes = 0;
        state.Changed += () => changes++;
        store.Block();

        var load = state.LoadAsync(CancellationToken.None);
        await store.Entered.Task.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        // The circuit ends (its scope disposes the state) while the store is still read.
        await circuit.DisposeAsync();
        // The layout stops waiting at once (before: it waited for the store, then the release of the disposed gate threw).
        await load.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        store.Release();
        await store.Finished.Task.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);

        // Later calls of a component that still holds the state (an event, the release notes page) return quietly too.
        await state.LoadAsync(CancellationToken.None);
        await state.MarkSeenAsync(CancellationToken.None);
        await state.DismissNoticeAsync(CancellationToken.None);
        Assert.Equal(0, changes);
        Assert.Empty(log.Warnings);
    }

    [Fact]
    public async Task The_release_notes_state_of_a_circuit_that_outlived_its_host_reads_nothing_and_logs_nothing()
    {
        var host = Host();
        await using var circuit = host.CreateAsyncScope();
        var state = circuit.ServiceProvider.GetRequiredService<WhatsNewState>();
        // The host stops and disposes its services; the circuit lives on until its teardown.
        await host.DisposeAsync();

        await state.LoadAsync(CancellationToken.None);
        await state.MarkSeenAsync(CancellationToken.None);
        Assert.False(state.HasUnseen);
        // Before: "Could not read the release notes state" / "Could not save the release notes state" with ObjectDisposedException.
        Assert.Empty(log.Warnings);
    }

    [Fact]
    public async Task A_chat_activity_start_running_when_the_circuit_ends_leaves_no_subscription_behind()
    {
        await using var host = Host();
        var circuit = host.CreateAsyncScope();
        var state = circuit.ServiceProvider.GetRequiredService<ChatActivityState>();
        authentication.SignIn("user-1");
        authentication.Block();

        var start = state.StartAsync(CancellationToken.None);
        await authentication.Entered.Task.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        await circuit.DisposeAsync();
        authentication.Release();
        // Before: the release of the disposed gate threw ObjectDisposedException into MainLayout.OnAfterRenderAsync.
        await start.WaitAsync(Wait, Xunit.TestContext.Current.CancellationToken);
        // No user and no subscription to the process-wide answer manager after the circuit ended.
        Assert.Null(state.UserId);

        // A start after the end (the layout's next step) returns quietly as well.
        await state.StartAsync(CancellationToken.None);
        await state.RefreshUnseenAsync(CancellationToken.None);
        Assert.Null(state.UserId);
        Assert.Empty(log.Warnings);
    }

    [Fact]
    public void Optional_services_of_a_disposed_provider_are_missing_instead_of_throwing()
    {
        var host = Host();
        Assert.NotNull(RenderServices.Optional<ChatOptions>(host));
        host.Dispose();
        Assert.Throws<ObjectDisposedException>(() => host.GetService(typeof(ChatOptions)));
        Assert.Null(RenderServices.Optional<ChatOptions>(host));
    }

    [Fact]
    public async Task The_brand_and_the_page_title_render_again_after_the_host_disposed_its_services()
    {
        await using var context = TestHost.Create();
        var resolver = new StoppingHostResolver("Acme Knowledge");
        context.Services.AddSingleton(new BrandingService(resolver));
        var cut = context.Render<TeardownPage>();
        cut.WaitForAssertion(() => Assert.Contains("<title>Plugins · Acme Knowledge</title>", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("data-testid=\"brand-custom-name\"", cut.Markup, StringComparison.Ordinal);
        var page = cut.Instance;

        // The host disposes its services: the provider throws, and so does the extension point resolver behind the branding service
        // (BrandingService.Current asks it on every read).
        resolver.Stopped = true;
        await context.Services.DisposeAsync();
        // The teardown renders the title and the brand again (before: ObjectDisposedException from the render): the built-in brand.
        await page.RenderAgainAsync();
        Assert.Contains("<title>Plugins · ContextIndex</title>", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("ci-wordmark-accent", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>The head outlet, the page title and the brand, rendered again on request (on the renderer, without the test context's services).</summary>
    private sealed class TeardownPage : Microsoft.AspNetCore.Components.ComponentBase
    {
        private int round;

        public Task RenderAgainAsync() => InvokeAsync(() =>
        {
            round++;
            StateHasChanged();
        });

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
        {
            b.OpenComponent<HeadOutlet>(0);
            b.CloseComponent();
            b.OpenComponent<BrandedPageTitle>(1);
            b.AddAttribute(2, nameof(BrandedPageTitle.ChildContent), (Microsoft.AspNetCore.Components.RenderFragment)(t => t.AddContent(0, "Plugins")));
            b.CloseComponent();
            // A changed size makes the brand components render again.
            b.OpenComponent<BrandMark>(3);
            b.AddAttribute(4, nameof(BrandMark.Size), 36 + round);
            b.CloseComponent();
            b.OpenComponent<BrandWordmark>(5);
            b.AddAttribute(6, nameof(BrandWordmark.Size), 16 + round);
            b.CloseComponent();
        }
    }

    /// <summary>A branding resolver of a host that stops: once stopped it throws like the disposed service provider behind it.</summary>
    private sealed class StoppingHostResolver(string productName) : IExtensionPointResolver, IBrandingProvider
    {
        public volatile bool Stopped;
        public string Id => "brand";
        public string DisplayName => "Test brand";
        public BrandingProfile GetBranding() => new() { ProductName = productName };

        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension =>
            Stopped ? throw new ObjectDisposedException("IServiceProvider")
            : point == PluginExtensionPoints.Branding && this is T extension ? new ActiveExtension<T>("acme.brand/brand", "acme.brand", "Acme", "1.0.0", extension) : null;

        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension => [];
        public void ReportFallback(string point, string key, string reason) { }
    }

    /// <summary>A store whose read can be held open (a slow database while the circuit ends).</summary>
    private sealed class BlockingStore : IReleaseNotesSeenStore
    {
        private TaskCompletionSource gate = Completed();

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private static TaskCompletionSource Completed()
        {
            var done = new TaskCompletionSource();
            done.SetResult();
            return done;
        }

        public void Block() => gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => gate.TrySetResult();

        public async Task<ReleaseNotesSeen?> GetAsync(string userId, CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            await gate.Task;
            Finished.TrySetResult();
            return new ReleaseNotesSeen("0.8.0", null, DateTimeOffset.UtcNow);
        }

        public Task<ReleaseNotesSeen> MarkSeenAsync(string userId, string version, CancellationToken cancellationToken) =>
            Task.FromResult(new ReleaseNotesSeen(version, null, DateTimeOffset.UtcNow));

        public Task<ReleaseNotesSeen> DismissNoticeAsync(string userId, string version, CancellationToken cancellationToken) =>
            Task.FromResult(new ReleaseNotesSeen(null, version, DateTimeOffset.UtcNow));
    }

    /// <summary>A signed-in user whose authentication state can be held back (the circuit ends while it is read).</summary>
    private sealed class SwitchableAuthentication : AuthenticationStateProvider
    {
        private AuthenticationState state = new(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "user-1")], "test")));
        private TaskCompletionSource? gate;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void SignIn(string userId) =>
            state = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test")));

        public void Block() => gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => gate?.TrySetResult();

        public override async Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            Entered.TrySetResult();
            if (gate is { } held) await held.Task;
            return state;
        }
    }

    /// <summary>Collects every log entry at Warning level or above.</summary>
    private sealed class WarningLog : ILoggerProvider
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose() { }

        private sealed class Logger(WarningLog owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel)) owner.Warnings.Enqueue($"{category}: {formatter(state, exception)} {exception}");
            }
        }
    }
}
