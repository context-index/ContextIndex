// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The chat over the HTTP API: the caller's conversations (<c>chat ...</c>, an API key with the write scope) and the administration of chat
/// models (<c>chat models ...</c>, <c>chat settings ...</c>: the runtime of a running server, so remote only).
/// </summary>
public static class ChatCommands
{
    public static IEnumerable<CliCommand> All()
    {
        // The caller's conversations.
        yield return Api.Get("chat status", "", "Whether the chat is available and its models.", "GET /api/v1/chat/status", _ => "api/v1/chat/status");
        yield return Api.Get("chat model-states", "", "The chat models with their state (loaded, loading, queue).", "GET /api/v1/chat/models/states", _ => "api/v1/chat/models/states");
        yield return Api.Get("chat list", "", "Your conversations.", "GET /api/v1/chat/conversations", _ => "api/v1/chat/conversations",
            ["id", "title", "model", "scopeMode", "updatedAt"]);
        yield return Api.Get("chat show", "<conversation>", "A conversation with its messages.", "GET /api/v1/chat/conversations/{id}",
            c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}");
        yield return Api.Send("chat create", "", "Create a conversation.", "POST /api/v1/chat/conversations", ["chat.conversation-created"], _ => "api/v1/chat/conversations",
            ConversationBody, ConversationOptions);
        yield return Api.Send("chat update", "<conversation>", "Rename a conversation or change its model, projects and modes.", "PATCH /api/v1/chat/conversations/{id}",
            ["chat.conversation-updated"], c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}", ConversationBody, ConversationOptions);
        yield return Api.Send("chat delete", "<conversation>", "Delete a conversation.", "DELETE /api/v1/chat/conversations/{id}", ["chat.conversation-deleted"],
            c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}", confirm: c => $"Delete conversation {c.Argument(0, "conversation id")}?");
        yield return Api.Send("chat delete-all", "", "Delete all your conversations.", "DELETE /api/v1/chat/conversations", ["chat.conversations-deleted"],
            _ => "api/v1/chat/conversations", confirm: _ => "Delete ALL your conversations?");
        yield return new("chat ask", "<conversation> <question...>", "Ask a question and print the answer as it streams (--regenerate answers the last question again).",
            CliModes.Remote, [CliOption.Flag("regenerate", "Answer the last question again."), CliOption.Text("consent-message", "id", "Continue after a project-access request.")],
            "POST /api/v1/chat/conversations/{id}/messages", ["chat.question-asked"], AskAsync);
        yield return Api.Get("chat attachments list", "<conversation>", "The images and files of a conversation, waiting and sent (never their content).",
            "GET /api/v1/chat/conversations/{id}/attachments", c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/attachments",
            ["id", "name", "kind", "sizeBytes", "messageId"]);
        yield return new("chat attachments add", "<conversation> <file>", "Attach an image or a file to the next question (needs the plugin for its type).",
            CliModes.Remote, [], "POST /api/v1/chat/conversations/{id}/attachments", ["chat.attachment-added"], AttachAsync);
        yield return Api.Send("chat attachments remove", "<conversation> <attachment>", "Remove an attachment that was not sent yet.",
            "DELETE /api/v1/chat/conversations/{id}/attachments/{attachmentId}", ["chat.attachment-removed"],
            c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/attachments/{E(c.Argument(1, "attachment id"))}");
        yield return Api.Send("chat stop", "<conversation>", "Stop the running answer.", "POST /api/v1/chat/conversations/{id}/stop", ["chat.answer-stopped"],
            c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/stop");
        yield return Api.Send("chat feedback", "<conversation> <message> <up|down|clear>", "Rate an answer.", "PUT /api/v1/chat/conversations/{id}/messages/{messageId}/feedback",
            ["chat.feedback-saved"], c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/messages/{E(c.Argument(1, "message id"))}/feedback",
            c => new JsonObject { ["feedback"] = c.Argument(2, "up, down or clear") is "clear" ? null : c.Argument(2, "up, down or clear") });
        yield return Api.Send("chat consent", "<conversation> <message>", "Answer a project-access request of the chat (--allow or --decline).",
            "POST /api/v1/chat/conversations/{id}/messages/{messageId}/consent", ["chat.consent-granted", "chat.consent-declined"],
            c => $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/messages/{E(c.Argument(1, "message id"))}/consent",
            c => new JsonObject
            {
                ["allow"] = c.Has("allow") ? true : c.Has("decline") ? false : throw new CliException("Give --allow or --decline."),
                ["once"] = c.Has("once"), ["projectIds"] = new JsonArray(c.Values("project").Select(p => (JsonNode?)p).ToArray()),
            },
            [CliOption.Flag("allow", "Allow."), CliOption.Flag("decline", "Decline."), CliOption.Flag("once", "Only for this question."),
             CliOption.Text("project", "id", "The projects allowed (repeatable).", repeatable: true)]);
        yield return new("chat memory-proposal", "<conversation> <message> <accept|dismiss>", "Accept or dismiss a proposed memory entry.", CliModes.Remote, [],
            "POST /api/v1/chat/conversations/{id}/messages/{messageId}/memory-proposal, DELETE /api/v1/chat/conversations/{id}/messages/{messageId}/memory-proposal",
            ["chat.memory-proposal-accepted", "chat.memory-proposal-dismissed"], async c =>
            {
                var path = $"api/v1/chat/conversations/{E(c.Argument(0, "conversation id"))}/messages/{E(c.Argument(1, "message id"))}/memory-proposal";
                var answer = c.Argument(2, "accept or dismiss");
                var result = answer switch
                {
                    "accept" => await c.Remote.PostAsync(path),
                    "dismiss" => await c.Remote.DeleteAsync(path),
                    _ => throw new CliException("Give accept or dismiss."),
                };
                c.PrintNode(result);
                return 0;
            });
        yield return Api.Get("chat memory show", "", "The memory of a conversation (--conversation) or your own memory.", "GET /api/v1/chat/memory, GET /api/v1/chat/conversations/{id}/memory",
            MemoryPath, null, [MemoryConversation]);
        yield return Api.Send("chat memory set", "", "Change or clear a memory (--text, --file, --clear; --enabled).", "PUT /api/v1/chat/memory, PUT /api/v1/chat/conversations/{id}/memory",
            ["chat.memory-updated"], MemoryPath,
            c => new JsonObject
            {
                ["memory"] = c.Has("clear") ? "" : c.Value("file") is { } file ? File.ReadAllText(file) : c.Value("text"), ["enabled"] = c.BoolValue("enabled"),
            },
            [MemoryConversation, CliOption.Text("text", "text", "The new memory."), CliOption.Text("file", "file", "The new memory from a file."),
             CliOption.Flag("clear", "Clear the memory."), CliOption.Text("enabled", "true|false", "Use the memory.")],
            confirm: c => c.Has("clear") ? "Clear the memory?" : "Replace the memory?");
        yield return new("chat memory export", "", "Export a memory as Markdown.", CliModes.Remote, [MemoryConversation, Api.Output],
            "GET /api/v1/chat/memory.md, GET /api/v1/chat/conversations/{id}/memory.md", ["chat.memory-exported"],
            c => DownloadAsync(c, MemoryPath(c) + ".md", null));

        // Administration → AI models (chat).
        yield return Api.Get("chat models list", "", "Chat model administration: catalog, installed models, downloads, health, settings, GPU.", "GET /api/v1/admin/chat/models",
            _ => "api/v1/admin/chat/models");
        yield return Api.Get("chat models health", "", "Health of the chat runtime and its endpoints.", "GET /api/v1/admin/chat/health", _ => "api/v1/admin/chat/health");
        yield return Api.Get("chat models runtime", "", "The runtime: loaded models, placement, queues and recent events.", "GET /api/v1/admin/chat/runtime", _ => "api/v1/admin/chat/runtime");
        yield return Api.Get("chat models events", "", "The stored model events (loads, unloads, failures, placement), newest first.", "GET /api/v1/admin/chat/model-events",
            c => RemoteApi.Query("api/v1/admin/chat/model-events", ("model", c.Value("model")), ("kind", c.Value("kind")), ("from", c.Value("from")), ("to", c.Value("to")),
                ("page", c.IntValue("page")), ("pageSize", c.IntValue("limit"))),
            ["id", "model", "event.kind", "event.at", "event.message"],
            [CliOption.Text("model", "model", "One model."), CliOption.Text("kind", "kind", "One kind."), CliOption.Text("from", "time", "From (ISO 8601)."),
             CliOption.Text("to", "time", "To (ISO 8601)."), CliOption.Text("page", "n", "The page."), CliOption.Text("limit", "n", "Per page (default 50).")]);
        yield return Api.Get("chat models search", "<query>", "Search Hugging Face for GGUF chat models (the server contacts Hugging Face).", "GET /api/v1/admin/chat/huggingface/models",
            c => RemoteApi.Query("api/v1/admin/chat/huggingface/models", ("q", string.Join(' ', c.Arguments)), ("sort", c.Value("sort")), ("minParams", c.Value("min-params")),
                ("maxParams", c.Value("max-params")), ("quantization", c.Value("quantization")), ("fitsInMemory", c.Has("fits") ? true : null),
                ("permissiveOnly", c.Has("permissive-only") ? true : null), ("language", c.Value("language"))), null,
            [CliOption.Text("sort", "order", "downloads, likes or updated."), CliOption.Text("min-params", "billions", "At least."), CliOption.Text("max-params", "billions", "At most."),
             CliOption.Text("quantization", "q", "e.g. Q4_K_M."), CliOption.Flag("fits", "Only models that fit in memory."), CliOption.Flag("permissive-only", "Only permissive licenses."),
             CliOption.Text("language", "code", "A language.")]);
        yield return Api.Get("chat models repo", "<repository>", "A Hugging Face repository: GGUF files, sizes, license.", "GET /api/v1/admin/chat/huggingface/repository",
            c => RemoteApi.Query("api/v1/admin/chat/huggingface/repository", ("repository", c.Argument(0, "repository")), ("revision", c.Value("revision"))), null,
            [CliOption.Text("revision", "commit", "A commit or branch.")]);
        yield return Api.Send("chat models resolve", "", "Resolve a model (catalog id, repository and file, or URL) to its commit, size and license. Downloads nothing.",
            "POST /api/v1/admin/chat/downloads/resolve", [], _ => "api/v1/admin/chat/downloads/resolve", DownloadBody, DownloadOptions);
        yield return Api.Send("chat models download", "", "Download a chat model (catalog id, repository and file, or URL); needs --accept-license.",
            "POST /api/v1/admin/chat/downloads", ["chat.model-license-accepted", "chat.model-download-started", "chat.model-installed"], _ => "api/v1/admin/chat/downloads",
            DownloadBody, DownloadOptions);
        yield return Api.Get("chat models downloads", "", "Running and paused chat model downloads.", "GET /api/v1/admin/chat/downloads", _ => "api/v1/admin/chat/downloads");
        yield return Api.Send("chat models cancel", "<model>", "Cancel a chat model download (--discard deletes the partial file).", "DELETE /api/v1/admin/chat/downloads/{modelId}",
            ["chat.model-download-cancelled", "chat.model-download-discarded"],
            c => RemoteApi.Query($"api/v1/admin/chat/downloads/{E(c.Argument(0, "model id"))}", ("discard", c.Has("discard") ? true : null)),
            options: [CliOption.Flag("discard", "Delete the partial file.")]);
        yield return Api.Send("chat models delete", "<model>", "Delete an installed chat model.", "DELETE /api/v1/admin/chat/models/{modelId}", ["chat.model-deleted"],
            c => $"api/v1/admin/chat/models/{E(c.Argument(0, "model id"))}", confirm: c => $"Delete the chat model {c.Argument(0, "model id")}?");
        yield return Api.Send("chat models verify", "<model>", "Verify an installed chat model file.", "POST /api/v1/admin/chat/models/{modelId}/verify", ["chat.model-verified"],
            c => $"api/v1/admin/chat/models/{E(c.Argument(0, "model id"))}/verify");
        yield return Api.Send("chat models load", "<model>", "Load a chat model.", "POST /api/v1/admin/chat/runtime/load", ["chat.model-loaded"], _ => "api/v1/admin/chat/runtime/load",
            c => new JsonObject { ["model"] = c.Argument(0, "model id") });
        yield return Api.Send("chat models reload", "<model>", "Reload a chat model (e.g. after a device change).", "POST /api/v1/admin/chat/runtime/reload", ["chat.model-reloaded"],
            _ => "api/v1/admin/chat/runtime/reload", c => new JsonObject { ["model"] = c.Argument(0, "model id") });
        yield return Api.Send("chat models eject", "<model>", "Unload a chat model after its running answers (--force: now).", "POST /api/v1/admin/chat/runtime/eject",
            ["chat.model-eject-requested", "chat.model-unloaded"], _ => "api/v1/admin/chat/runtime/eject",
            c => new JsonObject { ["model"] = c.Argument(0, "model id"), ["force"] = c.Has("force") }, [CliOption.Flag("force", "Stop running answers and unload now.")],
            confirm: c => c.Has("force") ? $"Stop the running answers and unload {c.Argument(0, "model id")} now?" : $"Unload {c.Argument(0, "model id")}?");
        yield return Api.Send("chat models cancel-load", "<model>", "Cancel a chat model's load in progress (it stops, its memory is released, it stays not loaded).",
            "POST /api/v1/admin/chat/runtime/cancel-load", ["chat.model-load-cancelled"], _ => "api/v1/admin/chat/runtime/cancel-load",
            c => new JsonObject { ["model"] = c.Argument(0, "model id") });
        yield return Api.Send("chat models unload-all", "", "Unload every chat model.", "POST /api/v1/admin/chat/runtime/unload", ["chat.model-unloaded"],
            _ => "api/v1/admin/chat/runtime/unload");
        yield return Api.Send("chat models device", "<model> <device>", "Pin a chat model to a device (auto, cpu or gpu:<id>).", "PUT /api/v1/admin/chat/models/{model}/device",
            ["chat.model-device-pinned", "chat.settings-changed"], c => $"api/v1/admin/chat/models/{E(c.Argument(0, "model id"))}/device",
            c => new JsonObject { ["device"] = c.Argument(1, "device") is "auto" ? null : c.Argument(1, "device") });
        yield return Api.Send("chat models gpu-retry", "", "Retry the GPU after a failure.", "POST /api/v1/admin/chat/gpu/retry", ["chat.gpu-retried"], _ => "api/v1/admin/chat/gpu/retry");
        yield return new("chat settings show", "", "The chat settings (models, generation, runtime, placement, endpoints, web search).", CliModes.Remote, [],
            "GET /api/v1/admin/chat/models", [], async c => { c.PrintNode((await c.Remote.GetAsync("api/v1/admin/chat/models"))?["settings"]); return 0; });
        yield return new("chat settings set", "", "Change chat settings (--set name=value or --file); consents as flags, like the dialogs; turning on or " +
            "shortening the automatic deletion of conversations (retentionDays) asks once more.", CliModes.Remote,
            [.. SetOptions, CliOption.Flag("consent-remote-endpoints", "Consent to send questions and excerpts to model endpoints on other machines."),
             CliOption.Flag("consent-private-network-http", "Consent to send questions, excerpts and the API key unencrypted (plain HTTP) to model endpoints in the private network."),
             CliOption.Flag("consent-web-search", "Consent to send questions to the web search provider.")],
            "PUT /api/v1/admin/chat/settings", ["chat.settings-changed", "chat.remote-endpoints-consented", "chat.private-network-http-consented", "chat.web-search-consented"],
            SettingsSetAsync);
        yield return Api.Get("chat secrets list", "", "Which chat secrets are stored (never their values).", "GET /api/v1/admin/chat/secrets", _ => "api/v1/admin/chat/secrets");
        yield return Api.Send("chat secrets set", "<name>", "Store a chat secret (huggingface-token or openai-api-key; value: prompt or CONTEXTINDEX_SECRET).",
            "PUT /api/v1/admin/chat/secrets/{name}", ["chat.secret-stored"], c => $"api/v1/admin/chat/secrets/{E(c.Argument(0, "secret name"))}",
            c => new JsonObject { ["value"] = c.ReadSecret("Secret value: ", "CONTEXTINDEX_SECRET") });
        yield return Api.Send("chat secrets remove", "<name>", "Remove a chat secret.", "DELETE /api/v1/admin/chat/secrets/{name}", ["chat.secret-removed"],
            c => $"api/v1/admin/chat/secrets/{E(c.Argument(0, "secret name"))}", confirm: c => $"Remove the secret {c.Argument(0, "secret name")}?");
        yield return Api.Send("chat web-search-test", "", "Test the web search provider.", "POST /api/v1/admin/chat/web-search/test", ["chat.web-search-tested"],
            _ => "api/v1/admin/chat/web-search/test");
        yield return Api.Get("chat analytics", "", "Chat analytics of all users (questions, models, latency, feedback).", "GET /api/v1/admin/chat/analytics",
            c => RemoteApi.Query("api/v1/admin/chat/analytics", ("from", c.Value("from")), ("to", c.Value("to"))), null,
            [CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601).")]);
        yield return new("chat analytics-export", "", "Export the chat analytics as CSV.", CliModes.Remote,
            [CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601)."), Api.Output], "GET /api/v1/admin/chat/analytics.csv",
            ["chat.analytics-exported"], c => DownloadAsync(c, RemoteApi.Query("api/v1/admin/chat/analytics.csv", ("from", c.Value("from")), ("to", c.Value("to"))),
                "contextindex-chat-analytics.csv"));
    }

    private static readonly CliOption MemoryConversation = CliOption.Text("conversation", "id", "The memory of this conversation (default: your own memory).");

    private static string MemoryPath(CliContext c) =>
        c.Value("conversation") is { } id ? $"api/v1/chat/conversations/{E(id)}/memory" : "api/v1/chat/memory";

    private static readonly CliOption[] ConversationOptions =
    [
        CliOption.Text("title", "text", "The title."), CliOption.Text("model", "model", "The chat model."),
        CliOption.Text("scope", "mode", "Which projects it searches: all, selected or none."), CliOption.Text("project", "id", "A project it searches (repeatable).", repeatable: true),
        CliOption.Text("project-search", "true|false", "Search the projects."), CliOption.Text("web-search", "true|false", "Search the web."),
        CliOption.Text("documentation-only", "true|false", "Answer from the ContextIndex documentation only."),
        CliOption.Text("show-reasoning", "true|false", "Show the model's reasoning."),
    ];

    private static JsonNode ConversationBody(CliContext c) => Body(c, ("title", "title", OptionKind.Text), ("model", "model", OptionKind.Text),
        ("scopeMode", "scope", OptionKind.Text), ("projectIds", "project", OptionKind.List), ("projectSearch", "project-search", OptionKind.Bool),
        ("webSearch", "web-search", OptionKind.Bool), ("documentationOnly", "documentation-only", OptionKind.Bool),
        ("showReasoning", "show-reasoning", OptionKind.Bool));

    private static readonly CliOption[] DownloadOptions =
    [
        CliOption.Text("catalog", "id", "A model of the catalog."), CliOption.Text("repository", "repo", "A Hugging Face repository."),
        CliOption.Text("file", "name", "The GGUF file in the repository."), CliOption.Text("revision", "commit", "The commit."), CliOption.Text("url", "url", "A direct URL."),
        CliOption.Flag("accept-license", "Accept the model's license (audited)."),
    ];

    private static JsonNode DownloadBody(CliContext c) => new JsonObject
    {
        ["catalogId"] = c.Value("catalog"), ["repository"] = c.Value("repository"), ["fileName"] = c.Value("file"), ["revision"] = c.Value("revision"), ["url"] = c.Value("url"),
        ["licenseAccepted"] = c.Has("accept-license"),
    };

    /// <summary>Streams an answer: token events are printed as they come, the end and errors on their own line (--json: one event per line).</summary>
    /// <summary>
    /// <c>chat settings set</c>: the consents of the dialogs as flags, and the second confirmation of the page when the change turns on the
    /// automatic deletion of conversations or shortens it (asked, or <c>--yes</c>).
    /// </summary>
    private static Task<int> SettingsSetAsync(CliContext c)
    {
        var before = 0;
        return AccountCommands.SetAsync<Modules.Chat.ChatSettings>(c, "api/v1/admin/chat/models", n =>
        {
            var settings = n?["settings"];
            before = settings?["retentionDays"]?.GetValue<int>() ?? 0;
            return settings;
        }, "api/v1/admin/chat/settings", wrap: next =>
        {
            var after = next["retentionDays"]?.GetValue<int>() ?? 0;
            var confirmCleanup = after > 0 && (before <= 0 || after < before);
            if (confirmCleanup)
                c.Confirm($"Conversations without activity for {after} days will be deleted permanently every day, with their messages and memory notes. Continue?");
            return new JsonObject
            {
                ["settings"] = next.DeepClone(), ["remoteEndpointsConsent"] = c.Has("consent-remote-endpoints"),
                ["privateNetworkHttpConsent"] = c.Has("consent-private-network-http"), ["webSearchConsent"] = c.Has("consent-web-search"),
                ["confirmConversationCleanup"] = confirmCleanup,
            };
        });
    }

    private static async Task<int> AttachAsync(CliContext c)
    {
        var conversation = c.Argument(0, "conversation id");
        var path = c.Argument(1, "file");
        if (!File.Exists(path)) throw new CliException($"{path} does not exist.");
        using var form = new MultipartFormDataContent { { new StreamContent(File.OpenRead(path)), "file", Path.GetFileName(path) } };
        using var response = await c.Remote.SendRawAsync(HttpMethod.Post, $"api/v1/chat/conversations/{E(conversation)}/attachments", form);
        c.PrintNode(JsonNode.Parse(await response.Content.ReadAsStringAsync()));
        return 0;
    }

    private static async Task<int> AskAsync(CliContext c)
    {
        var conversation = c.Argument(0, "conversation id");
        var question = string.Join(' ', c.Arguments.Skip(1));
        if (question.Length == 0 && !c.Has("regenerate")) throw new CliException("Missing the question. Usage: " + c.Command.Usage);
        var body = new JsonObject
        {
            ["question"] = question, ["regenerate"] = c.Has("regenerate"),
            ["consentMessageId"] = c.Value("consent-message") is { } consent && long.TryParse(consent, out var id) ? id : null,
        };
        using var response = await c.Remote.SendRawAsync(HttpMethod.Post, $"api/v1/chat/conversations/{E(conversation)}/messages",
            new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"));
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        var exit = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;
            var data = line["data: ".Length..];
            if (c.Json) { c.Out.WriteLine(data); continue; }
            var item = JsonNode.Parse(data);
            switch (item?["type"]?.GetValue<string>())
            {
                case "token":
                    c.Out.Write(item["text"]?.GetValue<string>());
                    break;
                case "error":
                    c.Error.WriteLine("\nerror: " + (item["message"] ?? item["error"] ?? item["text"])?.ToJsonString().Trim('"'));
                    exit = CliExitCodes.Negative;
                    break;
                case "consent":
                    c.Error.WriteLine($"\nThe chat asks to search more projects (message {item["messageId"]}): contextindex chat consent {conversation} <message> --allow|--decline");
                    break;
                case "done" or "completed":
                    c.Out.WriteLine();
                    break;
            }
        }
        return exit;
    }
}
