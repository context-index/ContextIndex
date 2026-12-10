// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextIndex.IntegrationTests.ClientSync;

/// <summary>
/// Authenticates test device tokens (<c>Bearer cid_test.&lt;device id&gt;</c>) as the device's owner with the device principal's claims (auth
/// method <c>device</c>, the device id), like the device token handler does for real tokens. A revoked device is still authenticated here,
/// so the protocol's own device check is exercised.
/// </summary>
public sealed class TestDeviceAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "TestDevice";
    public const string TokenPrefix = "cid_test.";

    public static string Token(Guid deviceId) => TokenPrefix + deviceId.ToString("D");

    public static bool IsTestToken(string authorization) => authorization.StartsWith("Bearer " + TokenPrefix, StringComparison.Ordinal);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authorization = Request.Headers.Authorization.ToString();
        if (!IsTestToken(authorization)) return AuthenticateResult.NoResult();
        if (!Guid.TryParse(authorization[("Bearer " + TokenPrefix).Length..], out var id)) return AuthenticateResult.Fail("malformed test token");
        var db = Context.RequestServices.GetRequiredService<IClientSyncDb>();
        var device = await db.AgentDevices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (device is null) return AuthenticateResult.Fail("unknown device");
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, device.OwnerUserId), new Claim(ContextIndexClaims.AuthMethod, Api.ClientSyncEndpoints.DeviceAuthMethod),
            new Claim(Api.ClientSyncEndpoints.DeviceIdClaim, device.Id.ToString("D")),
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}

/// <summary>A pinned generation of the test (an index run scanning it).</summary>
public sealed class TestPins : IClientSyncPins
{
    public List<(Guid SourceId, long Generation)> Pinned { get; } = [];

    public Task<IReadOnlyCollection<(Guid SourceId, long Generation)>> PinnedAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<(Guid, long)>>(Pinned.ToList());
}

/// <summary>
/// A Central-mode server with the client agent switched on, test device tokens, and helpers that speak the sync protocol on the wire
/// (Brotli NDJSON manifests, Brotli packs, raw parts) the way the agent does. <paramref name="postgres"/>: the connection string of a fresh
/// PostgreSQL database (null: SQLite).
/// </summary>
public sealed class ClientSyncTestHost(string? postgres = null) : WebTestFactory
{
    public const string ServerAddress = "https://contextindex.example.org";

    public TestPins Pins { get; } = new();

