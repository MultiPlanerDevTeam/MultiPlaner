namespace MultiPlanerSharedUI.Services;

public sealed class DynamicBaseAddressHandler(IServerAddressService serverAddress, HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler)
{
    public static readonly Uri PlaceholderBaseAddress = new("https://dynamic.multiplaner.invalid/", UriKind.Absolute);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is null || !request.RequestUri.IsAbsoluteUri)
        {
            var baseUri = RequireBaseUri();
            request.RequestUri = request.RequestUri is null
                ? baseUri
                : new Uri(baseUri, request.RequestUri);
        }
        else if (IsPlaceholderUri(request.RequestUri))
        {
            var baseUri = RequireBaseUri();
            var relative = PlaceholderBaseAddress.MakeRelativeUri(request.RequestUri);
            request.RequestUri = new Uri(baseUri, relative);
        }

        return base.SendAsync(request, cancellationToken);
    }

    private Uri RequireBaseUri() =>
        serverAddress.CurrentBaseUri
        ?? throw new InvalidOperationException("Server address is not configured.");

    private static bool IsPlaceholderUri(Uri uri) =>
        Uri.Compare(
            uri,
            PlaceholderBaseAddress,
            UriComponents.SchemeAndServer,
            UriFormat.Unescaped,
            StringComparison.OrdinalIgnoreCase) == 0;
}
