using System.Net;
using System.Net.Http;
using Microsoft.AspNetCore.Http.Connections.Client;
using MultiPlanerSharedUI.Services;

namespace MultiPlanerApp.Services;

public sealed class MauiRealtimeTransportConfigurator(CookieContainer cookies) : IRealtimeTransportConfigurator
{
    public void Configure(HttpConnectionOptions options)
    {
        options.Cookies = cookies;
        options.HttpMessageHandlerFactory = _ =>
        {
            var handler = new HttpClientHandler
            {
                CookieContainer = cookies,
                UseCookies = true
            };
#if DEBUG
            handler.ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
#endif
            return handler;
        };

#if DEBUG
        options.WebSocketConfiguration = ws =>
        {
            ws.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        };
#endif
    }
}
