// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// An in-memory implementation of the agent protocol (<c>/api/agent/v1</c>) as an <see cref="HttpMessageHandler"/>, for testing the agent
/// without the server endpoints (P1-04/P1-05): enrollment codes, device tokens with rotation and revocation, sources, sessions with full
/// manifests and deltas, a content-addressed store fed by packs and resumable uploads, commits with optimistic concurrency. Faults can be
/// injected per request.
/// </summary>
internal sealed partial class FakeAgentServer : HttpMessageHandler
{
    private static readonly ClientAgentJsonContext Json = ClientAgentJsonContext.Default;
    private readonly object gate = new();

    public const string ValidCode = "ABCD-EFGH-JKMN";

    public Guid DeviceId { get; } = Guid.NewGuid();
    public string? Token { get; private set; }
    public string? PreviousToken { get; private set; }
    public bool Revoked { get; set; }
    public bool Offline { get; set; }
    public bool RotateOnNextHello { get; set; }
    public List<string> ConfirmedPrefixes { get; } = [];
    public string AccountName { get; set; } = "Jane Doe";

    // Browser connect (P2-04): the user code shown, the polls answered "pending" before the outcome, and the outcome.
    public const string ConnectUserCode = "WXYZ-2345";
    public AgentConnectStartRequest? ConnectStarted { get; private set; }
    public int ConnectPendingPolls { get; set; } = 2;
    public string ConnectOutcome { get; set; } = AgentConnectStatuses.Approved;
    public int ConnectPolls { get; private set; }

    public ConcurrentDictionary<string, byte[]> Blobs { get; } = new(StringComparer.Ordinal);
    public Dictionary<Guid, Source> Sources { get; } = [];
    public Dictionary<Guid, Session> Sessions { get; } = [];
    public Dictionary<Guid, Upload> Uploads { get; } = [];

    /// <summary>Every request as "METHOD /path".</summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    /// <summary>The handshake requests received, in order.</summary>
    public ConcurrentQueue<AgentHelloRequest> Hellos { get; } = new();

    /// <summary>Uploaded part numbers per upload, in order.</summary>
    public ConcurrentQueue<(Guid Upload, int Part)> PartsReceived { get; } = new();

    public int PacksReceived;
    public long PackBytesReceived;

    /// <summary>Returns a response instead of the normal handling (null: handle normally). Called for every request.</summary>
    public Func<HttpRequestMessage, string, HttpResponseMessage?>? Intercept { get; set; }

    public ClientSyncRules Rules { get; set; } = new()
    {
        Selection = new FileSelectionSettings
        {
            DocumentationExtensions = [".md", ".txt"],
            CodeExtensions = [".cs", ".json"],
            GlobalExcludePatterns = ["bin/", "obj/"],
        },
        ExtraExcludePatterns = ["*.generated.cs"],
        SecretScan = SecretScanModes.Skip,
    };

    public ClientSyncLimits Limits { get; set; } = new()
    {
        MaxFileBytes = 4 * 1024 * 1024, MaxFilesPerSource = 10_000, MaxSourcesPerUser = 10, LargeFileThreshold = 64 * 1024, PartBytes = 16 * 1024,
        MaxPackBytes = 256 * 1024,
    };

    /// <summary>Page size of the missing hashes (small values test the paging).</summary>
    public int MissingPageSize { get; set; } = 10_000;

    /// <summary>The <c>gitBase</c> values of the last manifest or changes request (git-aware sync).</summary>
    public List<string> GitBases { get; private set; } = [];

    /// <summary>Contents of the company repository (by hash) the fake takes instead of asking for them when a request names a git base.</summary>
    public Dictionary<string, byte[]> CompanyRepository { get; } = new(StringComparer.Ordinal);

    /// <summary>Paths rejected in manifests and changes with reason <c>excluded</c>.</summary>
    public HashSet<string> RejectPaths { get; } = new(StringComparer.Ordinal);

