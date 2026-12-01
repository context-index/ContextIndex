// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex runs ...</c> and <c>contextindex indexing status</c>: the Indexing page and the run page (status, live progress with the run's
/// counters, log, diagnostics, cancel, retry). Runs are the server's: these commands are remote (a local <c>index</c> run is in its own process).
/// </summary>
public static class IndexingCommands
{
    public static IEnumerable<CliCommand> All()
    {
        yield return Api.Get("indexing status", "", "Indexing status of the projects with the live progress of running runs.", "GET /api/v1/indexing/status",
            c => RemoteApi.Query("api/v1/indexing/status", ("projectId", c.Value("project"))), null, [CliOption.Text("project", "id", "One project.")]);
        yield return Api.Get("indexing watch", "", "Whether Git is available on the server and which projects are watched, with the folders that are not watched now.",
            "GET /api/v1/indexing/watch", _ => "api/v1/indexing/watch");
        yield return Api.Get("runs list", "", "Indexing runs, newest first, with filters.", "GET /api/v1/monitoring/indexing/runs",
            c => RemoteApi.Query("api/v1/monitoring/indexing/runs", ("projectId", c.Value("project")), ("status", c.Value("status")), ("trigger", c.Value("trigger")),
                ("from", c.Value("from")), ("to", c.Value("to")), ("file", c.Value("file")), ("limit", c.IntValue("limit"))),
            ["id", "projectId", "status", "trigger", "fullRebuild", "queuedAt", "finishedAt", "filesDiscovered", "summary"],
            [
                CliOption.Text("project", "id", "One project."), CliOption.Text("status", "status", "Queued, Running, Succeeded, CompletedWithErrors, Failed, Cancelled."),
                CliOption.Text("trigger", "trigger", "Manual, Schedule, Watch, Startup, Api, Cli, ConfigurationChange."), CliOption.Text("from", "time", "From (ISO 8601)."),
                CliOption.Text("to", "time", "To (ISO 8601)."), CliOption.Text("file", "path", "Runs that touched this file."), CliOption.Text("limit", "n", "At most n runs (default 50)."),
            ]);
        yield return new("runs show", "<run>", "A run's status, timings, counters and live progress (--watch follows it until it ends).", CliModes.Remote,
            [CliOption.Flag("watch", "Print the progress every two seconds until the run ends (exit 1 unless it succeeds).")], "GET /api/v1/monitoring/indexing/runs/{runId}",
            [], ShowAsync,
            Details: "While the run is running, progress carries the live counters of the server's progress tracker: files total/processed, embeddings, errors " +
                     "and the run's counters (files discovered, added, changed, deleted, skipped, chunks written and embedded, entities, relations).");
        yield return Api.Send("runs cancel", "<run>", "Cancel a queued or running indexing run.", "POST /api/v1/manage/runs/{runId}/cancel", ["indexing.run-cancelled"],
            c => $"api/v1/manage/runs/{E(c.Argument(0, "run id"))}/cancel");
        yield return Api.Send("runs pause", "<run>", "Pause a running or queued indexing run: its in-flight work is written and it keeps its state (runs resume continues it).", "POST /api/v1/manage/runs/{runId}/pause", ["indexing.run-paused"],
            c => $"api/v1/manage/runs/{E(c.Argument(0, "run id"))}/pause");
        yield return Api.Send("runs resume", "<run>", "Resume a paused indexing run where it stopped, without redoing finished work.", "POST /api/v1/manage/runs/{runId}/resume", ["indexing.run-resumed"],
            c => $"api/v1/manage/runs/{E(c.Argument(0, "run id"))}/resume");
        yield return Api.Send("runs retry-failed", "<run>", "Queue a run that re-reads the files that failed in a run.", "POST /api/v1/monitoring/indexing/runs/{runId}/retry-failed",
            ["indexing.run-queued"], c => RemoteApi.Query($"api/v1/monitoring/indexing/runs/{E(c.Argument(0, "run id"))}/retry-failed", ("fullRebuild", c.Has("full") ? true : null)),
            options: [CliOption.Flag("full", "Re-read every file of the project.")], confirm: c => $"Retry the failed files of run {c.Argument(0, "run id")}?");
        yield return Api.Get("runs log", "<run>", "The log of a run (level, stage, file, text), oldest first.", "GET /api/v1/monitoring/indexing/runs/{runId}/log",
            c => RemoteApi.Query($"api/v1/monitoring/indexing/runs/{E(c.Argument(0, "run id"))}/log", ("level", c.Value("level")), ("stage", c.Value("stage")),
                ("file", c.Value("file")), ("q", c.Value("text")), ("descending", c.Has("newest-first") ? true : null), ("offset", c.IntValue("offset")),
                ("limit", c.IntValue("limit"))),
            ["timestamp", "level", "stage", "path", "message"],
            [
                CliOption.Text("level", "level", "Minimum level: info, warning, error."), CliOption.Text("stage", "stage", "One stage (scan, parse, embed, ...)."),
                CliOption.Text("file", "path", "One file."), CliOption.Text("text", "text", "Entries containing this text."), CliOption.Flag("newest-first", "Newest first."),
                CliOption.Text("offset", "n", "Skip n entries."), CliOption.Text("limit", "n", "At most n entries (default 200)."),
            ]);
        yield return new("runs log-export", "<run>", "Export the log of a run as JSON or CSV.", CliModes.Remote,
            [CliOption.Text("format", "format", "json (default) or csv."), Api.Output], "GET /api/v1/monitoring/indexing/runs/{runId}/log/export", ["indexing.log-exported"],
            c => DownloadAsync(c, RemoteApi.Query($"api/v1/monitoring/indexing/runs/{E(c.Argument(0, "run id"))}/log/export", ("format", c.Value("format") ?? "json")),
                $"run-{c.Argument(0, "run id")}.{c.Value("format") ?? "json"}"));
        yield return Api.Get("runs diagnostics", "", "Indexing diagnostics (per file and stage) of the projects you can manage.", "GET /api/v1/manage/runs/diagnostics",
            c => RemoteApi.Query("api/v1/manage/runs/diagnostics", ("projectId", c.Value("project")), ("runId", c.Value("run")), ("severity", c.Value("severity")),
                ("offset", c.IntValue("offset")), ("limit", c.IntValue("limit"))),
            ["severity", "projectId", "stage", "path", "message"],
            [
                CliOption.Text("project", "id", "One project."), CliOption.Text("run", "id", "One run."), CliOption.Text("severity", "severity", "info, warning or error."),
                CliOption.Text("offset", "n", "Skip n entries."), CliOption.Text("limit", "n", "At most n entries (default 100)."),
            ]);
    }

