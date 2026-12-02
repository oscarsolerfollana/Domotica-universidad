using System.Net.Http.Json;
using System.Text.Json;
using Domotica.API.Data;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Domotica.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Action = Domotica.Shared.Models.Action;

namespace Domotica.Tests.Integration;

/// <summary>
/// Pruebas del procesamiento de mensajes de Zigbee2MQTT: se inyectan mensajes tal y como
/// los publicaría Zigbee2MQTT y se comprueba el estado, la base de datos y las reglas.
/// </summary>
public class MqttProcessingTests : IClassFixture<DomoticaApiFactory>, IAsyncLifetime
{
    private readonly DomoticaApiFactory _factory;
    private MqttService _mqtt = null!;
    private RuleEngineService _engine = null!;

    private const string Puerta = "0x00158d0001a2b3c4";
    private const string Termo = "0x00158d0005d6e7f8";
    private const string Enchufe = "0x00124b0012345678";

    // Extracto de zigbee2mqtt/bridge/devices con tres dispositivos y el coordinador
    private const string BridgeDevices = """
    [
      { "ieee_address": "0x00124b0000000000", "friendly_name": "Coordinator", "type": "Coordinator" },
      { "ieee_address": "0x00158d0001a2b3c4", "friendly_name": "Puerta entrada", "type": "EndDevice",
        "definition": { "model": "MCCGQ11LM", "vendor": "Aqara", "description": "Door and window sensor",
          "exposes": [
            { "type": "binary", "property": "contact", "name": "contact", "access": 1 },
            { "type": "numeric", "property": "battery", "name": "battery", "access": 1, "unit": "%" } ] } },
      { "ieee_address": "0x00158d0005d6e7f8", "friendly_name": "Termo salon", "type": "EndDevice",
        "definition": { "model": "WSDCGQ11LM", "vendor": "Aqara", "description": "Temperature and humidity sensor",
          "exposes": [
            { "type": "numeric", "property": "temperature", "name": "temperature", "access": 1, "unit": "°C" },
            { "type": "numeric", "property": "humidity", "name": "humidity", "access": 1, "unit": "%" } ] } },
      { "ieee_address": "0x00124b0012345678", "friendly_name": "Luz entrada", "type": "Router",
        "definition": { "model": "S26R2ZB", "vendor": "SONOFF", "description": "Zigbee smart plug",
          "exposes": [
            { "type": "switch", "features": [
              { "type": "binary", "property": "state", "name": "state", "access": 7 } ] } ] } }
    ]
    """;

    public MqttProcessingTests(DomoticaApiFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        _factory.CreateAdminClient(); // arranca la API y crea la BD
        // Instancia real de MqttService (sin conectar al bróker) con los servicios de la API
        _mqtt = ActivatorUtilities.CreateInstance<MqttService>(_factory.Services);
        _engine = _factory.Services.GetRequiredService<RuleEngineService>();
        await _engine.StartAsync(CancellationToken.None);
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/bridge/devices", BridgeDevices);
    }

    public Task DisposeAsync() => _engine.StopAsync(CancellationToken.None);