    public sealed class Source
    {
        public required Guid Id { get; init; }
        public required Guid RootId { get; init; }
        public required string ProjectId { get; init; }
        public required string DisplayName { get; init; }
        public string? GitRemote { get; init; }
        public Guid ActiveDevice { get; set; }
        public long Generation { get; set; }
        public string State { get; set; } = ClientSourceStates.Active;
        public Dictionary<string, ClientManifestEntry> Manifest { get; set; } = new(StringComparer.Ordinal);
        public int Commits { get; set; }
    }

    public sealed class Session
    {
        public required Guid Id { get; init; }
        public required Guid SourceId { get; init; }
        public required long BaseGeneration { get; init; }
        public required ClientSyncMode Mode { get; init; }
        public Dictionary<string, ClientManifestEntry>? Staged { get; set; }
        public List<string> Missing { get; set; } = [];
        public List<ClientChangeEntry> Changes { get; } = [];
        public bool Open { get; set; } = true;
    }

    public sealed class Upload
    {
        public required Guid Id { get; init; }
        public required string Hash { get; init; }
        public required long Size { get; init; }
        public Dictionary<int, byte[]> Parts { get; } = [];
    }

    /// <summary>A client of this server (for tests that use the library directly).</summary>
    public HttpClient CreateClient() => new(this, disposeHandler: false) { BaseAddress = new Uri("https://agent.test/") };

