using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Plugins.Licensing;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>This machine for seat binding: its hardware (<see cref="MachineIdentity"/>) and the installation's persistent instance key.</summary>
public interface ILicenseMachine
{
    /// <summary>The random key of the data folder (<c>&lt;data&gt;/licensing/instance.key</c>), created on first use; handed to plugins in the license bundle.</summary>
    string InstanceKey { get; }

    /// <summary>The hardware identity (read once per process; raw values never leave it).</summary>
    MachineIdentity Identity { get; }
}

/// <summary>
/// The local machine. The instance key binds seats in containers and virtual machines (and on machines with fewer than three readable
/// hardware components): it lives in the data folder, so that folder must be on persistent storage there.
/// </summary>
public sealed class LocalLicenseMachine(IDataPaths paths) : ILicenseMachine
{
    public const string FolderName = "licensing";
    public const string KeyFileName = "instance.key";
    private readonly Lazy<string> key = new(() => LoadOrCreate(Path.Combine(paths.DataDirectory, FolderName, KeyFileName)));

    public string InstanceKey => key.Value;

    public MachineIdentity Identity => MachineIdentity.Local(InstanceKey);

    private static string LoadOrCreate(string file)
    {
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: >= 32 and <= 128 } existing) return existing;
        }
        catch (IOException)
        {
            // Unreadable: a new key is written below (seats bound to the old key then need a hardware transfer).
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        DataPaths.RestrictToOwner(Path.GetDirectoryName(file)!);
        var created = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        try
        {
            using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream);
            writer.Write(created);
            return created;
        }
        catch (IOException) when (File.Exists(file))
        {
            // Another process of this data folder created it at the same time: use theirs.
            return File.ReadAllText(file).Trim();
        }
    }
}

/// <summary>What happened to a call of the license service.</summary>
public enum LicenseServiceOutcome
{
    /// <summary>The service answered 200 with a readable answer.</summary>
    Succeeded,
    /// <summary>The service refused (problem details with a <see cref="LicenseServiceErrors"/> code), also after retrying a temporary refusal.</summary>
    Refused,
    /// <summary>No connection (DNS, TCP, TLS, time limit) after every attempt: this server is offline or the service is down.</summary>
    Unreachable,
    /// <summary>The service answered 200 with something that is not a valid answer.</summary>
    InvalidAnswer,
}

/// <summary>The result of a license service call (never contains request bodies or hardware values).</summary>
/// <param name="Host">The service's host name (for messages and the audit trail).</param>
/// <param name="Error">For <see cref="LicenseServiceOutcome.Unreachable"/> and <see cref="LicenseServiceOutcome.InvalidAnswer"/>: why (exception type and message).</param>
public sealed record LicenseServiceResult<T>(LicenseServiceOutcome Outcome, T? Value, LicenseServiceProblem? Problem, int Attempts, int? HttpStatus, string Host, string? Error)
{
    /// <summary><c>ok</c>, a <see cref="LicenseServiceErrors"/> code, <c>unreachable</c> or <c>invalid-answer</c> (audit and usage statistics).</summary>
    public string Code => Outcome switch
    {
        LicenseServiceOutcome.Succeeded => "ok",
        LicenseServiceOutcome.Refused => Problem?.Code ?? LicenseServiceErrors.InternalError,
        LicenseServiceOutcome.Unreachable => "unreachable",
        _ => "invalid-answer",
    };
}