    private static async Task<int> ShowAsync(CliContext c)
    {
        var run = c.Argument(0, "run id");
        if (!c.Has("watch"))
        {
            c.PrintNode(await c.Remote.GetAsync($"api/v1/monitoring/indexing/runs/{E(run)}"));
            return 0;
        }
        return await WatchRunAsync(c, run) is "Succeeded" or "CompletedWithErrors" ? 0 : CliExitCodes.Negative;
    }

    /// <summary>Prints the live progress of a run every two seconds until it ends; the final status.</summary>
    public static async Task<string> WatchRunAsync(CliContext c, string run)
    {
        string? last = null;
        while (true)
        {
            var detail = await c.Remote.GetAsync($"api/v1/monitoring/indexing/runs/{E(run)}");
            var status = detail?["run"]?["status"]?.GetValue<string>() ?? "Unknown";
            var progress = detail?["progress"];
            string line;
            if (c.Json) line = new JsonObject { ["status"] = status, ["progress"] = progress?.DeepClone() }.ToJsonString();
            else if (progress is not null)
            {
                var counters = progress["counters"];
                line = $"{detail?["run"]?["projectId"]}: {status} {progress["phase"]} {Number(progress, "percent"):0.0}%  files {Api.Int(progress, "filesProcessed")}/{Api.Int(progress, "filesTotal")}" +
                       $"  embeddings {Api.Int(progress, "embeddingsDone")}/{Api.Int(progress, "embeddingsTotal")}  errors {Api.Int(progress, "errors")}" +
                       (counters is null ? "" : $"  discovered {Api.Int(counters, "filesDiscovered")} changed {Api.Int(counters, "filesChanged")} chunks {Api.Int(counters, "chunksWritten")}") +
                       StagesLine(progress["stages"]);
            }
            else line = $"{detail?["run"]?["projectId"]}: {status}";
            if (line != last) c.Out.WriteLine(line);
            last = line;
            if (status is not ("Queued" or "Running")) return status;
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>Every stage of the run in its order with its state and count: "  stages: scan done 47527/47527 · parse running 120/480 · …".</summary>
    private static string StagesLine(JsonNode? stages)
    {
        if (stages is not JsonArray { Count: > 0 } list) return "";
        var parts = list.OfType<JsonNode>().Select(s =>
        {
            var state = s["state"]?.GetValue<string>() ?? "?";
            var text = $"{s["stage"]?.GetValue<string>()} {state}";
            if (state is "pending" or "skipped" or "not-recorded") return text;
            var total = s["total"] is JsonValue t && t.TryGetValue<long>(out var known) ? "/" + known.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            return total.Length == 0 && s["step"]?.GetValue<string>() is "mentions" or "building-index" ? text : $"{text} {Api.Int(s, "done")}{total}";
        });
        return Environment.NewLine + "  stages: " + string.Join(" · ", parts);
    }

    private static double Number(JsonNode? node, string property) =>
        node?[property] is JsonValue value && value.TryGetValue<double>(out var number) ? number : 0;
}