    /// <summary>Adds a source owned by another device (for takeover tests).</summary>
    public Source AddForeignSource(string name)
    {
        var source = new Source { Id = Guid.NewGuid(), RootId = Guid.NewGuid(), ProjectId = "u-" + RandomId(), DisplayName = name, ActiveDevice = Guid.NewGuid() };
        lock (gate) Sources[source.Id] = source;
        return source;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Offline) throw new HttpRequestException("No such host is known. (agent.test:443)");
        var path = request.RequestUri!.AbsolutePath;
        Requests.Enqueue(request.Method.Method + " " + path);
        if (Intercept?.Invoke(request, path) is { } intercepted) return intercepted;
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        if (request.Content?.Headers.ContentEncoding.Contains("br") == true) body = Decompress(body);
        lock (gate)
        {
            try
            {
                return Handle(request, path, body);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return Problem(HttpStatusCode.BadRequest, ex.Message, null);
            }
        }
    }

    private HttpResponseMessage Handle(HttpRequestMessage request, string path, byte[] body)
    {
        const string b = ClientAgentProtocol.BasePath;
        var method = request.Method.Method;
        if (method == "POST" && path == b + "/enroll")
        {
            var enroll = JsonSerializer.Deserialize(body, Json.AgentEnrollRequest)!;
            if (enroll.Code != ValidCode || Token is not null && !Revoked) return Problem(HttpStatusCode.BadRequest, "The code is invalid.", ClientAgentErrorCodes.InvalidCode);
            Token = NewToken();
            Revoked = false;
            return Ok(new AgentEnrollResponse(DeviceId, Token, AccountName, DateTimeOffset.UtcNow), Json.AgentEnrollResponse);
        }
        if (method == "POST" && path == b + ClientAgentProtocol.Routes.Connect)
        {
            ConnectStarted = JsonSerializer.Deserialize(body, Json.AgentConnectStartRequest)!;
            const string page = "https://agent.test" + ClientAgentProtocol.ConnectPagePath;
            return Ok(new AgentConnectStartResponse("device-code", ConnectUserCode, page, page + "?code=" + ConnectUserCode, DateTimeOffset.UtcNow.AddMinutes(15), 5),
                Json.AgentConnectStartResponse);
        }
        if (method == "POST" && path == b + ClientAgentProtocol.Routes.ConnectPoll)
        {
            var poll = JsonSerializer.Deserialize(body, Json.AgentConnectPollRequest)!;
            if (poll.DeviceCode != "device-code") return Problem(HttpStatusCode.BadRequest, "Unknown request.", ClientAgentErrorCodes.InvalidCode);
            ConnectPolls++;
            if (ConnectPolls <= ConnectPendingPolls) return Ok(new AgentConnectPollResponse(AgentConnectStatuses.Pending, 5), Json.AgentConnectPollResponse);
            if (ConnectOutcome != AgentConnectStatuses.Approved || Token is not null) return Ok(new AgentConnectPollResponse(ConnectOutcome, 5), Json.AgentConnectPollResponse);
            Token = NewToken();
            return Ok(new AgentConnectPollResponse(AgentConnectStatuses.Approved, 5, new AgentEnrollResponse(DeviceId, Token, AccountName, DateTimeOffset.UtcNow)),
                Json.AgentConnectPollResponse);
        }
        // Every other endpoint needs the device token.
        var bearer = request.Headers.Authorization?.Parameter;
        if (Revoked || bearer is null || (bearer != Token && bearer != PreviousToken)) return Problem(HttpStatusCode.Unauthorized, "Unauthorized", ClientAgentErrorCodes.DeviceRevoked);

        if (method == "POST" && path == b + "/hello")
        {
            Hellos.Enqueue(JsonSerializer.Deserialize(body, Json.AgentHelloRequest)!);
            AgentTokenRotation? rotation = null;
            if (RotateOnNextHello)
            {
                RotateOnNextHello = false;
                PreviousToken = Token;
                Token = NewToken();
                rotation = new AgentTokenRotation(Token, DateTimeOffset.UtcNow.AddHours(24));
            }
            return Ok(new AgentHelloResponse
            {
                DeviceId = DeviceId, AccountName = AccountName, ServerTime = DateTimeOffset.UtcNow, Rules = Rules, Limits = Limits,
                Quota = new ClientQuota(Blobs.Values.Sum(v => (long)v.Length), 5L << 30), Sources = [.. Sources.Values.Select(Info)], RotateToken = rotation,
            }, Json.AgentHelloResponse);
        }
        if (method == "POST" && path == b + "/token/confirm")
        {
            var confirm = JsonSerializer.Deserialize(body, Json.AgentTokenConfirmRequest)!;
            if (bearer != Token) return Problem(HttpStatusCode.Unauthorized, "Confirm with the new token.", null);
            ConfirmedPrefixes.Add(confirm.TokenPrefix);
            PreviousToken = null;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
        if (method == "POST" && path == b + "/logout")
        {
            Revoked = true;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
        if (path == b + "/sources")
        {
            if (method == "GET") return Ok<IReadOnlyList<ClientSourceInfo>>([.. Sources.Values.Select(Info)], Json.IReadOnlyListClientSourceInfo);
            var create = JsonSerializer.Deserialize(body, Json.CreateClientSourceRequest)!;
            var source = new Source
            {
                Id = Guid.NewGuid(), RootId = create.RootId, ProjectId = create.ExistingProjectId ?? "u-" + RandomId(), DisplayName = create.ProjectName is { } projectName ? projectName : create.DisplayName,
                GitRemote = create.GitRemote, ActiveDevice = DeviceId,
            };
            Sources[source.Id] = source;
            return Ok(Info(source), Json.ClientSourceInfo, HttpStatusCode.Created);
        }
        if (Match(SourceRoute(), path) is { } sourceMatch)
        {
            var source = Sources[Guid.Parse(sourceMatch.Groups["id"].Value)];
            switch (sourceMatch.Groups["rest"].Value)
            {
                case "" when method == "DELETE":
                    Sources.Remove(source.Id);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case "/takeover":
                    source.ActiveDevice = DeviceId;
                    return Ok(Info(source), Json.ClientSourceInfo);
                case "/status":
                    return Ok(new ClientSourceStatus { SourceId = source.Id, Generation = source.Generation, RunState = "succeeded", FilesIndexed = source.Manifest.Count },
                        Json.ClientSourceStatus);
                case "/sessions":
                    if (source.ActiveDevice != DeviceId) return Problem(HttpStatusCode.Conflict, "Taken over.", ClientAgentErrorCodes.SourceTakenOver);
                    if (Sessions.Values.Any(s => s.SourceId == source.Id && s.Open)) return Problem(HttpStatusCode.Conflict, "A session is open.", ClientAgentErrorCodes.SessionOpen);
                    var open = JsonSerializer.Deserialize(body, Json.OpenClientSyncSessionRequest)!;
                    var session = new Session { Id = Guid.NewGuid(), SourceId = source.Id, BaseGeneration = open.BaseGeneration, Mode = open.Mode };
                    Sessions[session.Id] = session;
                    return Ok(new ClientSyncSessionInfo(session.Id, source.Id, open.BaseGeneration, open.Mode, DateTimeOffset.UtcNow.AddHours(24)), Json.ClientSyncSessionInfo,
                        HttpStatusCode.Created);
            }
        }
        if (Match(SessionRoute(), path) is { } sessionMatch)
        {
            if (!Sessions.TryGetValue(Guid.Parse(sessionMatch.Groups["id"].Value), out var session) || !session.Open)
                return Problem(HttpStatusCode.NotFound, "No such session.", ClientAgentErrorCodes.SessionExpired);
            var source = Sources[session.SourceId];
            switch (sessionMatch.Groups["rest"].Value)
            {
                case "" when method == "DELETE":
                    session.Open = false;
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case "/manifest":
                {
                    GitBases = GitBaseValues(request);
                    var entries = Lines(body, Json.ClientManifestEntry);
                    var rejected = entries.Where(e => RejectPaths.Contains(e.Path) || !ClientPath.IsValid(e.Path)).Select(e => new ClientRejectedEntry(e.Path, ClientRejectionReasons.Excluded)).ToList();
                    session.Staged = entries.Where(e => rejected.All(r => r.Path != e.Path)).ToDictionary(e => e.Path, StringComparer.Ordinal);
                    return MissingPage(session, rejected);
                }
                case "/changes":
                {
                    GitBases = GitBaseValues(request);
                    var changes = Lines(body, Json.ClientChangeEntry);
                    session.Changes.AddRange(changes);
                    var staged = new Dictionary<string, ClientManifestEntry>(source.Manifest, StringComparer.Ordinal);
                    var rejected = new List<ClientRejectedEntry>();
                    foreach (var change in changes)
                    {
                        if (RejectPaths.Contains(change.Path))
                        {
                            rejected.Add(new ClientRejectedEntry(change.Path, ClientRejectionReasons.Excluded));
                            continue;
                        }
                        switch (change.Operation)
                        {
                            case ClientChangeOperation.Delete: staged.Remove(change.Path); break;
                            case ClientChangeOperation.Rename:
                                staged.Remove(change.From!);
                                staged[change.Path] = new ClientManifestEntry(change.Path, change.Hash!, change.Size ?? 0, change.Modified ?? 0);
                                break;
                            default: staged[change.Path] = new ClientManifestEntry(change.Path, change.Hash!, change.Size ?? 0, change.Modified ?? 0); break;
                        }
                    }
                    session.Staged = staged;
                    return MissingPage(session, rejected);
                }
                case "/missing":
                {
                    var page = int.Parse(System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["page"]!, System.Globalization.CultureInfo.InvariantCulture);
                    return Page(session, page, []);
                }
                case "/commit":
                {
                    var missing = session.Staged!.Values.Select(e => e.Hash).Distinct().Where(h => !Blobs.ContainsKey(h)).ToList();
                    if (missing.Count > 0)
                        return Problem(HttpStatusCode.Conflict, "Blobs are missing.", ClientAgentErrorCodes.MissingBlobs, new JsonArray([.. missing.Select(m => (JsonNode)JsonValue.Create(m))]));
                    if (source.Generation != session.BaseGeneration) return Problem(HttpStatusCode.Conflict, "Generation conflict.", ClientAgentErrorCodes.GenerationConflict);
                    var before = source.Manifest;
                    source.Manifest = session.Staged;
                    source.Generation++;
                    source.Commits++;
                    source.State = ClientSourceStates.Active;
                    session.Open = false;
                    return Ok(new ClientCommitResult
                    {
                        Generation = source.Generation,
                        Added = source.Manifest.Keys.Count(k => !before.ContainsKey(k)),
                        Changed = source.Manifest.Count(e => before.TryGetValue(e.Key, out var old) && old.Hash != e.Value.Hash),
                        Deleted = before.Keys.Count(k => !source.Manifest.ContainsKey(k)),
                        Renamed = session.Changes.Count(c => c.Operation == ClientChangeOperation.Rename),
                    }, Json.ClientCommitResult);
                }
            }
        }
        if (method == "POST" && path == b + "/blobs/packs")
        {
            PacksReceived++;
            PackBytesReceived += body.Length;
            var stored = new List<string>();
            var invalid = new List<string>();
            for (var offset = 0; offset < body.Length;)
            {
                var hash = Convert.ToHexStringLower(body.AsSpan(offset, PackFrame.HashBytes));
                var length = (int)BinaryPrimitives.ReadUInt64BigEndian(body.AsSpan(offset + PackFrame.HashBytes, PackFrame.LengthBytes));
                var content = body.AsSpan(offset + PackFrame.HeaderBytes, length).ToArray();
                offset += PackFrame.HeaderBytes + length;
                if (Convert.ToHexStringLower(SHA256.HashData(content)) != hash) invalid.Add(hash);
                else
                {
                    Blobs[hash] = content;
                    stored.Add(hash);
                }
            }
            return Ok(new ClientPackResult { Stored = stored, Invalid = invalid }, Json.ClientPackResult);
        }
        if (method == "POST" && path == b + "/blobs/uploads")
        {
            var start = JsonSerializer.Deserialize(body, Json.StartClientUploadRequest)!;
            var upload = new Upload { Id = Guid.NewGuid(), Hash = start.Hash, Size = start.Size };
            Uploads[upload.Id] = upload;
            return Ok(new ClientUploadInfo(upload.Id, Limits.PartBytes, []), Json.ClientUploadInfo, HttpStatusCode.Created);
        }
        if (Match(UploadRoute(), path) is { } uploadMatch)
        {
            if (!Uploads.TryGetValue(Guid.Parse(uploadMatch.Groups["id"].Value), out var upload)) return Problem(HttpStatusCode.NotFound, "No such upload.", null);
            var rest = uploadMatch.Groups["rest"].Value;
            if (method == "GET" && rest == "") return Ok(new ClientUploadInfo(upload.Id, Limits.PartBytes, [.. upload.Parts.Keys.Order()]), Json.ClientUploadInfo);
            if (method == "PUT" && rest.StartsWith("/parts/", StringComparison.Ordinal))
            {
                var part = int.Parse(rest["/parts/".Length..], System.Globalization.CultureInfo.InvariantCulture);
                upload.Parts[part] = body;
                PartsReceived.Enqueue((upload.Id, part));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (method == "POST" && rest == "/complete")
            {
                var content = upload.Parts.OrderBy(p => p.Key).SelectMany(p => p.Value).ToArray();
                if (Convert.ToHexStringLower(SHA256.HashData(content)) != upload.Hash) return Problem(HttpStatusCode.Conflict, "Hash mismatch.", null);
                Blobs[upload.Hash] = content;
                Uploads.Remove(upload.Id);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
        }
        return Problem(HttpStatusCode.NotFound, $"No route {method} {path}.", null);
    }

    private HttpResponseMessage MissingPage(Session session, List<ClientRejectedEntry> rejected)
    {
        var seeded = 0;
        if (GitBases.Count > 0)
            foreach (var hash in session.Staged!.Values.Select(e => e.Hash).Distinct().Where(h => !Blobs.ContainsKey(h) && CompanyRepository.ContainsKey(h)).ToList())
            {
                Blobs[hash] = CompanyRepository[hash];
                seeded++;
            }
        session.Missing = session.Staged!.Values.Select(e => e.Hash).Distinct().Where(h => !Blobs.ContainsKey(h)).Order(StringComparer.Ordinal).ToList();
        return Page(session, 0, rejected, seeded);
    }

    private static List<string> GitBaseValues(HttpRequestMessage request) =>
        [.. (request.RequestUri!.Query.TrimStart('?')).Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.StartsWith(ClientAgentProtocol.GitBaseParameter + "=", StringComparison.Ordinal))
            .Select(p => Uri.UnescapeDataString(p[(ClientAgentProtocol.GitBaseParameter.Length + 1)..]))];

    private HttpResponseMessage Page(Session session, int page, List<ClientRejectedEntry> rejected, int seeded = 0)
    {
        var slice = session.Missing.Skip(page * MissingPageSize).Take(MissingPageSize).ToList();
        var more = (page + 1) * MissingPageSize < session.Missing.Count;
        return Ok(new ClientManifestResult
        {
            Missing = slice, MissingCount = session.Missing.Count, NextPage = more ? (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            Rejected = rejected, Seeded = seeded,
        }, Json.ClientManifestResult);
    }

    private ClientSourceInfo Info(Source source) => new()
    {
        SourceId = source.Id, ProjectId = source.ProjectId, DisplayName = source.DisplayName, RootId = source.RootId, Generation = source.Generation,
        ActiveDeviceId = source.ActiveDevice, State = source.State, Kind = source.Manifest.Count > 0 ? SourceKind.Mixed : null, FileCount = source.Manifest.Count,
    };

    private static List<T> Lines<T>(byte[] body, JsonTypeInfo<T> type) =>
        Encoding.UTF8.GetString(body).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonSerializer.Deserialize(l, type)!).ToList();

    private static byte[] Decompress(byte[] body)
    {
        using var input = new BrotliStream(new MemoryStream(body), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    public static HttpResponseMessage Ok<T>(T value, JsonTypeInfo<T> type, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, type)) { Headers = { ContentType = new("application/json") } },
        Headers = { Date = DateTimeOffset.UtcNow },
    };

    public static HttpResponseMessage Problem(HttpStatusCode status, string detail, string? code, JsonNode? missing = null)
    {
        var problem = new JsonObject { ["title"] = status.ToString(), ["status"] = (int)status, ["detail"] = detail };
        if (code is not null) problem["code"] = code;
        if (missing is not null) problem["missing"] = missing;
        return new HttpResponseMessage(status) { Content = new StringContent(problem.ToJsonString(), Encoding.UTF8, "application/problem+json") };
    }

    private static Match? Match(Regex regex, string path) => regex.Match(path) is { Success: true } m ? m : null;

    [GeneratedRegex(@"^/api/agent/v1/sources/(?<id>[0-9a-f-]{36})(?<rest>/[a-z]+)?$")]
    private static partial Regex SourceRoute();

    [GeneratedRegex(@"^/api/agent/v1/sessions/(?<id>[0-9a-f-]{36})(?<rest>/[a-z]+)?$")]
    private static partial Regex SessionRoute();

    [GeneratedRegex(@"^/api/agent/v1/blobs/uploads/(?<id>[0-9a-f-]{36})(?<rest>/complete|/parts/\d+)?$")]
    private static partial Regex UploadRoute();

    private static string NewToken() => ClientAgentProtocol.DeviceTokenPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string RandomId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5));
}
