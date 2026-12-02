using Domotica.API;
using Domotica.API.Data;
using Domotica.API.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Cargar configuración
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

// Registrar AppConfig
builder.Services.Configure<AppConfig>(builder.Configuration.GetSection("AppConfig"));

// Add services to the container.

#if DEBUG
builder.Services.AddCors(options =>
{
    options.AddPolicy("DomoticaPolicy", policy =>
    {
        policy
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .SetIsOriginAllowed(_ => true);
    });
});
#endif

//var port = builder.Environment.IsDevelopment() ? "5052" : "8080";
//builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.WebHost.UseUrls("http://0.0.0.0:8080");
builder.Services.AddLogging();
builder.Services.AddSignalR();

// Configurar SQLite con parámetros para manejar concurrencia y evitar bloqueos
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=data/domotica.db";
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString, sqlOptions => 
    {
        sqlOptions.CommandTimeout(30);
    }));
builder.Services.AddSingleton<SensorStateService>();
builder.Services.AddSingleton<SecurityStateService>();
builder.Services.AddSingleton<IDeviceEventBus, DeviceEventBus>();
builder.Services.AddSingleton<HomeModeService>();
builder.Services.AddSingleton<RuleEngineService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RuleEngineService>());
builder.Services.AddSingleton<IRuleEngine>(sp => sp.GetRequiredService<RuleEngineService>());
builder.Services.AddScoped<HomeElementsService>();
builder.Services.AddScoped<ScenesService>();
builder.Services.AddScoped<ICameraService, CameraService>();
builder.Services.AddScoped<ZigbeePropertyService>();
builder.Services.AddScoped<HistoryService>();
builder.Services.AddHostedService<HistoryCleanupService>();
builder.Services.AddSingleton<ZigbeePairingService>();
builder.Services.AddSingleton<IMqttService, MqttService>();
builder.Services.AddSingleton<IOnvifService, OnvifService>();
builder.Services.AddHostedService(provider => (MqttService)provider.GetRequiredService<IMqttService>());
builder.Services.AddHttpClient<IMediaMtxService, MediaMtxService>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Errores no controlados: respuesta ProblemDetails uniforme.
// Si no hay conexión con el bróker MQTT se devuelve 503 en vez de 500.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var ex = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var (status, title) = ex is MqttNotConnectedException
        ? (StatusCodes.Status503ServiceUnavailable, "Bróker MQTT no disponible")
        : (StatusCodes.Status500InternalServerError, "Error interno del servidor");
    context.Response.StatusCode = status;
    await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
}));

// Inicializar el esquema de la BD una única vez al arranque
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Initialize();

    // Limpiar ValuesJson con valores booleanos incorrectos en propiedades binary
    // para que se recalculen en la próxima sincronización con zigbee2mqtt
    var badProps = db.DeviceProperties
        .Where(p => p.Type == "binary" &&
                    (p.ValuesJson == "[\"true\",\"false\"]" ||
                     p.ValuesJson == "[\"false\",\"true\"]"))
        .ToList();
    if (badProps.Count > 0)
    {
        foreach (var p in badProps) p.ValuesJson = null;
        db.SaveChanges();
    }
}

// ✅ IMPORTANTE: UseCors() DEBE ir antes de MapControllers()
#if DEBUG
app.UseCors("DomoticaPolicy");
#endif
app.MapHub<DomoticaHub>("/sensorhub");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    // En desarrollo, no redirigir a HTTPS para evitar problemas CORS
}

// Comentar en desarrollo para evitar problemas con CORS
// app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

// Necesario para las pruebas de integración (WebApplicationFactory<Program>)
public partial class Program { }
