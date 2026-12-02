using Domotica.API.Data;
using System.Net.Http.Headers;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Domotica.Tests.Infra;

/// <summary>
/// Levanta la API completa en memoria con:
/// - una base de datos SQLite en memoria (propia de cada instancia),
/// - el servicio MQTT sustituido por <see cref="FakeMqttService"/>,
/// - sin servicios en segundo plano (el motor de reglas se arranca a mano cuando una prueba lo necesita).
/// </summary>
public class DomoticaApiFactory : WebApplicationFactory<Program>
{
    // La conexión se mantiene abierta mientras dure la fábrica: si se cierra, la BD en memoria desaparece.
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public FakeMqttService Mqtt { get; } = new();

    private readonly string _keysDir = Path.Combine(Path.GetTempPath(), "domotica-tests-" + Guid.NewGuid().ToString("N"));

    public DomoticaApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth:JwtKey", "clave-de-pruebas-de-al-menos-32-caracteres-0123456789");
        builder.UseSetting("AppConfig:DataProtectionKeysPath", _keysDir);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));

            services.RemoveAll<IMqttService>();
            services.AddSingleton<IMqttService>(Mqtt);

            // Sin MqttService ni temporizadores en segundo plano durante las pruebas
            services.RemoveAll<IHostedService>();
        });
    }

    /// <summary>Cliente HTTP autenticado como administrador.</summary>
    public HttpClient CreateAdminClient() => CreateClientAs(Roles.Administrador);

    /// <summary>Cliente HTTP autenticado con un usuario del rol indicado (se crea si no existe).</summary>
    public HttpClient CreateClientAs(string role)
    {
        var client = CreateClient();
        using var scope = Services.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var nombre = "prueba-" + role.ToLowerInvariant();
        var user = db.Users.FirstOrDefault(u => u.Username == nombre)
                   ?? auth.CreateUserAsync(new CreateUserRequest { Username = nombre, Password = "contraseña-de-prueba", Role = role })
                          .GetAwaiter().GetResult();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.CreateToken(user).Token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            try { Directory.Delete(_keysDir, recursive: true); } catch (IOException) { }
        }
    }
}
