using Domotica.API;
using Domotica.API.Data;
using System.Threading.RateLimiting;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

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

// ── Seguridad (RNF06) ───────────────────────────────────────────────
// Claves de Data Protection junto a la base de datos: cifran las credenciales de las cámaras.
builder.Services.AddDataProtection()
    .SetApplicationName("Domotica")
    .PersistKeysToFileSystem(new DirectoryInfo(
        builder.Configuration["AppConfig:DataProtectionKeysPath"] ?? "data/keys"));
builder.Services.AddSingleton<ICredentialProtector, CredentialProtector>();

// Autenticación con tokens JWT y dos roles (Administrador y Residente)
builder.Services.AddSingleton<JwtKeyProvider>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtKeyProvider>((o, keys) =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = AuthService.Issuer,
            ValidAudience = AuthService.Issuer,
            IssuerSigningKey = keys.Key,
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        // El navegador no puede enviar cabeceras en el WebSocket de SignalR: el token va en la URL
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                var token = ctx.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/sensorhub"))
                    ctx.Token = token;
                return Task.CompletedTask;
            }
        };
    });
// Todo exige sesión salvo lo marcado con [AllowAnonymous]
builder.Services.AddAuthorization(o => o.FallbackPolicy =
    new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Como mucho 10 intentos de inicio de sesión por minuto y dirección IP
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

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

    // Cifrar las contraseñas de cámaras guardadas en claro por versiones anteriores
    var protector = scope.ServiceProvider.GetRequiredService<ICredentialProtector>();
    var enClaro = db.Cameras.AsEnumerable().Where(c => !string.IsNullOrEmpty(c.Password) && !protector.IsProtected(c.Password)).ToList();
    foreach (var c in enClaro) c.Password = protector.Protect(c.Password);
    if (enClaro.Count > 0) db.SaveChanges();
}

// ✅ IMPORTANTE: UseCors() DEBE ir antes de MapControllers()
#if DEBUG
app.UseCors("DomoticaPolicy");
#endif
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<DomoticaHub>("/sensorhub");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    // En desarrollo, no redirigir a HTTPS para evitar problemas CORS
}

// Comentar en desarrollo para evitar problemas con CORS
// app.UseHttpsRedirection();

app.MapControllers();

app.Run();

// Necesario para las pruebas de integración (WebApplicationFactory<Program>)
public partial class Program { }
