using System.Threading.Channels;
using ContextIndex.Modules.Chat.Conversations;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// One stored event of a model's runtime (<c>ci_chat_model_events</c>): load, unload, failure, reload, device or placement fallback,
/// energy-saving unload, refusal. Kept until <see cref="ChatSettings.ModelEventRetentionDays"/> deletes it (never by default: the full audit).
/// </summary>
public sealed class ChatModelEventRecord
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    /// <summary>The model reference (<c>local:qwen3-4b-q4km</c>).</summary>
    public string Model { get; set; } = "";
    /// <summary><see cref="ModelRuntimeEventKinds"/>.</summary>
    public string Kind { get; set; } = "";
    public string? Actor { get; set; }
    public string? Reason { get; set; }
    public string? Detail { get; set; }
    public int? Minutes { get; set; }
    public string? Schedule { get; set; }
    public string? ForModel { get; set; }
    public int? LoadMs { get; set; }
    public string? InstanceId { get; set; }

    public const int ModelLength = 300;
    public const int KindLength = 32;
    public const int ActorLength = 256;
    public const int ReasonLength = 1000;
    public const int DetailLength = 4000;
    public const int ScheduleLength = 200;
    public const int InstanceLength = 64;

    public static ChatModelEventRecord From(string model, ModelRuntimeEvent entry) => new()
    {
        At = entry.At, Model = Clip(model, ModelLength)!, Kind = Clip(entry.Kind, KindLength)!, Actor = Clip(entry.Actor, ActorLength), Reason = Clip(entry.Reason, ReasonLength),
        Detail = Clip(entry.Detail, DetailLength), Minutes = entry.Minutes, Schedule = Clip(entry.Schedule, ScheduleLength), ForModel = Clip(entry.ForModel, ModelLength),
        LoadMs = entry.LoadMs, InstanceId = Clip(entry.InstanceId, InstanceLength),
    };

    public ModelRuntimeEvent ToEvent() => new()
    {
        At = At, Kind = Kind, Actor = Actor, Reason = Reason, Detail = Detail, Minutes = Minutes, Schedule = Schedule, ForModel = ForModel, LoadMs = LoadMs, InstanceId = InstanceId,
    };

    private static string? Clip(string? value, int length) => value is null || value.Length <= length ? value : value[..length];
}

/// <summary>Receives every event of the model runtime as it happens; must never block (it is called under the runtime's lock).</summary>
public interface IModelEventSink
{
    void Record(string model, ModelRuntimeEvent entry);
}

/// <summary>
/// The events waiting to be stored: a bounded in-memory queue that a background service writes in batches (like the usage events), so that
/// neither a load nor an answer ever waits for the database. When the database is unreachable for long, the oldest waiting events are dropped.
/// </summary>
public sealed class ModelEventLog : IModelEventSink
{
    public const int Capacity = 10_000;

    private readonly Channel<ChatModelEventRecord> channel = Channel.CreateBounded<ChatModelEventRecord>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true,
    });

    public ChannelReader<ChatModelEventRecord> Reader => channel.Reader;

    public void Record(string model, ModelRuntimeEvent entry)
    {
        ContextIndex.Core.Diagnostics.ProductMetrics.ModelEvent(model, entry.Kind, entry.LoadMs);
        channel.Writer.TryWrite(ChatModelEventRecord.From(model, entry));
    }
}

/// <summary>A filter of the stored model events: one model, one kind, a time range (UTC; null: open), one page.</summary>
public sealed record ModelEventQuery
{
    public string? Model { get; init; }
    public string? Kind { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

/// <summary>One page of stored model events (newest first), the total matching the filter and the models that have events.</summary>
public sealed record ModelEventPage(IReadOnlyList<StoredModelEvent> Items, int Total, IReadOnlyList<string> Models);

/// <summary>A stored event with its model.</summary>
public sealed record StoredModelEvent(long Id, string Model, ModelRuntimeEvent Event);

/// <summary>Reads (paged, filtered) and deletes (retention) the stored model events.</summary>
public sealed class ModelEventService(IChatDb db)
{
    public const int MaxPageSize = 200;

    public async Task<ModelEventPage> ListAsync(ModelEventQuery query, CancellationToken cancellationToken)
    {
        var events = db.ChatModelEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Model)) events = events.Where(e => e.Model == query.Model);
        if (!string.IsNullOrWhiteSpace(query.Kind)) events = events.Where(e => e.Kind == query.Kind);
        if (query.From is { } from) events = events.Where(e => e.At >= from);
        if (query.To is { } to) events = events.Where(e => e.At < to);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var page = Math.Max(1, query.Page);
        var total = await events.CountAsync(cancellationToken);
        var rows = await events.OrderByDescending(e => e.Id).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var models = await db.ChatModelEvents.AsNoTracking().Select(e => e.Model).Distinct().OrderBy(m => m).Take(1000).ToListAsync(cancellationToken);
        return new ModelEventPage(rows.Select(r => new StoredModelEvent(r.Id, r.Model, r.ToEvent())).ToList(), total, models);
    }

    /// <summary>Deletes the events older than <see cref="ChatSettings.ModelEventRetentionDays"/> (nothing when it is 0, "never").</summary>
    public async Task<int> PurgeAsync(int retentionDays, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (retentionDays <= 0) return 0;
        var cutoff = now.AddDays(-retentionDays);
        return await db.ChatModelEvents.Where(e => e.At < cutoff).ExecuteDeleteAsync(cancellationToken);
    }
}
