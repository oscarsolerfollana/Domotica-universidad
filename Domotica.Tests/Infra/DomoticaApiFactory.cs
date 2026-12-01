using Domotica.API.Data;
using Domotica.API.Services;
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

    public DomoticaApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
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

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
