using Domotica.Frontend.Services;
using Domotica.Frontend;
using Domotica.Frontend.Configuration;
using BlazorApp1.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

var apiBaseUrl =
    builder.HostEnvironment.IsDevelopment()
        ? "http://localhost:8080/"
        : builder.HostEnvironment.BaseAddress;

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// ? Cargar configuración
builder.Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
builder.Configuration.AddJsonFile($"appsettings.{builder.HostEnvironment.Environment}.json", optional: true, reloadOnChange: true);

// ? Registrar AppConfig
builder.Services.Configure<AppConfig>(builder.Configuration.GetSection("AppConfig"));

builder.Services.AddScoped(sp =>
    new HttpClient
    {
        BaseAddress = new Uri(apiBaseUrl)
    });

// ? Registrar servicio de logging
builder.Services.AddLogging();

// ? Registrar servicios
builder.Services.AddScoped<SensorStateService>();
builder.Services.AddScoped<DomoticaHubService>();
builder.Services.AddScoped<IRuleConfigService, RuleConfigService>();
builder.Services.AddScoped<AlertService>();

var host = builder.Build();

// Iniciar la conexión SignalR una sola vez para toda la app
_ = Task.Run(async () =>
{
    var hubService = host.Services.GetRequiredService<DomoticaHubService>();
    await hubService.ConnectAsync();
});

await host.RunAsync();
