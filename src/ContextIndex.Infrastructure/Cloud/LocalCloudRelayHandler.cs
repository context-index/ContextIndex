namespace ContextIndex.Infrastructure.Cloud;

/// <summary>Routes the selected local Worker through a loopback TLS relay when the dev process cannot use Schannel.</summary>
internal sealed class LocalCloudRelayHandler(int port, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is { } uri && uri.GetLeftPart(UriPartial.Authority) == DevelopmentCloud.LocalUrl)
            request.RequestUri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttp, Port = port }.Uri;
        return base.SendAsync(request, cancellationToken);
    }
}
