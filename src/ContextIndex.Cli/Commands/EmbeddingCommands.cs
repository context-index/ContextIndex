// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// Administration → AI models (embeddings): the model files (<c>models ...</c>, both modes for the built-in catalog), Hugging Face models, profiles,
/// the hardware (devices, pinning, idle unload, loading and unloading) and DirectML. Everything a running server holds in memory (loaded models,
/// devices) is remote only: a local process would change files the server does not re-read.
/// </summary>
public static class EmbeddingCommands
{
    public static IEnumerable<CliCommand> All()
    {
        yield return new("models list", "", "Embedding models (built-in catalog and Hugging Face) and whether they are installed.", CliModes.Both, [],
            "GET /api/v1/admin/models, GET /api/v1/admin/models/huggingface/installed", [], ListAsync);
        yield return new("models download", "[model]", "Download a built-in embedding model (default: multilingual-e5-small); license terms need --accept-license.",
            CliModes.Both, [CliOption.Flag("accept-license", "Accept the model's license terms (audited).")], "POST /api/v1/admin/models/{id}/download",
            ["model.license-accepted", "model.download-started", "model.download-completed", "model.download-failed"], DownloadAsync);
        yield return new("models verify", "[model]", "Verify the files of an installed embedding model against their hashes (exit 1 when they do not match).",
            CliModes.Both, [], "POST /api/v1/admin/models/{id}/verify", ["model.verified"], VerifyAsync);
        yield return new("models delete", "[model]", "Delete the files of an installed embedding model (vectors stay until maintenance removes unused ones).",
            CliModes.Both, [], "DELETE /api/v1/admin/models/{id}", ["model.deleted"], DeleteAsync, Confirm: true);
        yield return Api.Get("models hf-search", "<query>", "Search Hugging Face for ONNX embedding models (the server contacts Hugging Face).",
            "GET /api/v1/admin/models/huggingface/search",
            c => RemoteApi.Query("api/v1/admin/models/huggingface/search", ("q", string.Join(' ', c.Arguments)), ("sort", c.Value("sort")), ("language", c.Value("language")),
                ("multilingual", c.Has("multilingual") ? true : null), ("permissiveOnly", c.Has("permissive-only") ? true : null), ("maxBytes", c.Value("max-bytes")),
                ("precision", c.Value("precision"))), null,
            [
                CliOption.Text("sort", "order", "downloads, likes or updated."), CliOption.Text("language", "code", "A language the model supports."),
                CliOption.Flag("multilingual", "Only multilingual models."), CliOption.Flag("permissive-only", "Only permissive licenses."),
                CliOption.Text("max-bytes", "n", "At most this size."), CliOption.Text("precision", "precision", "fp32, fp16 or int8."),
            ]);
        yield return Api.Get("models hf-show", "<repository>", "A Hugging Face repository: ONNX files, license and whether it works here.",
            "GET /api/v1/admin/models/huggingface/repository",
            c => RemoteApi.Query("api/v1/admin/models/huggingface/repository", ("repository", c.Argument(0, "repository")), ("revision", c.Value("revision")),
                ("file", c.Value("file"))), null, [CliOption.Text("revision", "commit", "A commit or branch."), CliOption.Text("file", "path", "Check this ONNX file.")]);
        yield return Api.Send("models hf-download", "<repository>", "Download, verify and install an embedding model from Hugging Face.",
            "POST /api/v1/admin/models/huggingface/downloads", ["model.hf-license-accepted", "model.hf-download-started", "model.hf-installed"],
            _ => "api/v1/admin/models/huggingface/downloads",
            c => new JsonObject
            {
                ["repository"] = c.Argument(0, "repository"), ["revision"] = c.Value("revision"), ["file"] = c.Value("file") ?? throw new CliException("--file <onnx path> is required."),
                ["licenseAccepted"] = c.Has("accept-license"),
            },
            [CliOption.Text("file", "path", "The ONNX file (required)."), CliOption.Text("revision", "commit", "The commit (default: the latest)."), CliOption.Flag("accept-license", "Accept a license that is not permissive.")]);
        yield return Api.Get("models hf-downloads", "", "Running and paused Hugging Face downloads.", "GET /api/v1/admin/models/huggingface/downloads",
            _ => "api/v1/admin/models/huggingface/downloads");
        yield return Api.Send("models hf-cancel", "<id>", "Cancel a Hugging Face download (--discard deletes its partial files).", "DELETE /api/v1/admin/models/huggingface/downloads/{id}",
            ["model.hf-download-cancelled", "model.hf-download-discarded"],
            c => RemoteApi.Query($"api/v1/admin/models/huggingface/downloads/{E(c.Argument(0, "download id"))}", ("discard", c.Has("discard") ? true : null)),
            options: [CliOption.Flag("discard", "Delete the partial files.")]);
        yield return Api.Send("models hf-delete", "<id>", "Delete an embedding model installed from Hugging Face.", "DELETE /api/v1/admin/models/huggingface/installed/{id}",
            ["model.hf-deleted"], c => $"api/v1/admin/models/huggingface/installed/{E(c.Argument(0, "model id"))}", confirm: c => $"Delete the model {c.Argument(0, "model id")}?");
        yield return Api.Get("models speed", "[model]", "Expected indexing speed per model and device (with --parameters etc. for a model that is not installed).",
            "GET /api/v1/admin/embedding-speed, GET /api/v1/admin/embedding-speed/estimate",
            c => c.OptionalArgument(0) is null && !c.Has("parameters") && !c.Has("bytes") ? "api/v1/admin/embedding-speed"
                : RemoteApi.Query("api/v1/admin/embedding-speed/estimate", ("model", c.OptionalArgument(0)), ("parameters", c.Value("parameters")), ("bytes", c.Value("bytes")),
                    ("precision", c.Value("precision")), ("dimensions", c.IntValue("dimensions"))), null,
            [
                CliOption.Text("parameters", "n", "Weights of a model that is not installed."), CliOption.Text("bytes", "n", "Its size."),
                CliOption.Text("precision", "precision", "fp32, fp16 or int8."), CliOption.Text("dimensions", "n", "Its vector length."),
            ]);

        yield return Api.Get("embedding profiles list", "", "Embedding profiles (provider, model, dimensions, enabled).", "GET /api/v1/admin/embedding-profiles",
            _ => "api/v1/admin/embedding-profiles", ["id", "displayName", "provider", "model", "dimensions", "enabled"]);
        yield return Api.Get("embedding profiles usage", "", "Each profile's projects, chunks and chunks still lacking its vectors.", "GET /api/v1/admin/embedding-profiles/usage",
            _ => "api/v1/admin/embedding-profiles/usage", ["profile.id", "projectIds", "chunks", "pending"]);
        yield return new("embedding profiles save", "<id>", "Create or change an embedding profile (--file profile.json, or --set on the current profile).", CliModes.Remote,
            SetOptions, "PUT /api/v1/admin/embedding-profiles/{id}", ["embedding-profile.created", "embedding-profile.updated"], SaveProfileAsync,
            Details: "A new profile needs --file with the profile's JSON (id, displayName, provider, model, dimensions, ...: the format of embedding profiles list --json).");
        yield return Api.Send("embedding profiles delete", "<id>", "Delete a profile; its projects use the default profile.", "DELETE /api/v1/admin/embedding-profiles/{id}",
            ["embedding-profile.deleted"], c => $"api/v1/admin/embedding-profiles/{E(c.Argument(0, "profile id"))}",
            confirm: c => $"Delete the embedding profile {c.Argument(0, "profile id")}? Its projects use the default profile.");
        yield return Api.Send("embedding profiles test", "<id>", "Embed a test sentence with the profile's provider (loads a local model).", "POST /api/v1/admin/embedding-profiles/{id}/test",
            ["embedding-profile.tested"], c => $"api/v1/admin/embedding-profiles/{E(c.Argument(0, "profile id"))}/test");
        yield return Api.Send("embedding profiles reembed", "<id>", "Queue re-embedding for the profile's projects that lack its vectors.",
            "POST /api/v1/admin/embedding-profiles/{id}/reembed", ["embedding-profile.reembed-queued"], c => $"api/v1/admin/embedding-profiles/{E(c.Argument(0, "profile id"))}/reembed");

        yield return new("embedding hardware show", "", "Where the local embedding models run: GPUs, the default, each profile's device, plan and current device.",
            CliModes.Remote, [CliOption.Flag("refresh", "Detect the GPUs again.")], "GET /api/v1/admin/embedding-hardware", [], ShowHardwareAsync,
            Details: "Ends with each profile's vector space: the device and the driver, ONNX Runtime and operating system its vectors were made with, " +
                     "the last check, the next spot check and a pending decision. " +
                     "Automatic placement reports the calibration state and the measured GPU speedup.");
        yield return Api.Send("embedding hardware default", "<device>", "Set the default device of local embedding models: auto, cpu or gpu:<id>.",
            "PUT /api/v1/admin/embedding-hardware/default", ["embedding-hardware.default-changed"], _ => "api/v1/admin/embedding-hardware/default",
            c => new JsonObject { ["device"] = c.Argument(0, "device") });
        yield return Api.Send("embedding hardware pin", "<profile> <device>", "Pin a local embedding profile to a device: auto, cpu or gpu:<id>.",
            "PUT /api/v1/admin/embedding-hardware/profiles/{id}", ["embedding-hardware.profile-changed"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}", c => new JsonObject { ["device"] = c.Argument(1, "device") });
        yield return Api.Send("embedding hardware unpin", "<profile>", "Let a profile follow the default device again.", "PUT /api/v1/admin/embedding-hardware/profiles/{id}",
            ["embedding-hardware.profile-changed"], c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}", _ => new JsonObject { ["device"] = null });
        yield return Api.Send("embedding hardware idle-unload", "<minutes|default>", "Unload loaded models after this many idle minutes (0: never; default: the configuration).",
            "PUT /api/v1/admin/embedding-hardware/idle-unload", ["embedding-hardware.idle-unload-changed"], _ => "api/v1/admin/embedding-hardware/idle-unload",
            c => new JsonObject
            {
                ["minutes"] = c.Argument(0, "minutes") is "default" ? null
                    : int.TryParse(c.Argument(0, "minutes"), out var minutes) ? minutes : throw new CliException("Give minutes (0-10080) or default."),
            });
        yield return new("embedding hardware consistency", "",
            "Set what happens when a model must embed on a device whose vectors differ (pause, continue-mark, switch-space) and the threshold.",
            CliModes.Remote,
            [CliOption.Text("policy", "pause|continue-mark|switch-space|default", "The fallback policy (default: the configuration's, pause)."),
             CliOption.Text("threshold", "0.9-0.999999|default", "The minimum cosine of the probe texts at which two devices count as the same (default: 0.999).")],
            "PUT /api/v1/admin/embedding-hardware/consistency", ["embedding-hardware.consistency-changed"], SetConsistencyAsync,
            Details: "An option that is not given keeps its current value. Applies when a model loads next.");
        yield return Api.Send("embedding hardware sessions", "<1-4|auto>", "Set the ONNX Runtime sessions per GPU of the local embedding models (auto: by model size and memory).",
            "PUT /api/v1/admin/embedding-hardware/sessions", ["embedding-hardware.sessions-changed"], _ => "api/v1/admin/embedding-hardware/sessions",
            c => new JsonObject
            {
                ["sessionsPerGpu"] = c.Argument(0, "sessions") is "auto" ? null
                    : int.TryParse(c.Argument(0, "sessions"), out var sessions) ? sessions : throw new CliException("Give 1-4 or auto."),
            });
        yield return Api.Send("embedding hardware placement", "<profile> <strategy|default>",
            "Set a profile's embedding placement strategy: default (core.automatic) or an active embedding-placement plugin's strategy.",
            "PUT /api/v1/admin/embedding-hardware/profiles/{id}/placement", ["embedding-hardware.placement-strategy-changed"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/placement",
            c => new JsonObject
            {
                ["strategy"] = c.Argument(1, "strategy") is "default" ? null : c.Argument(1, "strategy"),
                ["settings"] = StrategySettings(c.Values("setting")),
            },
            [CliOption.Text("setting", "key=value", "A setting of the strategy (repeatable; embedding hardware show lists the strategies and their settings).", repeatable: true)]);
        yield return Api.Send("embedding hardware vector-space switch", "<profile> <device>",
            "Move a profile's vectors to a vector space of another device (cpu or gpu:<id>); every project of the profile is embedded again.",
            "POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space", ["embedding-profile.vector-space-switched"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/vector-space",
            c => new JsonObject { ["device"] = c.Argument(1, "device") },
            confirm: c => $"Switch the vector space of {c.Argument(0, "profile id")} to {c.Argument(1, "device")}? Every chunk of its projects is embedded again " +
                          "(the previous vector space is kept for 30 days).");
        yield return Api.Send("embedding hardware vector-space decide", "<profile>",
            "Answer a profile's pending vector-space decision (its device is gone or the machine changed): re-embed-here, continue-mark or keep-waiting.",
            "POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space/decision", ["embedding-profile.vector-space-decided"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/vector-space/decision",
            c => new JsonObject
            {
                ["decision"] = c.Value("decision") is { } decision ? decision : throw new CliException("--decision re-embed-here|continue-mark|keep-waiting is required."),
            },
            [CliOption.Text("decision", "re-embed-here|continue-mark|keep-waiting", "The answer (required); embedding hardware show lists the pending decisions.")],
            confirm: c => c.Value("decision") == "re-embed-here"
                ? $"Re-embed every chunk of {c.Argument(0, "profile id")}'s projects on the device here? The old vectors are kept for 30 days."
                : $"Answer the vector-space decision of {c.Argument(0, "profile id")} with {c.Value("decision")}?");
        yield return Api.Send("embedding hardware vector-space check", "<profile>",
            "Spot-check a profile's vector space now: the loaded model embeds the probe texts again and they are compared with the space's vectors.",
            "POST /api/v1/admin/embedding-hardware/profiles/{id}/vector-space/check", ["embedding-hardware.spot-checked"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/vector-space/check");
        yield return new("embedding hardware vector-checks", "",
            "Set the hours between spot checks of a loaded model and the days a missing device may be gone before a decision is asked.",
            CliModes.Remote,
            [CliOption.Text("spot-check-hours", "0-8760|default", "Hours between spot checks (0: off; default: 168, weekly)."),
             CliOption.Text("device-gone-days", "1-365|default", "Days a missing device may be gone before a decision is asked (default: 7).")],
            "PUT /api/v1/admin/embedding-hardware/vector-checks", ["embedding-hardware.vector-checks-changed"], SetVectorChecksAsync,
            Details: "An option that is not given keeps its current value.");
        yield return Api.Send("embedding hardware load", "<profile>", "Load a profile's model now (a test embedding) and show where it runs.",
            "POST /api/v1/admin/embedding-profiles/{id}/test", ["embedding-profile.tested"], c => $"api/v1/admin/embedding-profiles/{E(c.Argument(0, "profile id"))}/test");
        yield return Api.Send("embedding hardware cancel-load", "<profile>", "Cancel the load of a profile's model in progress (it stays not loaded until its next use).",
            "POST /api/v1/admin/embedding-hardware/profiles/{id}/cancel-load", ["embedding-profile.model-load-cancelled"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/cancel-load");
        yield return Api.Send("embedding hardware unload", "<profile>", "Unload a profile's model and free its memory (loaded again at the next use).",
            "POST /api/v1/admin/embedding-hardware/profiles/{id}/unload", ["embedding-profile.model-unloaded"],
            c => $"api/v1/admin/embedding-hardware/profiles/{E(c.Argument(0, "profile id"))}/unload");
        yield return Api.Get("embedding hardware fit", "", "Where a model that is not installed yet could run here (memory per device, the default's choice, every option).",
            "GET /api/v1/admin/embedding-hardware/compatibility",
            c => RemoteApi.Query("api/v1/admin/embedding-hardware/compatibility", ("model", c.Value("model")),
                ("bytes", c.Value("bytes") ?? throw new CliException("--bytes <size of the model files> is required.")), ("gpuRecommended", c.Has("gpu") ? true : null)),
            null, [CliOption.Text("bytes", "n", "The size of the model's files (required)."), CliOption.Flag("gpu", "A precision made for GPUs (fp16)."),
                   CliOption.Text("model", "name", "A name for the model in the answer.")]);
        yield return Api.Get("embedding live", "", "Live use of the models: device, loaded, indexing and searching now, process CPU and memory.", "GET /api/v1/admin/live-usage",
            _ => "api/v1/admin/live-usage");
        yield return Api.Send("embedding directml download", "", "Download the DirectML redistributable (Windows 10 GPUs) and show its license.",
            "POST /api/v1/admin/embedding-hardware/directml/download", ["embedding-hardware.directml-downloaded"], _ => "api/v1/admin/embedding-hardware/directml/download");
        yield return new("embedding directml install", "", "Install the downloaded DirectML redistributable after accepting its license.", CliModes.Remote,
            [
                CliOption.Flag("accept-license", "Accept the license shown by 'embedding directml download' (required)."),
                CliOption.Text("license-sha256", "hash", "The licenseSha256 printed by 'embedding directml download' (proves which text was accepted)."),
            ], "POST /api/v1/admin/embedding-hardware/directml/install",
            ["embedding-hardware.directml-installed"], InstallDirectMlAsync);
        yield return Api.Send("embedding directml remove", "", "Remove the DirectML redistributable (and a waiting download).", "DELETE /api/v1/admin/embedding-hardware/directml",
            ["embedding-hardware.directml-removed"], _ => "api/v1/admin/embedding-hardware/directml", confirm: _ => "Remove the DirectML redistributable?");
        yield return Api.Get("embedding npu", "", "The NPUs for local embedding models: NPU execution providers and their state, the NPUs, and every installed model's NPU support and preparation.",
            "GET /api/v1/admin/npu", c => RemoteApi.Query("api/v1/admin/npu", ("refresh", c.Has("refresh") ? true : null)), null,
            [CliOption.Flag("refresh", "Register the installed providers first so their NPUs are listed (loads their libraries; never a download).")]);
        yield return new("embedding npu install", "<provider>", "Install NPU support for a vendor (an NPU execution provider of the Windows ML catalog, e.g. VitisAIExecutionProvider); downloads through the Microsoft Store.",
            CliModes.Remote, [], "POST /api/v1/admin/npu/providers/install", ["npu.provider-installed"], InstallNpuAsync);
        yield return Api.Send("embedding npu prepare", "<model>", "Prepare an installed embedding model for the NPU (compiles every input shape once and checks it; takes minutes, runs in the background).",
            "POST /api/v1/admin/npu/models/{model}/prepare", ["npu.model-preparation-started"], c => $"api/v1/admin/npu/models/{E(c.Argument(0, "model id"))}/prepare");
        yield return Api.Send("embedding npu forget", "<model>", "Forget a model's NPU preparation and delete its compiled shapes (it runs on the GPU or the CPU again).",
            "DELETE /api/v1/admin/npu/models/{model}/preparation", ["npu.model-preparation-removed"], c => $"api/v1/admin/npu/models/{E(c.Argument(0, "model id"))}/preparation",
            confirm: c => $"Forget the NPU preparation of {c.Argument(0, "model id")}?");
        yield return Api.Get("embedding device-pool", "", "Embedding device pools: the device-pool schedulers and their licence, the devices a local model can run on at once (CPU, GPUs, NPUs) with the last measured throughput, and the selection.",
            "GET /api/v1/admin/embedding-device-pool", c => RemoteApi.Query("api/v1/admin/embedding-device-pool", ("profileId", c.Value("profile"))), null,
            [CliOption.Text("profile", "<profile id>", "List the devices for this local profile's model (default: the default local profile).")]);
        yield return Api.Send("embedding device-pool devices", "<all|id,id,...>", "Set the devices embedding device pools may use (all: every suitable device; else device ids such as cpu,gpu:pci:...).",
            "PUT /api/v1/admin/embedding-device-pool/devices", ["indexing.embedding-device-pool-changed"], _ => "api/v1/admin/embedding-device-pool/devices",
            c => new JsonObject
            {
                ["devices"] = c.Argument(0, "devices") is "all" ? null
                    : new JsonArray([.. c.Argument(0, "devices").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(d => (JsonNode)JsonValue.Create(d))]),
            });
    }

    private static Core.Security.AccessScope Admin => CliIdentity.Administrator;

    private static async Task<int> InstallNpuAsync(CliContext c)
    {
        var provider = c.Argument(0, "provider (e.g. VitisAIExecutionProvider)");
        c.Line($"Installing {provider} through the Windows ML catalog (Microsoft Store); this can take minutes...");
        var result = await c.Remote.PostAsync("api/v1/admin/npu/providers/install", new JsonObject { ["provider"] = provider });
        c.PrintNode(result);
        return 0;
    }

    private static async Task<int> ListAsync(CliContext c)
    {
        if (c.IsRemote)
        {
            var models = await c.Remote.GetAsync("api/v1/admin/models");
            var installed = await c.Remote.GetAsync("api/v1/admin/models/huggingface/installed");
            if (c.Json) { c.PrintNode(new JsonObject { ["catalog"] = models, ["huggingFace"] = installed }); return 0; }
            foreach (var m in models as JsonArray ?? [])
                c.Line($"{m?["id"]}  {(m?["state"]?["installed"]?.GetValue<bool>() == true ? "installed" : "not installed")}  {Api.Int(m, "totalBytes") / 1024 / 1024} MB  {m?["displayName"]}");
            foreach (var m in installed as JsonArray ?? []) c.Line($"{m?["id"]}  installed  {m?["displayName"]}  [Hugging Face {m?["repository"]}]");
            return 0;
        }
        var downloads = c.Services.GetRequiredService<ModelDownloadService>();
        if (c.Json)
        {
            c.Print(new
            {
                catalog = ModelCatalog.Models.Select(m => new { m.Id, m.DisplayName, m.TotalBytes, m.License, installed = downloads.GetState(m.Id).Installed }),
                huggingFace = HfEmbeddingModels.Manifests.Select(h => new { h.Id, h.DisplayName, h.Repository, h.Revision, h.OnnxPath, h.Dimensions, h.License, h.TotalBytes }),
            });
            return 0;
        }
        foreach (var m in ModelCatalog.Models)
        {
            var state = downloads.GetState(m.Id);
            c.Line($"{m.Id}  {(state.Installed ? "installed" : "not installed")}  {m.TotalBytes / 1024 / 1024} MB  {m.DisplayName}  " +
                   $"[{m.Recommendation}; {m.License}{(m.RequiresLicenseAcceptance ? ", needs --accept-license" : "")}]");
        }
        // Models installed from Hugging Face (Administration > Embedding models): listed with their source.
        foreach (var hf in HfEmbeddingModels.Manifests)
            c.Line($"{hf.Id}  installed  {hf.TotalBytes / 1024 / 1024} MB  {hf.DisplayName}  " +
                   $"[Hugging Face {hf.Repository}@{hf.Revision[..12]} {hf.OnnxPath}; {hf.Dimensions} dimensions; {hf.License}]");
        return 0;
    }

    private static async Task<int> DownloadAsync(CliContext c)
    {
        var modelId = c.OptionalArgument(0) ?? ModelCatalog.DefaultModelId;
        if (c.IsRemote)
        {
            await c.Remote.PostAsync(RemoteApi.Query($"api/v1/admin/models/{E(modelId)}/download", ("acceptLicense", c.Has("accept-license") ? true : null)));
            c.Line($"Download of '{modelId}' started on the server (contextindex models list shows when it is installed).");
            return 0;
        }
        var services = c.Services;
        var downloads = services.GetRequiredService<ModelDownloadService>();
        var model = ModelCatalog.Find(modelId) ?? throw new CliException($"Unknown model '{modelId}'.");
        if (model.RequiresLicenseAcceptance && !c.Has("accept-license"))
            throw new CliException($"'{model.Id}' is licensed under the {model.License} ({model.LicenseUrl}). Read the terms and repeat with --accept-license to accept them.");
        var audit = services.GetRequiredService<Core.Auditing.IAuditLog>();
        if (model.RequiresLicenseAcceptance)
            await audit.WriteAsync(new Core.Auditing.AuditEvent { Action = "model.license-accepted", Target = model.Id, Details = $"{model.License} ({model.LicenseUrl}); command-line tool" });
        await audit.WriteAsync(new Core.Auditing.AuditEvent { Action = "model.download-started", Target = model.Id, Details = "command-line tool" });
        var last = -1;
        await downloads.DownloadAsync(model, CancellationToken.None, new Progress<double>(p =>
        {
            var pct = (int)(p * 100);
            if (pct / 5 != last / 5) { last = pct; c.Error.Write($"\r{pct,3}%"); }
        }), licenseAccepted: true);
        c.Error.WriteLine();
        c.Line($"Model '{model.Id}' installed and verified. A running server embeds pending chunks with its next indexing run.");
        return 0;
    }

    private static async Task<int> VerifyAsync(CliContext c)
    {
        var modelId = c.OptionalArgument(0) ?? ModelCatalog.DefaultModelId;
        JsonNode? result;
        if (c.IsRemote) result = await c.Remote.PostAsync($"api/v1/admin/models/{E(modelId)}/verify");
        else
        {
            using var scope = c.CreateScope();
            var verification = await scope.ServiceProvider.GetRequiredService<EmbeddingProfileAdministration>().VerifyModelAsync(Admin, modelId, default);
            result = CliContext.ToNode(verification);
        }
        if (c.Json) c.PrintNode(result);
        else c.Line(result?["message"]?.GetValue<string>() ?? "");
        return result?["valid"]?.GetValue<bool>() == true ? 0 : CliExitCodes.Negative;
    }

    private static async Task<int> DeleteAsync(CliContext c)
    {
        var modelId = c.OptionalArgument(0) ?? ModelCatalog.DefaultModelId;
        if (ModelCatalog.Find(modelId) is null && !c.IsRemote) throw new CliException($"Unknown model '{modelId}'.");
        c.Confirm($"Delete the files of the embedding model '{modelId}'?");
        if (c.IsRemote)
        {
            await c.Remote.DeleteAsync($"api/v1/admin/models/{E(modelId)}");
            c.Line($"Model '{modelId}' deleted.");
            return 0;
        }
        var deleted = c.Services.GetRequiredService<ModelDownloadService>().Delete(modelId);
        if (deleted)
            await c.Services.GetRequiredService<Core.Auditing.IAuditLog>().WriteAsync(new Core.Auditing.AuditEvent
            {
                Action = "model.deleted", Target = modelId, Details = "command-line tool",
            });
        c.Line(deleted ? $"Model '{modelId}' deleted. Its vectors are removed by maintenance once no profile uses it." : $"Model '{modelId}' is not installed.");
        return deleted ? 0 : CliExitCodes.Negative;
    }

    private static async Task<int> SaveProfileAsync(CliContext c)
    {
        var id = c.Argument(0, "profile id");
        var profiles = await c.Remote.GetAsync("api/v1/admin/embedding-profiles") as JsonArray ?? [];
        var current = profiles.FirstOrDefault(p => p?["id"]?.GetValue<string>() == id);
        if (current is null && c.Value("file") is null) throw new CliException($"Profile '{id}' does not exist: create it with --file profile.json.");
        var next = Patch<Core.Plugins.EmbeddingProfile>(c, current?.DeepClone() ?? new JsonObject());
        next["id"] = id;
        foreach (var change in Changes(current, next)) if (!c.Json) c.Line(change);
        c.PrintNode(await c.Remote.PutAsync($"api/v1/admin/embedding-profiles/{E(id)}", next));
        return 0;
    }

    private static async Task<int> InstallDirectMlAsync(CliContext c)
    {
        if (!c.Has("accept-license") || c.Value("license-sha256") is not { } sha)
            throw new CliException("Read the license that 'contextindex embedding directml download' prints and repeat with --accept-license --license-sha256 <licenseSha256>.");
        c.PrintNode(await c.Remote.PostAsync("api/v1/admin/embedding-hardware/directml/install", new JsonObject { ["licenseAccepted"] = true, ["licenseSha256"] = sha }));
        return 0;
    }

    private static async Task<int> ShowHardwareAsync(CliContext c)
    {
        var overview = await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/embedding-hardware", ("refresh", c.Has("refresh") ? true : null)));
        c.PrintNode(overview);
        if (c.Json || overview is not JsonObject root) return 0;
        var profiles = (root["profiles"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        foreach (var profile in profiles)
        {
            if (profile["running"] is not JsonObject running || running["calibration"] is not JsonObject sample) continue;
            var cpu = sample["cpuTextsPerSecond"]?.GetValue<double>().ToString("N1") ?? "—";
            var gpu = sample["gpuTextsPerSecond"]?.GetValue<double>().ToString("N1") ?? "—";
            var state = sample["state"]?.GetValue<string>() switch
            {
                "calibrating" => "Calibrating",
                "inconclusive" => "Kept default (inconclusive)",
                "gpu-faster" => $"GPU faster (×{sample["gpuSpeedup"]?.GetValue<double>():N1})",
                "cpu-faster" => "CPU faster",
                _ => null,
            };
            var decision = state is null ? "" : state + " · ";
            c.Line($"{Text(profile["profileId"])} · {decision}CPU {cpu}/s · {Text(sample["device"])} {gpu}/s → {Text(running["status"])}");
        }
        var spaces = profiles.Where(p => p["vectorSpace"] is JsonObject).ToList();
        if (spaces.Count == 0) return 0;
        c.Line();
        c.Line("Vector spaces:");
        foreach (var profile in spaces)
            foreach (var line in VectorSpaceLines(profile["profileId"]?.GetValue<string>() ?? "?", (JsonObject)profile["vectorSpace"]!)) c.Line(line);
        c.Line($"Checks: a spot check every {Text(root["spotCheckHours"])} h (0: off); a decision after {Text(root["deviceGoneDays"])} days without the device " +
               "(embedding hardware vector-checks).");
        return 0;
    }

    /// <summary>The vector space of one profile in a few lines: identity, last check, next spot check, policy and a pending decision.</summary>
    public static IEnumerable<string> VectorSpaceLines(string profileId, JsonObject space)
    {
        var device = Text(space["referenceDeviceName"]) is { Length: > 0 } name ? name : Text(space["referenceDevice"]);
        var made = new[] { ("driver", space["referenceDriver"]), ("ONNX Runtime", space["referenceRuntime"]), ("OS", space["referenceOs"]) }
            .Where(p => Text(p.Item2).Length > 0).Select(p => $"{p.Item1} {Text(p.Item2)}").ToList();
        yield return $"  {profileId}: {Text(space["modelKey"])}, " + (device.Length == 0 ? "no vectors yet"
            : $"made on {device}" + (made.Count > 0 ? $" ({string.Join(", ", made)})" : "") + (space["otherMachine"]?.GetValue<bool>() == true ? ", on another machine" : ""));
        if (space["lastCheck"] is JsonObject check)
        {
            var checkDevice = Text(check["deviceName"]) is { Length: > 0 } checkName ? checkName : Text(check["device"]);
            var cosine = check["minCosine"] is JsonValue value ? $", min cosine {value.GetValue<double>().ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)}" : "";
            var result = check["consistent"]?.GetValue<bool>() == true ? "same vectors" : "vectors differ";
            var change = Text(check["change"]) is { Length: > 0 } what ? $", {what} changed" : "";
            yield return $"    last check: {Text(check["at"])} on {checkDevice} ({Text(check["trigger"])}{change}){cosine}: {result}";
        }
        else yield return "    last check: none yet";
        if (Text(space["nextSpotCheck"]) is { Length: > 0 } next) yield return $"    next spot check: {next}";
        var state = Text(space["state"]) is { Length: > 0 } guard ? $", state {guard}" : "";
        var marked = space["marked"]?.GetValue<int>() is > 0 and var count ? $", {count} vectors marked for re-embedding" : "";
        yield return $"    policy: {Text(space["policy"])}{state}{marked}";
        if (space["decision"] is JsonObject decision)
        {
            var gone = Text(decision["deviceName"]) is { Length: > 0 } goneName ? goneName : Text(decision["device"]);
            yield return $"    decision pending: {Text(decision["kind"])} since {Text(decision["since"])}" + (gone.Length > 0 ? $" ({gone})" : "") +
                         $"; answer with: contextindex embedding hardware vector-space decide {profileId} --decision re-embed-here|continue-mark|keep-waiting";
        }
    }

    private static string Text(JsonNode? node) => node switch
    {
        null => "",
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString(),
    };

    private static async Task<int> SetVectorChecksAsync(CliContext c)
    {
        if (!c.Has("spot-check-hours") && !c.Has("device-gone-days")) throw new CliException("Give --spot-check-hours, --device-gone-days or both.");
        var current = await c.Remote.GetAsync("api/v1/admin/embedding-hardware");
        c.PrintNode(await c.Remote.PutAsync("api/v1/admin/embedding-hardware/vector-checks", new JsonObject
        {
            ["spotCheckHours"] = Number(c.Value("spot-check-hours"), current?["spotCheckHoursOwn"], "Give the hours between spot checks (0-8760) or default."),
            ["deviceGoneDays"] = Number(c.Value("device-gone-days"), current?["deviceGoneDaysOwn"], "Give the days (1-365) or default."),
        }));
        return 0;
    }

    /// <summary>An option's number: null for "default", the current value when the option is not given.</summary>
    private static JsonNode? Number(string? value, JsonNode? current, string error) => value switch
    {
        null => current?.DeepClone(),
        "default" => null,
        _ => int.TryParse(value, out var number) ? number : throw new CliException(error),
    };

    private static async Task<int> SetConsistencyAsync(CliContext c)
    {
        if (!c.Has("policy") && !c.Has("threshold")) throw new CliException("Give --policy, --threshold or both.");
        var current = await c.Remote.GetAsync("api/v1/admin/embedding-hardware");
        JsonNode? policy = c.Value("policy") switch
        {
            null => current?["fallbackPolicyOwn"]?.DeepClone(),
            "default" => null,
            var value => value,
        };
        JsonNode? threshold = c.Value("threshold") switch
        {
            null => current?["consistencyThresholdOwn"]?.DeepClone(),
            "default" => null,
            var value => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
                ? number : throw new CliException("Give a threshold between 0.9 and 0.999999, or default."),
        };
        c.PrintNode(await c.Remote.PutAsync("api/v1/admin/embedding-hardware/consistency",
            new JsonObject { ["fallbackPolicy"] = policy, ["threshold"] = threshold }));
        return 0;
    }

    private static JsonObject? StrategySettings(IReadOnlyList<string> settings)
    {
        if (settings.Count == 0) return null;
        var result = new JsonObject();
        foreach (var setting in settings)
        {
            var separator = setting.IndexOf('=');
            if (separator <= 0) throw new CliException($"'{setting}' is not key=value.");
            result[setting[..separator].Trim()] = setting[(separator + 1)..];
        }
        return result;
    }
}
