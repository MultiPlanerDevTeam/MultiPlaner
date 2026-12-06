using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerApp.Services;

public sealed class MauiServerAddressService : IServerAddressService
{
    private const string PreferenceKey = "MultiPlaner.ApiBaseUrl";

    private readonly object _sync = new();
    private Uri? _currentBaseUri;
    private bool _isCustomOverride;

    public MauiServerAddressService(IConfiguration configuration)
    {
        DefaultBaseUri = ResolveDefaultUri(configuration);

        var saved = Preferences.Default.Get(PreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(saved) &&
            ServerAddressValidation.TryNormalizeHttpsUri(saved, out var savedUri, out _))
        {
            _currentBaseUri = savedUri;
            _isCustomOverride = true;
        }
        else
        {
            _currentBaseUri = DefaultBaseUri;
            _isCustomOverride = false;
        }
    }

    public bool CanConfigure => true;

    public bool IsConfigured => CurrentBaseUri is not null;

    public Uri? DefaultBaseUri { get; }

    public Uri? CurrentBaseUri
    {
        get
        {
            lock (_sync)
            {
                return _currentBaseUri;
            }
        }
    }

    public bool IsCustomOverride
    {
        get
        {
            lock (_sync)
            {
                return _isCustomOverride;
            }
        }
    }

    public event Action<Uri?>? ServerAddressChanged;

    public async Task<ServerAddressResult> TestAndSaveAsync(string rawUrl, CancellationToken ct = default)
    {
        if (!ServerAddressValidation.TryNormalizeHttpsUri(rawUrl, out var normalized, out var error) || normalized is null)
        {
            return ServerAddressResult.Fail(error ?? "Invalid server URL.");
        }

        var healthUri = new Uri(normalized, "health");
        try
        {
            using var handler = new HttpClientHandler();
#if DEBUG
            handler.ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#endif
            using var probe = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
            using var response = await probe.GetAsync(healthUri, ct);

            if (!response.IsSuccessStatusCode)
            {
                return ServerAddressResult.Fail(
                    $"Health check failed (HTTP {(int)response.StatusCode}) at {healthUri}.");
            }
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ServerAddressResult.Fail("Connection timed out while checking /health.");
        }
        catch (HttpRequestException ex)
        {
            return ServerAddressResult.Fail($"Could not reach server: {ex.Message}");
        }

        Preferences.Default.Set(PreferenceKey, normalized.ToString());
        lock (_sync)
        {
            _currentBaseUri = normalized;
            _isCustomOverride = DefaultBaseUri is null || !Uri.Equals(normalized, DefaultBaseUri);
        }

        ServerAddressChanged?.Invoke(normalized);
        return ServerAddressResult.Ok(normalized);
    }

    public void ResetToDefault()
    {
        Preferences.Default.Remove(PreferenceKey);
        Uri? next;
        lock (_sync)
        {
            _currentBaseUri = DefaultBaseUri;
            _isCustomOverride = false;
            next = _currentBaseUri;
        }

        ServerAddressChanged?.Invoke(next);
    }

    private static Uri? ResolveDefaultUri(IConfiguration config)
    {
#if DEBUG
        var raw = DeviceInfo.Platform == DevicePlatform.Android
            ? config["Api:BaseUrlAndroid"]
            : config["Api:BaseUrlDefault"];

        if (DeviceInfo.Platform == DevicePlatform.Android && DeviceInfo.DeviceType == DeviceType.Physical)
        {
            raw = config["Api:BaseUrlAndroidDevice"] ?? raw;
        }

        return ServerAddressValidation.TryNormalizeHttpsUri(raw, out var uri, out _) ? uri : null;
#else
        return null;
#endif
    }
}
