using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>A repository found by the Hugging Face search.</summary>
public sealed record HfRepositoryHit(string Id, long Downloads, long Likes, string? License, bool Gated, DateTimeOffset? LastModified, string? PipelineTag);

/// <summary>A GGUF file of a repository (sizes and checksums as reported by Hugging Face).</summary>
public sealed record HfModelFile(string Path, long SizeBytes, string? Sha256, string? Quantization, bool Supported, string? Problem);

/// <summary>Metadata of a repository at one commit.</summary>
public sealed record HfRepository(string Id, string Commit, string? License, string? Gated, IReadOnlyList<HfModelFile> Files, bool HasAccess);

/// <summary>
/// Read-only client of the Hugging Face Hub API (<c>https://huggingface.co/api</c>) for the model administration: search for GGUF repositories,
/// resolve a revision to its commit, list GGUF files with their sizes and SHA-256 (LFS object ids). Metadata is treated as untrusted input:
/// names are validated, sizes bounded, and every downloaded file is verified against the checksum regardless. The optional access token is
/// sent to huggingface.co only (never to CDN hosts or mirrors). Connections to non-public addresses are refused (<see cref="Updates.OutboundHttp"/>).
/// </summary>
public sealed partial class HuggingFaceClient(IHttpClientFactory httpClientFactory, IChatSecretStore secrets)
{
    public const string HttpClientName = "chat-huggingface";
    public const string Host = "huggingface.co";
    public static readonly Uri BaseUri = new("https://huggingface.co/");
    private const int MaxMetadataBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<HfRepositoryHit>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        query = (query ?? "").Trim();
        if (query.Length is 0 or > 100) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        var url = $"api/models?search={Uri.EscapeDataString(query)}&filter=gguf&sort=downloads&direction=-1&limit=25";
        using var document = await GetJsonAsync(url, cancellationToken) ?? throw new HttpRequestException("No response.");
        var hits = new List<HfRepositoryHit>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idValue) ? idValue.GetString() : null;
            if (id is null || !RepositoryIdPattern().IsMatch(id)) continue;
            var tags = item.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
            hits.Add(new HfRepositoryHit(id, Long(item, "downloads"), Long(item, "likes"), LicenseFromTags(tags),
                item.TryGetProperty("gated", out var gated) && gated.ValueKind is JsonValueKind.String or JsonValueKind.True,
                item.TryGetProperty("lastModified", out var modified) && modified.TryGetDateTimeOffset(out var m) ? m : null,
                item.TryGetProperty("pipeline_tag", out var pipeline) ? pipeline.GetString() : null));
        }
        return hits;
    }

    /// <summary>Resolves <paramref name="revision"/> (branch, tag or commit; default main) and lists the repository's GGUF files.</summary>
    /// <exception cref="InvalidOperationException">Unknown or private repository; gated repository without access.</exception>
    public async Task<HfRepository> GetRepositoryAsync(string repository, string? revision, CancellationToken cancellationToken)
    {
        var id = NormalizeRepository(repository);
        revision = string.IsNullOrWhiteSpace(revision) ? "main" : revision.Trim();
        if (!RevisionPattern().IsMatch(revision) || revision.Contains("..", StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        using var info = await GetJsonAsync($"api/models/{id}/revision/{Uri.EscapeDataString(revision)}", cancellationToken)
                         ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var root = info.RootElement;
        var commit = root.TryGetProperty("sha", out var sha) ? sha.GetString() : null;
        if (commit is null || !CommitPattern().IsMatch(commit)) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatDownloadRepoNotFound, id));
        var gated = root.TryGetProperty("gated", out var g) ? g.ValueKind switch { JsonValueKind.String => g.GetString(), JsonValueKind.True => "true", _ => null } : null;
        var tags = root.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        var license = LicenseFromTags(tags);
        if (root.TryGetProperty("cardData", out var card) && card.ValueKind == JsonValueKind.Object && card.TryGetProperty("license", out var cardLicense)
            && cardLicense.ValueKind == JsonValueKind.String)
            license ??= cardLicense.GetString();

        using var tree = await GetJsonAsync($"api/models/{id}/tree/{commit}?recursive=true", cancellationToken, allowForbidden: true);
        var files = new List<HfModelFile>();
        var hasAccess = tree is not null;
        if (tree is not null)
        {
            foreach (var entry in tree.RootElement.EnumerateArray())
            {
                if (!entry.TryGetProperty("type", out var type) || type.GetString() != "file") continue;
                var path = entry.TryGetProperty("path", out var p) ? p.GetString() : null;
                if (path is null || !path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)) continue;
                var size = Long(entry, "size");
                string? oid = null;
                if (entry.TryGetProperty("lfs", out var lfs) && lfs.ValueKind == JsonValueKind.Object)
                {
                    oid = lfs.TryGetProperty("oid", out var o) ? o.GetString() : null;
                    if (lfs.TryGetProperty("size", out var lfsSize) && lfsSize.TryGetInt64(out var s)) size = s;
                }
                var checksum = oid is not null && Sha256Pattern().IsMatch(oid) ? oid.ToLowerInvariant() : null;
                var problem = FileProblem(path);
                files.Add(new HfModelFile(path, size, checksum, Quantization(path), problem is null && checksum is not null, problem
                    ?? (checksum is null ? ServiceMessages.Format(ServiceMessages.ChatDownloadNoChecksum, path) : null)));
            }
        }
        return new HfRepository(id, commit, license, gated, files.OrderBy(f => f.SizeBytes).ToList(), hasAccess);
    }

    /// <summary>"org/name" from "org/name" or "https://huggingface.co/org/name[/...]".</summary>
    public static string NormalizeRepository(string? repository)
    {
        var value = (repository ?? "").Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.IdnHost, Host, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
            var segments = uri.AbsolutePath.Trim('/').Split('/');
            if (segments.Length < 2) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
            value = segments[0] + "/" + segments[1];
        }
        if (!RepositoryIdPattern().IsMatch(value) || value.Contains("..", StringComparison.Ordinal)) throw new ArgumentException(ServiceMessages.ChatDownloadRepoInvalid);
        return value;
    }

    /// <summary>Parses a direct file link <c>https://huggingface.co/{org}/{repo}/(resolve|blob)/{revision}/{path}.gguf</c>.</summary>
    public static (string Repository, string Revision, string Path) ParseFileUrl(string? url)
    {
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.IdnHost, Host, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort)
            throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var segments = uri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
        if (segments.Length < 5 || segments[2] is not ("resolve" or "blob")) throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var repository = NormalizeRepository(segments[0] + "/" + segments[1]);
        var revision = segments[3];
        if (!RevisionPattern().IsMatch(revision)) throw new ArgumentException(ServiceMessages.ChatDownloadUrlInvalid);
        var path = string.Join('/', segments[4..]);
        ValidateRemotePath(path);
        return (repository, revision, path);
    }

    /// <summary>Every segment is a plain name (no traversal, no hidden or absolute parts) and the file is a .gguf file.</summary>
    public static void ValidateRemotePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 300) throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatDownloadInvalidName, path));
        if (!path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException(ServiceMessages.ChatDownloadNotGguf);
        foreach (var segment in path.Split('/'))
            if (!SegmentPattern().IsMatch(segment) || segment is "." or "..")
                throw new ArgumentException(ServiceMessages.Format(ServiceMessages.ChatDownloadInvalidName, path));
    }

    /// <summary>Why a GGUF file cannot be used as a chat model (null when it can).</summary>
    public static string? FileProblem(string path)
    {
        var name = System.IO.Path.GetFileName(path);
        if (SplitPattern().IsMatch(name)) return ServiceMessages.ChatDownloadSplitUnsupported;
        if (name.Contains("mmproj", StringComparison.OrdinalIgnoreCase)) return ServiceMessages.ChatDownloadProjectorUnsupported;
        try { ValidateRemotePath(path); }
        catch (ArgumentException ex) { return ex.Message; }
        return null;
    }

    public static string? Quantization(string path)
    {
        var match = QuantizationPattern().Match(System.IO.Path.GetFileNameWithoutExtension(path));
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    public static string? LicenseFromTags(IEnumerable<string> tags) =>
        tags.FirstOrDefault(t => t.StartsWith("license:", StringComparison.Ordinal)) is { } tag ? tag["license:".Length..] : null;

    /// <summary>Adds the access token for requests to huggingface.co itself.</summary>
    public async Task AuthorizeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is null || request.RequestUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(request.RequestUri.IdnHost, Host, StringComparison.OrdinalIgnoreCase)) return;
        var token = await secrets.GetAsync(ChatSecrets.HuggingFaceToken, cancellationToken);
        if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<JsonDocument?> GetJsonAsync(string relative, CancellationToken cancellationToken, bool allowForbidden = false)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUri, relative));
        request.Headers.UserAgent.ParseAdd("ContextIndex-ModelAdmin/1");
        request.Headers.Accept.ParseAdd("application/json");
        await AuthorizeAsync(request, cancellationToken);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, ex.Message), ex);
        }
        using (response)
        {
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized) return null;
            if (response.StatusCode == HttpStatusCode.Forbidden && allowForbidden) return null;
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatHuggingFaceUnavailable, $"HTTP {(int)response.StatusCode}"));
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxMetadataBytes) throw new InvalidDataException("The Hugging Face response is too large.");
                buffer.Write(chunk, 0, read);
            }
            buffer.Position = 0;
            return await JsonDocument.ParseAsync(buffer, default, cancellationToken);
        }
    }

    private static long Long(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,95}/[A-Za-z0-9][A-Za-z0-9._-]{0,95}$", RegexOptions.CultureInvariant)]
    internal static partial Regex RepositoryIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._/-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionPattern();

    [GeneratedRegex(@"^[0-9a-f]{40}$", RegexOptions.CultureInvariant)]
    internal static partial Regex CommitPattern();

    [GeneratedRegex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    internal static partial Regex Sha256Pattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+-]{0,199}$", RegexOptions.CultureInvariant)]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"-\d{5}-of-\d{5}\.gguf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SplitPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:UD-)?(?:IQ\d_[A-Z]+|Q\d_K_[A-Z]+|Q\d_K|Q\d_\d|Q\d_0|BF16|F16|F32|MXFP4)(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantizationPattern();
}
