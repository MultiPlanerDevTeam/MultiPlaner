using Microsoft.AspNetCore.Http.Connections.Client;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerWeb.Services;

public sealed class WebRealtimeTransportConfigurator : IRealtimeTransportConfigurator
{
    public void Configure(HttpConnectionOptions options)
    {
        options.HttpMessageHandlerFactory = inner => new BrowserCredentialsHandler { InnerHandler = inner };
    }
}