/// <summary>
/// The client side of the license service contract (<see cref="LicenseServiceProtocol"/>, docs/LICENSE-SERVICE.md): HTTPS only, no redirects,
/// a time limit per attempt (<see cref="PluginLicensingOptions.ServiceTimeoutSeconds"/>), retries with exponential backoff and jitter for
/// connection failures, time-outs and 408/429/500/502/503/504 (honouring Retry-After up to 30 s), the request id as idempotency key (a retry
/// gets the first answer), bounded answers (64 KB). Logs carry the host, the attempt, the status and the error code - never a body.
/// </summary>
public sealed class LicenseServiceClient(IHttpClientFactory httpClients, PluginOptions options, ILogger<LicenseServiceClient> logger, TimeProvider? time = null, HostBuildState? build = null,
    ContextIndexOptions? hostOptions = null)
{
    /// <summary>Named HTTP client (no automatic redirects).</summary>
    public const string HttpClientName = "plugin-license-service";
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(30);

    public Task<LicenseServiceResult<SeatActivationResponse>> ActivateAsync(string serviceUrl, byte[] request, string requestId, CancellationToken cancellationToken) =>
        SendAsync(serviceUrl, LicenseServiceProtocol.ActivationsPath, request, LicenseServiceProtocol.RequestContentType, requestId,
            bytes => LicenseServiceProtocol.ReadActivation(bytes) is { Certificate.Length: > 0 } answer ? answer : null, cancellationToken);

    public Task<LicenseServiceResult<SeatDeactivationResponse>> DeactivateAsync(string serviceUrl, byte[] receipt, string receiptId, CancellationToken cancellationToken) =>
        SendAsync(serviceUrl, LicenseServiceProtocol.DeactivationsPath, receipt, LicenseServiceProtocol.ReceiptContentType, receiptId,
            LicenseServiceProtocol.ReadDeactivation, cancellationToken);

    private async Task<LicenseServiceResult<T>> SendAsync<T>(string serviceUrl, string path, byte[] body, string contentType, string idempotencyKey,
        Func<byte[], T?> read, CancellationToken cancellationToken) where T : class
    {
        var settings = options.Licensing;
        var attempts = Math.Clamp(settings.ServiceAttempts, 1, 5);
        var timeout = TimeSpan.FromSeconds(Math.Clamp(settings.ServiceTimeoutSeconds, 5, 120));
        var delay = TimeSpan.FromMilliseconds(Math.Clamp(settings.ServiceRetryDelayMilliseconds, 0, 10_000));
        var endpoint = LicenseServiceProtocol.Endpoint(serviceUrl, path);
        var host = endpoint.Host;
        if (endpoint.Scheme != Uri.UriSchemeHttps && hostOptions?.Commerce.AllowsEndpoint(endpoint) != true)
            return new(LicenseServiceOutcome.InvalidAnswer, null, null, 0, null, host, "The license service address is not HTTPS.");
        var client = httpClients.CreateClient(HttpClientName);
        string? lastError = null;
        int? lastStatus = null;
        LicenseServiceProblem? lastProblem = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            TimeSpan? retryAfter = null;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(timeout);
            try
            {
                using var message = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body), Version = HttpVersion.Version11 };
                message.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(LicenseServiceProtocol.ProblemContentType));
                message.Headers.TryAddWithoutValidation(LicenseServiceProtocol.ProtocolHeader, LicenseServiceProtocol.Version);
                message.Headers.TryAddWithoutValidation(LicenseServiceProtocol.IdempotencyHeader, idempotencyKey);
                if (path == LicenseServiceProtocol.ActivationsPath && build?.Attestation is { } proof)
                    message.Headers.Add("ContextIndex-Build-Attestation", proof.HeaderValue());
                message.Headers.UserAgent.Add(new ProductInfoHeaderValue("ContextIndex", UserAgentVersion()));
                using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                var status = (int)response.StatusCode;
                lastStatus = status;
                var bytes = await ReadBoundedAsync(response, LicenseServiceProtocol.MaxResponseBytes, limit.Token);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    var answer = bytes is null ? null : read(bytes);
                    logger.LogInformation("License service {Host} {Path}: attempt {Attempt}/{Attempts} answered {Status}.", host, path, attempt, attempts, status);
                    return answer is null
                        ? new(LicenseServiceOutcome.InvalidAnswer, null, null, attempt, status, host, "The license service answered 200 without a valid answer.")
                        : new(LicenseServiceOutcome.Succeeded, answer, null, attempt, status, host, null);
                }
                var problem = bytes is null ? null : LicenseServiceProtocol.ReadProblem(bytes);
                lastProblem = (problem ?? new LicenseServiceProblem { Status = status }) with
                {
                    Status = status,
                    Code = LicenseServiceErrors.Normalize(problem?.Code, status),
                    Detail = Clip(problem?.Detail ?? problem?.Title),
                };
                retryAfter = RetryAfter(response, lastProblem);
                logger.LogWarning("License service {Host} {Path}: attempt {Attempt}/{Attempts} answered {Status} ({Code}).", host, path, attempt, attempts, status, lastProblem.Code);
                if (!IsTransient(response.StatusCode))
                    return new(LicenseServiceOutcome.Refused, null, lastProblem, attempt, status, host, null);
                lastError = null;
            }
            catch (HttpRequestException ex)
            {
                lastError = $"{ex.GetType().Name}: {Clip(ex.Message)}";
                lastProblem = null;
                logger.LogWarning("License service {Host} {Path}: attempt {Attempt}/{Attempts} failed: {Error}", host, path, attempt, attempts, lastError);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = $"No answer within {timeout.TotalSeconds:0} seconds.";
                lastProblem = null;
                logger.LogWarning("License service {Host} {Path}: attempt {Attempt}/{Attempts} timed out after {Seconds} s.", host, path, attempt, attempts, timeout.TotalSeconds);
            }
            if (attempt == attempts) break;
            var pause = retryAfter is { } wanted && wanted <= MaxRetryAfter ? wanted : Backoff(delay, attempt);
            if (pause > TimeSpan.Zero) await Task.Delay(pause, time ?? TimeProvider.System, cancellationToken);
        }
        return lastProblem is not null
            ? new(LicenseServiceOutcome.Refused, null, lastProblem, attempts, lastStatus, host, null)
            : new(LicenseServiceOutcome.Unreachable, null, null, attempts, lastStatus, host, lastError);
    }

    private static bool IsTransient(HttpStatusCode status) => status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError
        or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    /// <summary>The first pause doubled per attempt, plus up to 25 % jitter.</summary>
    private static TimeSpan Backoff(TimeSpan first, int attempt)
    {
        var pause = first * Math.Pow(2, attempt - 1);
        return pause + pause * (RandomNumberGenerator.GetInt32(0, 250) / 1000.0);
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response, LicenseServiceProblem problem)
    {
        if (response.Headers.RetryAfter?.Delta is { } delta) return delta;
        if (response.Headers.RetryAfter?.Date is { } date) return date - DateTimeOffset.UtcNow;
        return problem.RetryAfterSeconds is { } seconds and >= 0 ? TimeSpan.FromSeconds(seconds) : null;
    }

    private static string UserAgentVersion()
    {
        var version = Core.Versioning.ProductInfo.Current.Version;
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus > 0 ? version[..plus] : version;
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, int max, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > max) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > max) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string? Clip(string? text)
    {
        if (text is null) return null;
        var clean = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > 300 ? clean[..300] : clean;
    }
}
