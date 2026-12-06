namespace MultiPlanerSharedUI.Services;

public sealed record ServerAddressResult(bool Succeeded, string? Error = null, Uri? ResolvedUri = null)
{
    public static ServerAddressResult Ok(Uri uri) => new(true, null, uri);
    public static ServerAddressResult Fail(string error) => new(false, error, null);
}

public interface IServerAddressService
{
    bool CanConfigure { get; }
    bool IsConfigured { get; }
    Uri? CurrentBaseUri { get; }
    Uri? DefaultBaseUri { get; }
    bool IsCustomOverride { get; }

    event Action<Uri?>? ServerAddressChanged;

    Task<ServerAddressResult> TestAndSaveAsync(string rawUrl, CancellationToken ct = default);
    void ResetToDefault();
}

public static class ServerAddressValidation
{
    public static bool TryNormalizeHttpsUri(string? raw, out Uri? normalized, out string? error)
    {
        normalized = null;
        error = null;

        var trimmed = raw?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            error = "Enter a server URL (e.g. https://api.example.com).";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "Enter a valid absolute URL starting with https://.";
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = "Server URL must use HTTPS (https://).";
            return false;
        }

        if (string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "Server URL must not contain credentials, query parameters, or fragments.";
            return false;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        var canonical = $"{uri.GetLeftPart(UriPartial.Authority)}{path}/";
        normalized = new Uri(canonical, UriKind.Absolute);
        return true;
    }
}

public sealed class FixedServerAddressService(Uri baseUri) : IServerAddressService
{
    public bool CanConfigure => false;
    public bool IsConfigured => true;
    public Uri? CurrentBaseUri { get; } = baseUri;
    public Uri? DefaultBaseUri { get; } = baseUri;
    public bool IsCustomOverride => false;

    public event Action<Uri?>? ServerAddressChanged
    {
        add { }
        remove { }
    }

    public Task<ServerAddressResult> TestAndSaveAsync(string rawUrl, CancellationToken ct = default) =>
        Task.FromResult(ServerAddressResult.Fail("Changing the server address is not supported in this client."));

    public void ResetToDefault()
    {
    }
}
