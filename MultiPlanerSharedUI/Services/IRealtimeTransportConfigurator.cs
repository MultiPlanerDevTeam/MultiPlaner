using Microsoft.AspNetCore.Http.Connections.Client;

namespace MultiPlanerSharedUI.Services;

public interface IRealtimeTransportConfigurator
{
    void Configure(HttpConnectionOptions options);
}
