using Domotica.Frontend.Services;
using Domotica.Frontend;
using Domotica.Frontend.Configuration;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

var apiBaseUrl =
    builder.HostEnvironment.IsDevelopment()
        ? "http://localhost:8080/"
        : builder.HostEnvironment.BaseAddress;

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Cargar configuración
builder.Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
builder.Configuration.AddJsonFile($"appsettings.{builder.HostEnvironment.Environment}.json", optional: true, reloadOnChange: true);

// Registrar AppConfig
builder.Services.Configure<AppConfig>(builder.Configuration.GetSection("AppConfig"));

// Sesión del usuario y HttpClient que añade el token a cada petición (RNF06)
builder.Services.AddScoped<AuthStateService>();
builder.Services.AddScoped(sp =>
    new HttpClient(new AuthHeaderHandler(sp.GetRequiredService<AuthStateService>())
    {
        InnerHandler = new HttpClientHandler()
    })
    {
        BaseAddress = new Uri(apiBaseUrl)
    });

// Registrar servicio de logging
builder.Services.AddLogging();

// Registrar servicios
builder.Services.AddScoped<SensorStateService>();
builder.Services.AddScoped<DomoticaHubService>();
builder.Services.AddScoped<IRuleConfigService, RuleConfigService>();
builder.Services.AddScoped<AlertService>();

var host = builder.Build();

// Recuperar la sesión guardada. Con sesión, iniciar la conexión SignalR una sola vez para
// toda la app (sin bloquear el arranque); si falla, las páginas vuelven a intentarlo.
var auth = host.Services.GetRequiredService<AuthStateService>();
await auth.LoadAsync();
if (auth.IsAuthenticated)
    _ = ConectarHubAsync(host.Services);

await host.RunAsync();

static async Task ConectarHubAsync(IServiceProvider services)
{
    try
    {
        await services.GetRequiredService<DomoticaHubService>().ConnectAsync();
    }
    catch (Exception)
    {
        // El error ya queda registrado en DomoticaHubService
    }
}