    protected override IReadOnlyDictionary<string, string?> Settings
    {
        get
        {
            var settings = new Dictionary<string, string?>
            {
                ["ContextIndex:DeploymentMode"] = "Central",
                ["ContextIndex:PublicBaseUrl"] = ServerAddress,
                ["ContextIndex:AllowedSourceRoots:0"] = Path.Combine(Root, "sources"),
                ["ContextIndex:ClientAgents:MinimumFreeSpaceMb"] = "0",
            };
            if (postgres is not null)
            {
                settings["ContextIndex:Database:Provider"] = "PostgreSql";
                settings["ContextIndex:Database:ConnectionString"] = postgres;
            }
            return settings;
        }
    }

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestDeviceAuthenticationHandler>(TestDeviceAuthenticationHandler.SchemeName, null);
        services.PostConfigure<PolicySchemeOptions>(ContextIndexWebHost.SmartScheme, o =>
        {
            var inner = o.ForwardDefaultSelector;
            o.ForwardDefaultSelector = c => TestDeviceAuthenticationHandler.IsTestToken(c.Request.Headers.Authorization.ToString())
                ? TestDeviceAuthenticationHandler.SchemeName
                : inner?.Invoke(c);
        });
        services.AddSingleton<IClientSyncPins>(Pins);
    }

    /// <summary>Creates the admin, switches the client agent on with <paramref name="policy"/> (default: the defaults, enabled).</summary>
    public async Task StartAsync(ClientAgentPolicy? policy = null)
    {
        await EnsureAdminAsync();
        await SetPolicyAsync(policy ?? new ClientAgentPolicy { Enabled = true });
    }

    public async Task SetPolicyAsync(ClientAgentPolicy policy)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClientAgentPolicyService>().SaveAsync(policy, "admin", null, CancellationToken.None);
    }

    /// <summary>An enrolled device of <paramref name="ownerUserId"/>.</summary>
    public async Task<Guid> AddDeviceAsync(string ownerUserId, string name = "Laptop")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
        var device = new AgentDevice
        {
            OwnerUserId = ownerUserId, Name = name, Platform = "win-x64", AgentVersion = "1.0.0", TokenPrefix = "cid_" + Guid.NewGuid().ToString("N")[..8],
            TokenHash = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
        };
        db.AgentDevices.Add(device);
        await db.SaveChangesAsync();
        return device.Id;
    }

    /// <summary>A personal project of <paramref name="ownerUserId"/> with one synced folder that <paramref name="deviceId"/> syncs; returns the folder id.</summary>
    public async Task<(string ProjectId, Guid SourceId)> AddSourceAsync(string ownerUserId, Guid deviceId)
    {
        var projectId = "u-" + Guid.NewGuid().ToString("N")[..10];
        var folder = Directory.CreateDirectory(Path.Combine(Root, "sources", projectId)).FullName;
        Project project;
        using (var scope = Services.CreateScope())
        {
            project = await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
            {
                Id = projectId, Name = "app", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "app", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.None }],
            });
        }
        var sourceId = project.Folders.Single().Id;
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IClientSyncDb>();
            db.PersonalProjects.Add(new PersonalProject { ProjectId = projectId, OwnerUserId = ownerUserId, CreatedByDeviceId = deviceId });
            db.ClientSources.Add(new ClientSource
            {
                FolderId = sourceId, ProjectId = projectId, OwnerUserId = ownerUserId, DeviceId = deviceId, RootId = Guid.NewGuid(), DisplayName = "app",
            });
            await db.SaveChangesAsync();
        }
        return (projectId, sourceId);
    }

    public async Task<T> WithDbAsync<T>(Func<IClientSyncDb, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IClientSyncDb>());
    }

    public ClientBlobStore Store => Services.GetRequiredService<ClientBlobStore>();

    /// <summary>A client of the device (its test token, the server's public address).</summary>
    public HttpClient Device(Guid deviceId)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(ServerAddress) });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestDeviceAuthenticationHandler.Token(deviceId));
        return client;
    }

    // ---- The protocol on the wire -------------------------------------------------------------------------------------------------------

    public static string Url(string route, params (string Name, object Value)[] values)
    {
        var path = route;
        foreach (var (name, value) in values) path = path.Replace("{" + name + "}", Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return ClientAgentProtocol.BasePath + path;
    }

    public static HttpContent Json<T>(T value, JsonTypeInfo<T> type) =>
        new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, type)) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };

    public static HttpContent Ndjson<T>(IEnumerable<T> lines, JsonTypeInfo<T> type)
    {
        using var raw = new MemoryStream();
        foreach (var line in lines)
        {
            JsonSerializer.Serialize(raw, line, type);
            raw.WriteByte((byte)'\n');
        }
        var content = new ByteArrayContent(Brotli(raw.ToArray()));
        content.Headers.ContentType = new MediaTypeHeaderValue(ClientAgentProtocol.NdjsonContentType);
        content.Headers.ContentEncoding.Add("br");
        return content;
    }

    /// <summary>A pack of frames <c>[hash][u64 length][bytes]</c>; <paramref name="hashOverride"/> replaces the hash of the frames it names.</summary>
    public static HttpContent Pack(IEnumerable<byte[]> contents, IReadOnlyDictionary<int, string>? hashOverride = null)
    {
        using var frames = new MemoryStream();
        var index = 0;
        Span<byte> length = stackalloc byte[8];
        foreach (var content in contents)
        {
            var hash = hashOverride is not null && hashOverride.TryGetValue(index, out var forged) ? forged : HashOf(content);
            frames.Write(Convert.FromHexString(hash));
            BinaryPrimitives.WriteUInt64BigEndian(length, (ulong)content.Length);
            frames.Write(length);
            frames.Write(content);
            index++;
        }
        return CompressedPack(frames.ToArray());
    }

    public static HttpContent CompressedPack(byte[] frames)
    {
        var content = new ByteArrayContent(Brotli(frames));
        content.Headers.ContentType = new MediaTypeHeaderValue(ClientAgentProtocol.PackContentType);
        content.Headers.ContentEncoding.Add("br");
        return content;
    }

    public static byte[] Brotli(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true)) brotli.Write(bytes);
        return output.ToArray();
    }

    public static string HashOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    public static ClientManifestEntry EntryOf(string path, byte[] content) => new(path, HashOf(content), content.Length, 1_700_000_000_000);

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize(body, type)!;
    }

    /// <summary>The status and the protocol code of a refused request.</summary>
    public static async Task<(int Status, string? Code, JsonObject? Problem)> ProblemAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var problem = body.Length > 0 && body.TrimStart().StartsWith('{') ? JsonNode.Parse(body) as JsonObject : null;
        return ((int)response.StatusCode, problem?["code"]?.GetValue<string>(), problem);
    }

    public static ClientAgentJsonContext Types => ClientAgentJsonContext.Default;
}
