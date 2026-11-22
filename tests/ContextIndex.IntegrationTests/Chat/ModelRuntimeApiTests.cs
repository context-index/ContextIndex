using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The per-model runtime through the web host: two users with two models at once in the admin API's live status, eject over HTTP (audited),
/// the chat's messages when a model is not loaded and automatic loading is off, when there is no room and when its load fails - each with the
/// models to switch to - and the validation of the runtime settings. Tests in this class run one after another and restore the settings.
/// </summary>
public sealed class ModelRuntimeApiTests(ChatFixture fixture) : IClassFixture<ChatFixture>, IAsyncLifetime
{
    private const string Alpha = "mem:alpha";
    private const string Beta = "mem:beta";
    private const string Gamma = "mem:gamma";

    private ChatTestFactory Factory => fixture.Factory;
    private ChatModelRuntime Runtime => Factory.Services.GetRequiredService<ChatModelRuntime>();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        Factory.Resident.Failures.Clear();
        Factory.Resident.Release();
        await Runtime.UnloadAllAsync();
        await Factory.ConfigureChatAsync();
    }

    /// <summary>These tests were written for idle models making room (off by default since the setting is opt-in): they switch it on.</summary>
    private static ChatRuntimeSettings MakeRoomOn => new() { UnloadIdleForRoom = true };

    private Task ConfigureAsync(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null) =>
        Factory.ConfigureChatAsync(s => s with
        {
            DefaultModel = Alpha, ActiveModels = [Beta, Gamma, FakeChatBackend.Model],
            Runtime = runtime is null ? MakeRoomOn : runtime(MakeRoomOn),
        });

    private async Task<Guid> ConversationAsync(string userId, string model)
    {
        var scope = await fixture.ScopeAsync(userId);
        return (await fixture.WithChatAsync(c => c.CreateAsync(scope, new CreateConversationRequest { Model = model }, CancellationToken.None))).Conversation.Id;
    }

    private async Task<List<ChatStreamEvent>> AskAsync(string userId, Guid conversation, string question) =>
        await fixture.AskAsync(await fixture.ScopeAsync(userId), conversation, question);

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Two_users_on_two_models_show_two_loaded_models_with_their_own_running_answers_and_eject_works()
    {
        await ConfigureAsync();
        var alice = await ConversationAsync(fixture.AliceId, Alpha);
        var bob = await ConversationAsync(fixture.BobId, Beta);
        var first = AskAsync(fixture.AliceId, alice, "hold: explain async");
        var second = AskAsync(fixture.BobId, bob, "hold: explain records");
        await UntilAsync(() => Factory.Resident.Running("alpha") == 1 && Factory.Resident.Running("beta") == 1, "both models answer");

        using var admin = await Factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var status = await admin.GetFromJsonAsync<ChatRuntimeStatus>("/api/v1/admin/chat/runtime", ChatTestFactory.JsonOptions);
        Assert.NotNull(status);
        Assert.Equal((2, 2, 0), (status.LoadedModels, status.Running, status.Queued));
        var alpha = Assert.Single(status.Models, m => m.Ref == Alpha);
        var beta = Assert.Single(status.Models, m => m.Ref == Beta);
        Assert.Equal((ModelRuntimeStates.Generating, 1, 0, true), (alpha.State, alpha.Running, alpha.Queued, alpha.IsDefault));
        Assert.Equal((ModelRuntimeStates.Generating, 1, 0, false), (beta.State, beta.Running, beta.Queued, beta.IsDefault));
        Assert.Equal("beta", beta.DisplayName);
        Assert.False(string.IsNullOrEmpty(status.TimeZoneId));
        Assert.True(status.MemoryReservedBytes > 0);

        // The users' model picker sees the same live state; other users and API keys do not reach the admin status.
        var states = await fixture.WithChatAsync(async c => await c.GetModelStatesAsync(await fixture.ScopeAsync(fixture.AliceId), CancellationToken.None));
        Assert.Equal(ModelRuntimeStates.Generating, states[Beta].State);
        using var reader = await Factory.LoginAsync("alice", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/chat/runtime")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync("/api/v1/admin/chat/runtime/eject", new { model = Alpha })).StatusCode);
        var userStates = await reader.GetFromJsonAsync<Dictionary<string, ModelLoadState>>("/api/v1/chat/models/states", ChatTestFactory.JsonOptions);
        Assert.Equal(ModelRuntimeStates.Generating, userStates![Alpha].State);
        // What the model picker explains: memory, automatic loading and the server-wide answers (counts only).
        Assert.True(userStates[Alpha].MemoryBytes > 0);
        Assert.True(userStates[Alpha].AutoLoad);
        Assert.Equal(2, userStates[Alpha].ServerRunning);
        Assert.True(userStates[Alpha].ServerMaxConcurrent >= 2);
        Assert.Null(userStates[Alpha].Error);

        Factory.Resident.Release();
        Assert.All(await Task.WhenAll(first, second), events => Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(events, e => e.IsTerminal).Type));

        var eject = await admin.PostAsJsonAsync("/api/v1/admin/chat/runtime/eject", new { model = Alpha });
        Assert.Equal(HttpStatusCode.OK, eject.StatusCode);
        Assert.True((await eject.Content.ReadFromJsonAsync<EjectResult>(ChatTestFactory.JsonOptions))!.Unloaded);
        Assert.Equal(["beta"], Factory.Resident.Loaded);
        var after = await admin.GetFromJsonAsync<ChatRuntimeStatus>("/api/v1/admin/chat/runtime", ChatTestFactory.JsonOptions);
        var ejected = Assert.Single(after!.Models, m => m.Ref == Alpha);
        Assert.Equal(ModelRuntimeStates.NotLoaded, ejected.State);
        Assert.Equal((ModelRuntimeEventKinds.Ejected, "admin"), (ejected.Events[0].Kind, ejected.Events[0].Actor));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/v1/admin/chat/runtime/eject", new { model = Alpha })).StatusCode);
        using var scope = Factory.Services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents;
        Assert.True(await audit.AnyAsync(a => a.Action == "chat.model-unloaded" && a.Target == "chat-model:" + Alpha && a.Actor == "admin"));
        Assert.True(await audit.AnyAsync(a => a.Action == "chat.model-auto-loaded" && a.Target == "chat-model:" + Beta));

        // Load and reload over HTTP.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/v1/admin/chat/runtime/load", new { model = Alpha })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync("/api/v1/admin/chat/runtime/reload", new { model = Alpha })).StatusCode);
        Assert.Contains(Factory.Resident.Loaded, m => m == "alpha");
    }

    [Fact]
    public async Task With_automatic_loading_off_the_user_is_told_to_contact_the_administrator_and_offered_the_loaded_models()
    {
        await ConfigureAsync(r => r with { AutoLoad = false });
        await Runtime.LoadAsync(ChatModelRef.Parse(Beta), await Factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync(), "admin", null, CancellationToken.None);
        var conversation = await ConversationAsync(fixture.AliceId, Alpha);
        var alphaLoads = Factory.Resident.Loads.Count(l => l.Model == "alpha");
        var events = await AskAsync(fixture.AliceId, conversation, "hello");
        var error = Assert.Single(events, e => e.IsTerminal);
        Assert.Equal((ChatStreamEventTypes.Error, "model-not-loaded"), (error.Type, error.Code));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatModelNotLoaded, Alpha), error.Error);
        Assert.Contains("contact your administrator", error.Error, StringComparison.Ordinal);
        // The loaded model first; endpoint models answer too; models that would need loading are not offered without automatic loading.
        Assert.NotNull(error.Alternatives);
        Assert.Equal(Beta, error.Alternatives[0].Ref);
        Assert.Equal(ModelRuntimeStates.Ready, error.Alternatives[0].State);
        Assert.Contains(error.Alternatives, a => a.Ref == FakeChatBackend.Model);
        Assert.DoesNotContain(error.Alternatives, a => a.Ref is Gamma or Alpha);
        Assert.Equal(alphaLoads, Factory.Resident.Loads.Count(l => l.Model == "alpha"));
        // The stored answer keeps the message.
        Assert.Equal(error.Error, error.Message!.Error);
        // The user switches: the same question is answered by the loaded model.
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        await fixture.WithChatAsync(c => c.UpdateAsync(alice, conversation, new UpdateConversationRequest { Model = Beta }, CancellationToken.None));
        var again = new List<ChatStreamEvent>();
        await fixture.WithChatAsync(async c =>
        {
            await foreach (var item in c.AskAsync(alice, conversation, new AskRequest { Regenerate = true }, CancellationToken.None)) again.Add(item);
            return 0;
        });
        Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(again, e => e.IsTerminal).Type);
    }

    [Fact]
    public async Task Without_room_the_user_is_told_and_offered_the_loaded_model()
    {
        await ConfigureAsync(r => r with { MaxLoadedModels = 1, UnloadIdleForRoom = false });
        var bob = await ConversationAsync(fixture.BobId, Beta);
        Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(await AskAsync(fixture.BobId, bob, "hello"), e => e.IsTerminal).Type);
        var alice = await ConversationAsync(fixture.AliceId, Gamma);
        var error = Assert.Single(await AskAsync(fixture.AliceId, alice, "hello"), e => e.IsTerminal);
        Assert.Equal("model-no-room", error.Code);
        Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatModelTooManyLoaded, Gamma, 1), error.Error);
        Assert.Equal(Beta, error.Alternatives![0].Ref);
        Assert.Equal(["beta"], Factory.Resident.Loaded);
    }

    [Fact]
    public async Task A_failing_load_tells_the_user_why_and_is_logged_in_the_audit_and_the_models_events()
    {
        await ConfigureAsync();
        Factory.Resident.Failures["gamma"] = "the GGUF file is damaged";
        var conversation = await ConversationAsync(fixture.AliceId, Gamma);
        var error = Assert.Single(await AskAsync(fixture.AliceId, conversation, "hello"), e => e.IsTerminal);
        Assert.Equal("model-load-failed", error.Code);
        Assert.Contains("the GGUF file is damaged", error.Error, StringComparison.Ordinal);
        Assert.NotEmpty(error.Alternatives!);
        var status = Runtime.GetStatus(await Factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync());
        var gamma = Assert.Single(status.Models, m => m.Ref == Gamma);
        Assert.Equal(ModelRuntimeStates.Failed, gamma.State);
        Assert.Equal(ModelRuntimeEventKinds.LoadFailed, gamma.Events[0].Kind);
        using var scope = Factory.Services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents;
        Assert.True(await audit.AnyAsync(a => a.Action == "chat.model-load-failed" && a.Target == "chat-model:" + Gamma && a.Details!.Contains("damaged")));
    }

    [Fact]
    public async Task Runtime_settings_are_validated_saved_and_audited()
    {
        await ConfigureAsync();
        var current = await Factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync();
        using var admin = await Factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var invalid = current with { Runtime = current.Runtime with { Schedules = [new EnergySchedule { Name = "Nightly", Days = [], From = "20:00", To = "06:00" }] } };
        var rejected = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings", new { settings = invalid }, ChatTestFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("Runtime.Schedules[0]", await rejected.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var valid = current with
        {
            Runtime = current.Runtime with
            {
                DefaultParallelChats = 2, IdleUnloadMinutes = 45,
                Schedules = [new EnergySchedule { Name = "Nightly", Days = [DayOfWeek.Monday, DayOfWeek.Friday], From = "20:00", To = "06:00" }],
                Models = new Dictionary<string, ModelRuntimeOverride> { [Beta] = new() { MaxParallelChats = 4, NeverUnload = true } },
            },
        };
        var saved = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings", new { settings = valid }, ChatTestFactory.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var stored = await Factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync();
        Assert.Equal((2, 45, 4, true), (stored.Runtime.DefaultParallelChats, stored.Runtime.IdleUnloadMinutes, stored.Runtime.ParallelChats(Beta), stored.Runtime.For(Beta).NeverUnload));
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Friday], stored.Runtime.Schedules[0].Days);
        using var scope = Factory.Services.CreateScope();
        var audit = scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents;
        Assert.True(await audit.AnyAsync(a => a.Action == "chat.settings-changed" && a.Details!.Contains("runtime.defaultParallelChats: 1 -> 2")));
        // The limits apply to the runtime at once.
        Assert.Equal(4, Runtime.GetStatus(stored).MaxConcurrent);
    }

    [Fact]
    public async Task A_waiting_question_hears_the_models_slots_and_a_reloaded_model_says_energy_saving_unloaded_it()
    {
        // One chat at a time on alpha: Bob's question waits behind Alice's and its stream says so (position, one slot, the default setting).
        var always = new EnergySchedule { Name = "Always", Days = Enum.GetValues<DayOfWeek>(), From = "00:00", To = "00:00", MinIdleMinutes = 0 };
        await ConfigureAsync(r => r with { Schedules = [always] });
        var alice = await ConversationAsync(fixture.AliceId, Alpha);
        var bob = await ConversationAsync(fixture.BobId, Alpha);
        var first = AskAsync(fixture.AliceId, alice, "hold: the only slot");
        await UntilAsync(() => Factory.Resident.Running("alpha") == 1, "alice's answer runs");
        var second = AskAsync(fixture.BobId, bob, "hold: waits for the slot");
        await UntilAsync(() => Runtime.Load.Waiting == 1, "bob waits");
        Factory.Resident.Release();
        await first;
        await UntilAsync(() => Factory.Resident.Running("alpha") == 1, "bob's answer runs");
        Factory.Resident.Release();
        var waited = await second;
        var queued = Assert.Single(waited, e => e.Type == ChatStreamEventTypes.Queued);
        Assert.Equal((Alpha, 1, 1, false, false), (queued.Model, queued.QueuePosition, queued.ParallelChats, queued.OwnParallelChats, queued.ServerLimit));

        // The schedule unloads the idle model; the next question loads it again and the loading event says why.
        var settings = await Factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync();
        await Runtime.RunMaintenanceAsync(settings, CancellationToken.None);
        await UntilAsync(() => !Runtime.IsLoaded(ChatModelRef.Parse(Alpha)), "the schedule unloaded alpha");
        var again = await AskAsync(fixture.AliceId, alice, "and now?");
        var loading = Assert.Single(again, e => e.Type == ChatStreamEventTypes.Loading);
        Assert.Equal(new ChatLoadReason(ChatLoadReason.EnergySchedule, Schedule: "Always (00:00–00:00)"), loading.LoadReason);
        Assert.Equal(ChatStreamEventTypes.Done, Assert.Single(again, e => e.IsTerminal).Type);
    }
}
