using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.SignalR.Client;
using MultiPlanerSharedModels.Contracts.Realtime;

namespace MultiPlanerSharedUI.Services;

public sealed class RealtimeService : IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly IServerAddressService _serverAddress;
    private readonly ApiAuthStateProvider _authState;
    private readonly IRealtimeTransportConfigurator _transportConfigurator;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private HubConnection? _connection;
    private int? _activeRoomId;
    private bool _disposed;

    public event Action<RoomChangeEvent>? OnRoomChanged;
    public event Action<MemberRemovedEvent>? OnMemberRemoved;
    public event Action<UserSyncEvent>? OnUserSynced;
    public event Action<NotificationReceivedEvent>? OnNotificationReceived;
    public event Action<NotificationsReadEvent>? OnNotificationsRead;
    public event Action<NotificationsDeletedEvent>? OnNotificationsDeleted;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public RealtimeService(
        HttpClient http,
        IServerAddressService serverAddress,
        ApiAuthStateProvider authState,
        IRealtimeTransportConfigurator transportConfigurator)
    {
        _http = http;
        _serverAddress = serverAddress;
        _authState = authState;
        _transportConfigurator = transportConfigurator;
        _authState.AuthenticationStateChanged += HandleAuthStateChanged;
        _serverAddress.ServerAddressChanged += HandleServerAddressChanged;
    }

    private void HandleServerAddressChanged(Uri? newUri)
    {
        _ = DisconnectAsync();
    }

    private void HandleAuthStateChanged(Task<AuthenticationState> stateTask)
    {
        _ = SyncConnectionWithAuthAsync(stateTask);
    }

    private async Task SyncConnectionWithAuthAsync(Task<AuthenticationState> stateTask)
    {
        try
        {
            var state = await stateTask;
            if (state.User.Identity?.IsAuthenticated == true)
            {
                await EnsureConnectedAsync();
            }
            else
            {
                await DisconnectAsync();
            }
        }
        catch
        {
            // Connection failures are handled by reconnect logic; never crash the UI.
        }
    }

    public async Task EnsureConnectedAsync(CancellationToken ct = default)
    {
        if (_disposed) return;

        await _gate.WaitAsync(ct);
        try
        {
            if (_disposed) return;

            var state = await _authState.GetAuthenticationStateAsync();
            if (state.User.Identity?.IsAuthenticated != true)
            {
                return;
            }

            if (_connection is not null)
            {
                if (_connection.State == HubConnectionState.Disconnected)
                {
                    await _connection.StartAsync(ct);
                    await RejoinActiveRoomAsync(ct);
                }

                return;
            }

            var baseUri = _serverAddress.CurrentBaseUri ?? _http.BaseAddress
                ?? throw new InvalidOperationException("Server address is not configured.");
            var hubUri = new Uri(baseUri, "hubs/multiplaner");

            var connection = new HubConnectionBuilder()
                .WithUrl(hubUri, options => _transportConfigurator.Configure(options))
                .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)])
                .Build();

            connection.On<RoomChangeEvent>(RealtimeEvents.RoomChanged, ev => OnRoomChanged?.Invoke(ev));
            connection.On<MemberRemovedEvent>(RealtimeEvents.MemberRemoved, ev => OnMemberRemoved?.Invoke(ev));
            connection.On<UserSyncEvent>(RealtimeEvents.UserSynced, ev => OnUserSynced?.Invoke(ev));
            connection.On<NotificationReceivedEvent>(RealtimeEvents.NotificationReceived, ev => OnNotificationReceived?.Invoke(ev));
            connection.On<NotificationsReadEvent>(RealtimeEvents.NotificationsRead, ev => OnNotificationsRead?.Invoke(ev));
            connection.On<NotificationsDeletedEvent>(RealtimeEvents.NotificationsDeleted, ev => OnNotificationsDeleted?.Invoke(ev));

            connection.Reconnected += async _ =>
            {
                try
                {
                    await RejoinActiveRoomAsync(CancellationToken.None);
                }
                catch
                {
                    // Ignore transient rejoin errors.
                }
            };

            _connection = connection;
            await connection.StartAsync(ct);
            await RejoinActiveRoomAsync(ct);
        }
        catch
        {
            // Keep app functional even if SignalR server is temporarily unavailable.
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task JoinRoomAsync(int roomId, CancellationToken ct = default)
    {
        _activeRoomId = roomId;
        if (_connection?.State == HubConnectionState.Connected)
        {
            try
            {
                await _connection.InvokeAsync("JoinRoomGroup", roomId, ct);
            }
            catch
            {
                // Ignored when connection is transitioning.
            }
        }
    }

    public async Task LeaveRoomAsync(int roomId, CancellationToken ct = default)
    {
        if (_activeRoomId == roomId)
        {
            _activeRoomId = null;
        }

        if (_connection?.State == HubConnectionState.Connected)
        {
            try
            {
                await _connection.InvokeAsync("LeaveRoomGroup", roomId, ct);
            }
            catch
            {
                // Ignored when connection is transitioning.
            }
        }
    }

    public async Task DisconnectAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _activeRoomId = null;
            if (_connection is not null)
            {
                var conn = _connection;
                _connection = null;
                try
                {
                    await conn.StopAsync();
                }
                catch
                {
                    // Ignore disconnect errors.
                }
                finally
                {
                    await conn.DisposeAsync();
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RejoinActiveRoomAsync(CancellationToken ct)
    {
        if (_activeRoomId is { } rid && _connection?.State == HubConnectionState.Connected)
        {
            await _connection.InvokeAsync("JoinRoomGroup", rid, ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _authState.AuthenticationStateChanged -= HandleAuthStateChanged;
        _serverAddress.ServerAddressChanged -= HandleServerAddressChanged;
        await DisconnectAsync();
        _gate.Dispose();
    }
}
