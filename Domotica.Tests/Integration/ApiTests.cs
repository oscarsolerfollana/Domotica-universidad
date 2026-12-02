using System.Net;
using System.Net.Http.Json;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Domotica.Tests.Infra;
using Microsoft.Extensions.DependencyInjection;

namespace Domotica.Tests.Integration;

/// <summary>
/// Pruebas de la API REST de principio a fin: petición HTTP → controlador → servicio → SQLite.
/// Cada clase de pruebas recibe su propia API con su propia base de datos.
/// </summary>
public class HomeElementsApiTests : IClassFixture<DomoticaApiFactory>
{
    private readonly HttpClient _http;

    public HomeElementsApiTests(DomoticaApiFactory factory) => _http = factory.CreateAdminClient();

    private static SaveHomeElementRequest Puerta(string nombre) => new()
    {
        Name = nombre,
        ElementType = HomeElementType.Puerta,
        Bindings =
        [
            new SaveHomeElementBindingRequest
            {
                DevicePhysicalId = "0x00158d0001a2b3c4",
                PropertyName = "contact",
                Label = "Contacto",
                IsStateChangeProperty = true,
                StateValueOn = "false",
                StateValueOff = "true"
            }
        ]
    };

    [Fact]
    public async Task Crear_consultar_modificar_y_borrar_un_elemento()
    {
        // Crear
        var crear = await _http.PostAsJsonAsync("api/home-elements", Puerta("Puerta principal"));
        Assert.True(crear.IsSuccessStatusCode, await crear.Content.ReadAsStringAsync());
        var creado = (await crear.Content.ReadFromJsonAsync<HomeElementDto>())!;
        Assert.Equal("Puerta principal", creado.Name);
        Assert.Single(creado.Bindings);

        // Consultar
        var leido = await _http.GetFromJsonAsync<HomeElementDto>($"api/home-elements/{creado.Id}");
        Assert.Equal(HomeElementType.Puerta, leido!.ElementType);

        // Modificar: cambia el nombre y se queda sin vínculos
        var cambios = Puerta("Puerta del garaje");
        cambios.Bindings.Clear();
        var modificar = await _http.PutAsJsonAsync($"api/home-elements/{creado.Id}", cambios);
        Assert.Equal(HttpStatusCode.OK, modificar.StatusCode);
        var modificado = (await modificar.Content.ReadFromJsonAsync<HomeElementDto>())!;
        Assert.Equal("Puerta del garaje", modificado.Name);
        Assert.Empty(modificado.Bindings);

        // Borrar
        var borrar = await _http.DeleteAsync($"api/home-elements/{creado.Id}");
        Assert.True(borrar.IsSuccessStatusCode);
        var tras = await _http.GetAsync($"api/home-elements/{creado.Id}");
        Assert.Equal(HttpStatusCode.NotFound, tras.StatusCode);
    }

    [Fact]
    public async Task Modificar_o_borrar_un_elemento_inexistente_devuelve_404()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PutAsJsonAsync($"api/home-elements/{id}", Puerta("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync($"api/home-elements/{id}")).StatusCode);
    }
}

public class RulesApiTests : IClassFixture<DomoticaApiFactory>
{
    private readonly HttpClient _http;

    public RulesApiTests(DomoticaApiFactory factory) => _http = factory.CreateAdminClient();

