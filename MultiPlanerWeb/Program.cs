using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MultiPlanerSharedModels.Services;
using MultiPlanerSharedUI.Services;
using MultiPlanerWeb;
using MultiPlanerWeb.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// Main Components
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// HttpClient to API (with cookies)
var configuredApiBaseUrl = builder.Configuration["Api:BaseUrl"];
var apiBaseUrl = string.IsNullOrWhiteSpace(configuredApiBaseUrl)
    ? "https://localhost:7157/"
    : $"{configuredApiBaseUrl.TrimEnd('/')}/";

var apiBaseUri = new Uri(apiBaseUrl);
builder.Services.AddSingleton<IServerAddressService>(new FixedServerAddressService(apiBaseUri));

builder.Services.AddScoped<BrowserCredentialsHandler>();
builder.Services.AddHttpClient("api", c =>
        c.BaseAddress = apiBaseUri)
    .AddHttpMessageHandler<BrowserCredentialsHandler>();
builder.Services.AddScoped(sp =>
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("api"));

// Authorization
builder.Services.AddAuthorizationCore(o =>
    o.AddPolicy("RegisteredUser", p => p.RequireAuthenticatedUser().RequireClaim("kind", "user")));
builder.Services.AddScoped<ApiAuthStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp =>
    sp.GetRequiredService<ApiAuthStateProvider>());
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ThemeService>();

// Domain Services
builder.Services.AddScoped<ImageUploadService>();
builder.Services.AddScoped<RoomSelection>();
builder.Services.AddScoped<IRealtimeTransportConfigurator, WebRealtimeTransportConfigurator>();
builder.Services.AddScoped<IDeviceNotificationService, WebDeviceNotificationService>();
builder.Services.AddScoped<RealtimeService>();
builder.Services.AddScoped<NotificationClientService>();
var host = builder.Build();

AppCulture.Apply();

await host.RunAsync();