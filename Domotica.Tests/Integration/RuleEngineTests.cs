using System.Net.Http.Json;
using System.Text.Json;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Domotica.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Action = Domotica.Shared.Models.Action;

namespace Domotica.Tests.Integration;

/// <summary>
/// Pruebas del motor de reglas con la API real: se guarda una regla, se simula un evento
/// de dispositivo en el bus y se comprueba la acción (orden MQTT o alerta).
/// </summary>
public class RuleEngineTests : IClassFixture<DomoticaApiFactory>, IAsyncLifetime
{
    private readonly DomoticaApiFactory _factory;
    private readonly HttpClient _http;
    private RuleEngineService _engine = null!;
    private IDeviceEventBus _bus = null!;

    private const string Sensor = "0x00158d0001a2b3c4";
    private const string Enchufe = "0x00124b0012345678";

    public RuleEngineTests(DomoticaApiFactory factory)
    {
        _factory = factory;
        _http = factory.CreateAdminClient();
    }

    public async Task InitializeAsync()
    {
        _engine = _factory.Services.GetRequiredService<RuleEngineService>();
        _bus = _factory.Services.GetRequiredService<IDeviceEventBus>();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!await db.ZigbeeDevices.AnyAsync())
        {
            db.ZigbeeDevices.Add(new ZigbeePhysicalDevice { IeeeAddress = Sensor, FriendlyName = "Puerta entrada" });
            db.ZigbeeDevices.Add(new ZigbeePhysicalDevice { IeeeAddress = Enchufe, FriendlyName = "Luz entrada" });
            await db.SaveChangesAsync();
        }
        await _engine.StartAsync(CancellationToken.None);
    }

    public Task DisposeAsync() => _engine.StopAsync(CancellationToken.None);

    private async Task<Guid> GuardarReglaAsync(string nombre, RuleDefinition def)
    {
        var dto = new AutomationRuleDto { Name = nombre, Condition = JsonSerializer.Serialize(def), Enabled = true };
        var r = await _http.PostAsJsonAsync("api/rules", dto);
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<AutomationRuleDto>())!.Id;
    }

    private Task EventoAsync(string ieee, string nombre, string prop, object valor) =>
        _bus.PublishDeviceStateAsync(new DeviceStateEvent(ieee, nombre, prop, valor, DateTime.UtcNow));

    private List<(string Topic, string Payload)> Publicado(string topic) =>
        _factory.Mqtt.Published.Where(m => m.Topic == topic).ToList();

    [Fact]
    public async Task Abrir_la_puerta_enciende_la_luz()
    {
        await GuardarReglaAsync("Luz al abrir la puerta", new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Sensor, Property = "contact", Operator = "==", Value = "open" },
            Actions = [new Action { Kind = ActionKind.ControlDevice, DeviceId = Enchufe, Property = "state", Value = "ON" }]
        });
        var antes = Publicado("zigbee2mqtt/Luz entrada/set").Count;

        // contact=true (cerrada) no dispara; contact=false (abierta) sí
        await EventoAsync(Sensor, "Puerta entrada", "contact", true);
        Assert.Equal(antes, Publicado("zigbee2mqtt/Luz entrada/set").Count);

        await EventoAsync(Sensor, "Puerta entrada", "contact", false);
        var orden = Publicado("zigbee2mqtt/Luz entrada/set").Skip(antes).Single();
        Assert.Equal("{\"state\":\"ON\"}", orden.Payload);
    }

    [Fact]
    public async Task Una_temperatura_alta_crea_una_alerta()
    {
        await GuardarReglaAsync("Calor", new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Sensor, Property = "temperature", Operator = ">", Value = "30" },
            Actions = [new Action { Kind = ActionKind.Alert, NotifTitle = "Hace calor", NotifMessage = "Más de 30 °C", AlertSeverity = AlertSeverity.Warning }]
        });

        await EventoAsync(Sensor, "Puerta entrada", "temperature", 25.0);
        await EventoAsync(Sensor, "Puerta entrada", "temperature", 31.5);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var alertas = await db.Alerts.Where(a => a.Title == "Hace calor").ToListAsync();
        Assert.Single(alertas);
    }

    [Fact]
    public async Task Una_regla_desactivada_no_se_ejecuta()
    {
        var id = await GuardarReglaAsync("Desactivada", new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Sensor, Property = "occupancy", Value = "detected" },
            Actions = [new Action { Kind = ActionKind.ControlDevice, DeviceId = Enchufe, Property = "brightness", Value = "200" }]
        });
        var regla = await _http.GetFromJsonAsync<AutomationRuleDto>($"api/rules/{id}");
        regla!.Enabled = false;
        (await _http.PutAsJsonAsync($"api/rules/{id}", regla)).EnsureSuccessStatusCode();

        await EventoAsync(Sensor, "Puerta entrada", "occupancy", true);

        Assert.DoesNotContain(_factory.Mqtt.Published, m => m.Payload.Contains("brightness"));
    }

    [Fact]
    public async Task Las_reglas_de_elemento_ven_los_vinculos_creados_despues_de_la_regla()
    {
        // 1. Elemento "Ventana" sin vínculos todavía
        var crear = await _http.PostAsJsonAsync("api/home-elements",
            new SaveHomeElementRequest { Name = "Ventana", ElementType = HomeElementType.Ventana });
        var elemento = (await crear.Content.ReadFromJsonAsync<HomeElementDto>())!;

        // 2. Regla sobre el elemento: al abrirse la ventana, apagar el enchufe
        await GuardarReglaAsync("Ventana abierta", new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.ElementEvent, ElementId = elemento.Id.ToString(), ElementProp = "window_open", ElementValue = "true" },
            Actions = [new Action { Kind = ActionKind.ControlDevice, DeviceId = Enchufe, Property = "state", Value = "OFF" }]
        });

        // 3. Se vincula el sensor al elemento DESPUÉS de crear la regla
        var cambios = new SaveHomeElementRequest
        {
            Name = "Ventana",
            ElementType = HomeElementType.Ventana,
            Bindings = [new SaveHomeElementBindingRequest { DevicePhysicalId = Sensor, PropertyName = "window_open", Label = "Abierta" }]
        };
        (await _http.PutAsJsonAsync($"api/home-elements/{elemento.Id}", cambios)).EnsureSuccessStatusCode();

        // 4. El motor debe usar el vínculo nuevo sin reiniciar
        await EventoAsync(Sensor, "Puerta entrada", "window_open", true);
        Assert.Contains(_factory.Mqtt.Published, m => m.Topic == "zigbee2mqtt/Luz entrada/set" && m.Payload == "{\"state\":\"OFF\"}");
    }

    [Theory]
    [InlineData("False", true)]    // ventana abierta (contact=false): la regla se ejecuta
    [InlineData("True", false)]    // ventana cerrada: no se ejecuta
    public async Task La_condicion_por_estado_de_un_elemento_usa_el_ultimo_valor_guardado(string contactoVentana, bool seEjecuta)
    {
        var marca = Guid.NewGuid().ToString("N")[..8];
        var sensorVentana = "0xventana" + marca;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ZigbeeDevices.Add(new ZigbeePhysicalDevice { IeeeAddress = sensorVentana, FriendlyName = "Ventana " + marca });
            await db.SaveChangesAsync();
        }

        // Elemento "Ventana" vinculado al contacto de su sensor, con el último valor guardado
        var crear = await _http.PostAsJsonAsync("api/home-elements", new SaveHomeElementRequest
        {
            Name = "Ventana " + marca,
            ElementType = HomeElementType.Ventana,
            Bindings = [new SaveHomeElementBindingRequest { DevicePhysicalId = sensorVentana, PropertyName = "contact", Label = "Contacto" }]
        });
        var ventana = (await crear.Content.ReadFromJsonAsync<HomeElementDto>())!;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var previo = await db.DevicePropertyValues.FirstOrDefaultAsync(v => v.DeviceId == sensorVentana && v.PropertyName == "contact");
            if (previo == null)
                db.DevicePropertyValues.Add(new DevicePropertyValue { DeviceId = sensorVentana, PropertyName = "contact", Value = contactoVentana });
            else
                previo.Value = contactoVentana;
            await db.SaveChangesAsync();
        }

        // Regla: si el termostato pide calor Y la ventana está abierta, avisar
        await GuardarReglaAsync("Ventana abierta con calefacción " + marca, new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Sensor, Property = "running_state", Value = "heat" },
            Conditions = [new Condition { Kind = ConditionKind.ControlElement, ElementId = ventana.Id.ToString(), ElementProp = "contact", ElementOp = "==", ElementValue = "open" }],
            Actions = [new Action { Kind = ActionKind.Alert, NotifTitle = "Ventana abierta " + marca, NotifMessage = "Cierra la ventana" }]
        });

        await EventoAsync(Sensor, "Puerta entrada", "running_state", "heat");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(seEjecuta, await db.Alerts.AnyAsync(a => a.Title == "Ventana abierta " + marca));
        }
    }

    [Fact]
    public async Task Una_regla_con_JSON_invalido_no_impide_cargar_las_demas()
    {
        var invalida = new AutomationRuleDto { Name = "Rota", Condition = "{ esto no es json", Enabled = true };
        (await _http.PostAsJsonAsync("api/rules", invalida)).EnsureSuccessStatusCode();

        await GuardarReglaAsync("Valida", new RuleDefinition
        {
            Trigger = new Trigger { Kind = TriggerKind.DeviceEvent, DeviceId = Sensor, Property = "action", Value = "single" },
            Actions = [new Action { Kind = ActionKind.ControlDevice, DeviceId = Enchufe, Property = "state", Value = "TOGGLE" }]
        });

        await EventoAsync(Sensor, "Puerta entrada", "action", "single");
        Assert.Contains(_factory.Mqtt.Published, m => m.Payload == "{\"state\":\"TOGGLE\"}");
    }
}