    [Fact]
    public async Task Crear_listar_actualizar_y_borrar_una_regla()
    {
        var dto = new AutomationRuleDto { Name = "Aviso puerta", Condition = "{}", Action = "", Enabled = true };

        var crear = await _http.PostAsJsonAsync("api/rules", dto);
        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var creada = (await crear.Content.ReadFromJsonAsync<AutomationRuleDto>())!;

        var todas = await _http.GetFromJsonAsync<List<AutomationRuleDto>>("api/rules");
        Assert.Contains(todas!, r => r.Id == creada.Id);

        creada.Enabled = false;
        var actualizar = await _http.PutAsJsonAsync($"api/rules/{creada.Id}", creada);
        Assert.Equal(HttpStatusCode.OK, actualizar.StatusCode);
        Assert.False((await _http.GetFromJsonAsync<AutomationRuleDto>($"api/rules/{creada.Id}"))!.Enabled);

        Assert.Equal(HttpStatusCode.NoContent, (await _http.DeleteAsync($"api/rules/{creada.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"api/rules/{creada.Id}")).StatusCode);
    }
}

public class AlertsApiTests : IClassFixture<DomoticaApiFactory>
{
    private readonly HttpClient _http;

    public AlertsApiTests(DomoticaApiFactory factory) => _http = factory.CreateAdminClient();

    [Fact]
    public async Task Crear_y_descartar_alertas()
    {
        var a1 = new CreateAlertDto { Title = "Agua", Message = "Fuga en la cocina", Severity = AlertSeverity.Critical, RuleName = "Fuga" };
        var a2 = new CreateAlertDto { Title = "Puerta", Message = "Puerta abierta", RuleName = "Puerta" };

        var r1 = await _http.PostAsJsonAsync("api/alerts", a1);
        Assert.True(r1.IsSuccessStatusCode, await r1.Content.ReadAsStringAsync());
        var creada = (await r1.Content.ReadFromJsonAsync<AlertDto>())!;
        Assert.True((await _http.PostAsJsonAsync("api/alerts", a2)).IsSuccessStatusCode);

        // Descartar una
        var descartar = await _http.PatchAsync($"api/alerts/{creada.Id}/dismiss", null);
        Assert.True(descartar.IsSuccessStatusCode);
        var activas = await _http.GetFromJsonAsync<List<AlertDto>>("api/alerts");
        Assert.DoesNotContain(activas!, a => a.Id == creada.Id);

        // Descartar todas
        Assert.True((await _http.PostAsync("api/alerts/dismiss-all", null)).IsSuccessStatusCode);
        Assert.Empty((await _http.GetFromJsonAsync<List<AlertDto>>("api/alerts"))!);

        // Con all=true se siguen viendo las descartadas
        var historico = await _http.GetFromJsonAsync<List<AlertDto>>("api/alerts?all=true");
        Assert.True(historico!.Count >= 2);
        Assert.All(historico, a => Assert.True(a.Dismissed));
    }

    [Fact]
    public async Task Descartar_una_alerta_inexistente_devuelve_404()
        => Assert.Equal(HttpStatusCode.NotFound,
            (await _http.PatchAsync($"api/alerts/{Guid.NewGuid()}/dismiss", null)).StatusCode);
}

public class ScenesApiTests : IClassFixture<DomoticaApiFactory>
{
    private readonly HttpClient _http;

    public ScenesApiTests(DomoticaApiFactory factory) => _http = factory.CreateAdminClient();

    [Fact]
    public async Task Crear_renombrar_y_borrar_una_escena()
    {
        var crear = await _http.PostAsJsonAsync("api/scenes", new SaveSceneRequest { Name = "Noche" });
        Assert.True(crear.IsSuccessStatusCode);
        var escena = (await crear.Content.ReadFromJsonAsync<SceneDto>())!;

        var renombrar = await _http.PutAsJsonAsync($"api/scenes/{escena.Id}", new SaveSceneRequest { Name = "Vacaciones" });
        Assert.Equal("Vacaciones", (await renombrar.Content.ReadFromJsonAsync<SceneDto>())!.Name);

        Assert.True((await _http.DeleteAsync($"api/scenes/{escena.Id}")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"api/scenes/{escena.Id}")).StatusCode);
    }
}

public class ZigbeeApiTests : IClassFixture<DomoticaApiFactory>
{
    private readonly DomoticaApiFactory _factory;
    private readonly HttpClient _http;

    public ZigbeeApiTests(DomoticaApiFactory factory)
    {
        _factory = factory;
        _http = factory.CreateAdminClient();
    }

    [Fact]
    public async Task Enviar_una_orden_publica_en_el_tema_set_del_dispositivo()
    {
        _factory.Mqtt.Connected = true;
        var orden = new { friendlyName = "Enchufe salon", property = "state", value = "ON" };

        var r = await _http.PostAsJsonAsync("api/zigbee/set", orden);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(_factory.Mqtt.Published, m => m.Topic == "zigbee2mqtt/Enchufe salon/set" && m.Payload == "{\"state\":\"ON\"}");
    }

    [Fact]
    public async Task Enviar_una_orden_sin_bróker_devuelve_503()
    {
        _factory.Mqtt.Connected = false;
        try
        {
            var r = await _http.PostAsJsonAsync("api/zigbee/set", new { friendlyName = "Enchufe", property = "state", value = "ON" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        }
        finally
        {
            _factory.Mqtt.Connected = true;
        }
    }

    [Fact]
    public async Task Enviar_una_orden_sin_dispositivo_devuelve_400()
    {
        var r = await _http.PostAsJsonAsync("api/zigbee/set", new { friendlyName = "", property = "state", value = "ON" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Abrir_el_emparejamiento_publica_permit_join()
    {
        var r = await _http.PostAsync("api/zigbee/start-pairing", null);
        Assert.True(r.IsSuccessStatusCode);
        Assert.Contains(_factory.Mqtt.Published, m => m.Topic == "zigbee2mqtt/bridge/request/permit_join" && m.Payload.Contains("true"));
    }

    [Fact]
    public async Task Configurar_propiedades_visibles_de_un_dispositivo()
    {
        // Preparar un dispositivo con dos propiedades directamente en la BD
        const string ieee = "0x00124b0029a1b2c3";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ZigbeeDevices.Add(new ZigbeePhysicalDevice { IeeeAddress = ieee, FriendlyName = "Sensor salon", Description = "Temperature and humidity sensor" });
            db.DeviceProperties.Add(new DeviceProperty { DeviceId = ieee, PropertyName = "temperature", Label = "Temperature", Type = "numeric", Access = 1 });
            db.DeviceProperties.Add(new DeviceProperty { DeviceId = ieee, PropertyName = "linkquality", Label = "Link quality", Type = "numeric", Access = 1 });
            await db.SaveChangesAsync();
        }

        var props = await _http.GetFromJsonAsync<List<DevicePropertyDto>>($"api/zigbee/devices/{ieee}/properties");
        Assert.Equal(2, props!.Count);
        var temp = props.Single(p => p.PropertyName == "temperature");
        var lqi = props.Single(p => p.PropertyName == "linkquality");

        // Ocultar la calidad de enlace y marcar la temperatura como principal con otra etiqueta
        Assert.True((await _http.PostAsJsonAsync("api/zigbee/properties/settings",
            new SavePropertySettingsRequest { PropertyId = lqi.Id, IsVisible = false })).IsSuccessStatusCode);
        Assert.True((await _http.PostAsJsonAsync("api/zigbee/properties/settings",
            new SavePropertySettingsRequest { PropertyId = temp.Id, IsVisible = true, IsPrincipal = true, CustomLabel = "Temperatura" })).IsSuccessStatusCode);

        var visibles = await _http.GetFromJsonAsync<List<DevicePropertyDto>>($"api/zigbee/devices/{ieee}/properties/visible");
        var unica = Assert.Single(visibles!);
        Assert.Equal("temperature", unica.PropertyName);
        Assert.Equal("Temperatura", unica.Settings!.CustomLabel);
        Assert.True(unica.Settings.IsPrincipal);

        var todas = await _http.GetFromJsonAsync<List<DevicePropertyDto>>($"api/zigbee/devices/{ieee}/properties");
        Assert.False(todas!.Single(p => p.PropertyName == "linkquality").Settings!.IsVisible);
    }
}