    private AppDbContext NuevoContexto(out IServiceScope scope)
    {
        scope = _factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    [Fact]
    public async Task Bridge_devices_registra_los_dispositivos_y_sus_propiedades()
    {
        var db = NuevoContexto(out var scope);
        using (scope)
        {
            var ieees = await db.ZigbeeDevices.Select(d => d.IeeeAddress).ToListAsync();
            Assert.Equal(new[] { Enchufe, Puerta, Termo }.Order(), ieees.Order());   // sin el coordinador

            var props = await db.DeviceProperties.Where(p => p.DeviceId == Enchufe).Select(p => p.PropertyName).ToListAsync();
            Assert.Equal(["state"], props);   // la característica anidada del "switch"

            // Cada propiedad nueva se crea visible y no principal
            var ajustes = await db.DevicePropertySettings.ToListAsync();
            Assert.All(ajustes, a => { Assert.True(a.IsVisible); Assert.False(a.IsPrincipal); });
        }
    }

    [Fact]
    public async Task Si_un_dispositivo_desaparece_del_bridge_se_borra()
    {
        var sinTermo = JsonSerializer.Serialize(
            JsonSerializer.Deserialize<List<JsonElement>>(BridgeDevices)!
                .Where(e => e.GetProperty("ieee_address").GetString() != Termo));
        try
        {
            await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/bridge/devices", sinTermo);

            var db = NuevoContexto(out var scope);
            using (scope)
                Assert.False(await db.ZigbeeDevices.AnyAsync(d => d.IeeeAddress == Termo));
        }
        finally
        {
            await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/bridge/devices", BridgeDevices);
        }
    }

    [Fact]
    public async Task Un_mensaje_de_sensor_actualiza_el_estado_con_tipos_correctos_y_se_persiste()
    {
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Termo salon",
            """{ "temperature": 21.5, "humidity": 48, "linkquality": 120 }""");

        var estado = _factory.Services.GetRequiredService<SensorStateService>().GetAllSensorStates()["Termo salon"];
        Assert.Equal(nameof(DeviceKind.SensorTemperatura), estado.Type);
        Assert.Equal(21.5, Assert.IsType<double>(estado.Data["temperature"]));
        Assert.Equal(48.0, Assert.IsType<double>(estado.Data["humidity"]));
        Assert.False(estado.Data.ContainsKey("linkquality"));   // no es una propiedad declarada

        // Todas las propiedades del mensaje quedan guardadas (una fila por propiedad)
        var db = NuevoContexto(out var scope);
        using (scope)
        {
            var valores = await db.DevicePropertyValues.Where(v => v.DeviceId == Termo).ToListAsync();
            Assert.Contains(valores, v => v.PropertyName == "temperature");
            Assert.Contains(valores, v => v.PropertyName == "linkquality");
            Assert.Equal(valores.Count, valores.Select(v => v.PropertyName).Distinct().Count());
        }
    }

