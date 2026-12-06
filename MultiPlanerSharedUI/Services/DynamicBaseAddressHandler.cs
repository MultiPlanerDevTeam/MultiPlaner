namespace MultiPlanerSharedUI.Services;

public sealed class DynamicBaseAddressHandler(IServerAddressService serverAddress, HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is null || !request.RequestUri.IsAbsoluteUri)
        {
            var baseUri = serverAddress.CurrentBaseUri
                          ?? throw new InvalidOperationException("Server address is not configured.");
            request.RequestUri = request.RequestUri is null
                ? baseUri
                : new Uri(baseUri, request.RequestUri);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
