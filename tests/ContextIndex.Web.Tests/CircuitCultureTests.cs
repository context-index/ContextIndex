// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Resources;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using static ContextIndex.Web.Tests.Dom;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Live updates raised by background threads (the indexer's progress, the system sampler, downloads, timers, another user's change)
/// render with the circuit's cultures (<see cref="CultureAwareComponentBase"/>): the page keeps the user's language and its number and
/// time formats instead of switching to the culture of the thread that raised the event; that thread keeps its own culture.
/// </summary>
public sealed class CircuitCultureTests : IAsyncDisposable
{
    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.SharedResource", typeof(SharedResource).Assembly);
    private static readonly CultureInfo ServerCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    private readonly BunitContext context = TestHost.Create();

    private static string Text(string key, string code) => Resources.GetString(key, CultureInfo.GetCultureInfo(code))!;

    private static void UseCircuitCulture(string code)
    {
        CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);
        CultureInfo.CurrentUICulture = new CultureInfo(code);
    }

    /// <summary>
    /// Raises an event like a background service does: on a thread pool thread whose culture is the server's (en-US). The dispatcher may
    /// run the component's work inline on that thread; the thread must keep its culture also then.
    /// </summary>
    private static Task RaiseOnServerThreadAsync(Func<Task> raise) => Task.Run(async () =>
    {
        CultureInfo.CurrentCulture = ServerCulture;
        CultureInfo.CurrentUICulture = ServerCulture;
        var pending = raise();
        Assert.Same(ServerCulture, CultureInfo.CurrentCulture);
        Assert.Same(ServerCulture, CultureInfo.CurrentUICulture);
        await pending;
    });

    [Theory]
    [InlineData("ar")]
    [InlineData("de")]
    public async Task A_background_event_renders_the_text_and_formats_of_the_circuit(string code)
    {
        UseCircuitCulture(code);
        var cut = context.Render<CultureProbe>();
        var probe = () => One(cut, "[data-testid=probe]");
        var rendered = probe().TextContent;
        Assert.Equal($"{Text("Dismiss", code)}|13:01|{1234.5.ToString("N1", UiLanguages.FormattingCulture(code))}|{code}", rendered);
        Assert.NotEqual(Text("Dismiss", "en"), Text("Dismiss", code));

        // Synchronous work (InvokeAsync(Action)).
        await RaiseOnServerThreadAsync(() => cut.Instance.TickAsync());
        cut.WaitForAssertion(() => Assert.Equal("1", probe().GetAttribute("data-ticks")), Generous);
        Assert.Equal(rendered, probe().TextContent);

        // Asynchronous work (InvokeAsync(Func<Task>)), also after an await.
        await RaiseOnServerThreadAsync(() => cut.Instance.TickLaterAsync());
        cut.WaitForAssertion(() => Assert.Equal("2", probe().GetAttribute("data-ticks")), Generous);
        Assert.Equal(rendered, probe().TextContent);
        Assert.Equal(code, probe().GetAttribute("data-after-await"));
    }

    [Fact]
    public async Task A_toast_raised_by_a_background_thread_renders_in_arabic()
    {
        UseCircuitCulture("ar");
        var cut = context.Render<ToastHost>();
        var toasts = context.Services.GetRequiredService<ToastService>();

        await RaiseOnServerThreadAsync(() =>
        {
            toasts.Success("ok");
            return Task.CompletedTask;
        });

        cut.WaitForAssertion(() => Assert.Single(All(cut, ".ci-toast")), Generous);
        Assert.Equal(Text("Dismiss", "ar"), One(cut, ".ci-toast-close").GetAttribute("aria-label"));
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    /// <summary>Renders its UI language, a localized text, a time and a number; ticks from "background" callbacks.</summary>
    public sealed class CultureProbe : CultureAwareComponentBase
    {
        private static readonly DateTime Time = new(2026, 11, 22, 13, 1, 0, DateTimeKind.Local);
        private int ticks;
        private string? afterAwait;

        [Inject] private IStringLocalizer<SharedResource> L { get; set; } = default!;

        public Task TickAsync() => InvokeAsync(() =>
        {
            ticks++;
            StateHasChanged();
        });

        public Task TickLaterAsync() => InvokeAsync(async () =>
        {
            await Task.Delay(10);
            afterAwait = CultureInfo.CurrentUICulture.Name;
            ticks++;
            StateHasChanged();
        });

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "data-testid", "probe");
            builder.AddAttribute(2, "data-ticks", ticks.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(3, "data-after-await", afterAwait);
            builder.AddContent(4, $"{L["Dismiss"]}|{Time.ToString("t", CultureInfo.CurrentCulture)}|{1234.5.ToString("N1", CultureInfo.CurrentCulture)}|{CultureInfo.CurrentUICulture.Name}");
            builder.CloseElement();
        }
    }
}
