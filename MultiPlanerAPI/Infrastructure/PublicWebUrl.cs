namespace MultiPlanerAPI.Infrastructure;

internal static class PublicWebUrl
{
    public static string GetRequiredBase(IConfiguration configuration, string configKey, string errorMessage)
    {
        return TryGetBase(configuration, configKey) ?? throw new InvalidOperationException(errorMessage);
    }

    public static string? TryGetBase(IConfiguration configuration, params string[] configKeys)
    {
        foreach (var configKey in configKeys)
        {
            var value = configuration[configKey];
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps &&
                uri.UserInfo.Length == 0 &&
                uri.Query.Length == 0 &&
                uri.Fragment.Length == 0)
            {
                return $"{uri.GetLeftPart(UriPartial.Authority)}{uri.AbsolutePath.TrimEnd('/')}";
            }
        }

        return null;
    }
}