    [Fact]
    public async Task Las_marcas_de_tiempo_son_crecientes_aunque_lleguen_en_el_mismo_instante()
    {
        var estados = _factory.Services.GetRequiredService<SensorStateService>();
        var marcas = new List<long>();
        for (int i = 0; i < 20; i++)
        {
            await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Puerta entrada", $$"""{ "battery": {{50 + i}} }""");
            marcas.Add(estados.GetAllSensorStates()["Puerta entrada"].MonotonicTimestamp);
        }
        Assert.Equal(marcas.Order(), marcas);
        Assert.Equal(marcas.Count, marcas.Distinct().Count());
    }

    [Fact]
    public async Task Un_mensaje_de_un_dispositivo_desconocido_o_con_JSON_invalido_se_ignora()
    {
        var estados = _factory.Services.GetRequiredService<SensorStateService>();

        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/No existe", """{ "temperature": 30 }""");
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Termo salon", "{ esto no es json");

        Assert.False(estados.GetAllSensorStates().ContainsKey("No existe"));
    }

    [Fact]
    public async Task El_estado_de_emparejamiento_se_lee_de_bridge_info()
    {
        var pairing = _factory.Services.GetRequiredService<ZigbeePairingService>();

        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/bridge/info", """{ "permit_join": true }""");
        Assert.True(pairing.IsPairing);

        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/bridge/info", """{ "permit_join": false }""");
        Assert.False(pairing.IsPairing);
    }

    [Fact]
    public async Task El_historico_guarda_cada_cambio_de_valor_y_se_consulta_por_la_API()
    {
        // Mismo valor dos veces: solo se guarda una lectura; el cambio posterior añade otra
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Termo salon", """{ "temperature": 30.1 }""");
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Termo salon", """{ "temperature": 30.1 }""");
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Termo salon", """{ "temperature": 30.7, "linkquality": 80 }""");

        var db = NuevoContexto(out var scope);
        using (scope)
        {
            var lecturas = await db.PropertyReadings.Where(r => r.DeviceId == Termo && r.PropertyName == "temperature").ToListAsync();
            Assert.Single(lecturas, r => r.Value == "30.1");
            Assert.Single(lecturas, r => r.Value == "30.7" && r.NumericValue == 30.7);
            // linkquality no es una propiedad declarada: no entra en el histórico
            Assert.False(await db.PropertyReadings.AnyAsync(r => r.PropertyName == "linkquality"));
        }

        var http = _factory.CreateAdminClient();
        var series = await http.GetFromJsonAsync<List<HistorySeriesDto>>("api/history/series");
        var serie = Assert.Single(series!, s => s.DeviceId == Termo && s.PropertyName == "temperature");
        Assert.Equal("Termo salon", serie.DeviceName);
        Assert.Equal("°C", serie.Unit);

        var resultado = await http.GetFromJsonAsync<HistoryResultDto>($"api/history/{Termo}/temperature");
        Assert.Contains(resultado!.Points, p => p.NumericValue == 30.7);
        Assert.True(resultado.Max >= 30.7);
        Assert.Equal(resultado.Points.OrderBy(p => p.TimestampUtc).Select(p => p.TimestampUtc), resultado.Points.Select(p => p.TimestampUtc));
    }

    [Fact]
    public async Task El_historico_rechaza_un_intervalo_invertido_y_borra_las_lecturas_antiguas()
    {
        var http = _factory.CreateAdminClient();
        var r = await http.GetAsync($"api/history/{Termo}/temperature?from=2026-12-02T10:00:00Z&to=2026-12-01T10:00:00Z");
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, r.StatusCode);

        var db = NuevoContexto(out var scope);
        using (scope)
        {
            db.PropertyReadings.Add(new Domotica.API.Data.Entities.PropertyReading
            {
                DeviceId = Termo, PropertyName = "humidity", Value = "40", NumericValue = 40,
                TimestampUtc = DateTime.UtcNow.AddDays(-400)
            });
            await db.SaveChangesAsync();

            var history = scope.ServiceProvider.GetRequiredService<HistoryService>();
            var borradas = await history.PurgeAsync(DateTime.UtcNow.AddDays(-365));

            Assert.True(borradas >= 1);
            Assert.False(await db.PropertyReadings.AnyAsync(x => x.TimestampUtc < DateTime.UtcNow.AddDays(-365)));
        }
    }

    [Fact]
    public async Task De_extremo_a_extremo_abrir_la_puerta_publica_la_orden_al_enchufe()
    {
        // Regla: si la puerta se abre, encender la luz de la entrada
        var def = new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Puerta, Property = "contact", Value = "open" },
            Actions = [new Action { Kind = ActionKind.ControlDevice, DeviceId = Enchufe, Property = "state", Value = "ON" }]
        };
        var http = _factory.CreateAdminClient();
        (await http.PostAsJsonAsync("api/rules",
            new AutomationRuleDto { Name = "Luz entrada", Condition = JsonSerializer.Serialize(def), Enabled = true }))
            .EnsureSuccessStatusCode();

        int Ordenes() => _factory.Mqtt.Published.Count(m => m.Topic == "zigbee2mqtt/Luz entrada/set");
        var antes = Ordenes();

        // El primer valor recibido tras arrancar no dispara reglas (es el estado inicial)
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Puerta entrada", """{ "contact": true }""");
        Assert.Equal(antes, Ordenes());

        // Un mensaje repetido con el mismo valor tampoco
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Puerta entrada", """{ "contact": true }""");
        Assert.Equal(antes, Ordenes());

        // Se abre la puerta (contact=false): se publica la orden
        await _mqtt.ProcessIncomingForTestsAsync("zigbee2mqtt/Puerta entrada", """{ "contact": false }""");
        Assert.Equal(antes + 1, Ordenes());
        Assert.Equal("{\"state\":\"ON\"}", _factory.Mqtt.Published.Last(m => m.Topic == "zigbee2mqtt/Luz entrada/set").Payload);
    }
}
