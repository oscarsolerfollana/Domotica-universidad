using System.Text.Json;
using Domotica.API.Models;
using Domotica.Shared;
using Domotica.Shared.Models;

namespace Domotica.Tests.Unit;

/// <summary>Pruebas de la interpretación de los datos que publica Zigbee2MQTT.</summary>
public class ZigbeeModelTests
{
    [Theory]
    [InlineData("Aqara door & window contact sensor", DeviceKind.SensorPuerta)]
    [InlineData("Motion sensor", DeviceKind.SensorMovimiento)]
    [InlineData("Water leak sensor", DeviceKind.SensorInundacion)]
    [InlineData("Smart plug (with power monitoring)", DeviceKind.ActuatorEnchufe)]
    [InlineData("Temperature and humidity sensor", DeviceKind.SensorTemperatura)]
    [InlineData("Thermostatic radiator valve", DeviceKind.ActuadorTermostato)]
    [InlineData("Universal IR remote", DeviceKind.Infrarrojo)]
    [InlineData(null, DeviceKind.SensorPuerta)]
    public void DeviceKindHelper_deduce_el_tipo_por_la_descripcion(string? descripcion, DeviceKind esperado)
        => Assert.Equal(esperado, DeviceKindHelper.FromDescription(descripcion));

    [Fact]
    public void DeviceKindHelper_IR_solo_como_palabra_completa()
        => Assert.NotEqual(DeviceKind.Infrarrojo, DeviceKindHelper.FromDescription("Wireless mini switch"));

    [Fact]
    public void Flatten_hoja_se_devuelve_tal_cual()
    {
        var expose = new ZigbeeExpose { Type = "numeric", Property = "temperature" };
        Assert.Single(expose.Flatten(), e => e.Property == "temperature");
    }

    [Fact]
    public void Flatten_switch_devuelve_sus_caracteristicas()
    {
        // Un enchufe expone "switch" con la característica "state" anidada
        var expose = new ZigbeeExpose
        {
            Type = "switch",
            Features = [new ZigbeeExpose { Type = "binary", Property = "state", Access = 7 }]
        };

        var props = expose.Flatten().Select(e => e.Property).ToList();
        Assert.Equal(["state"], props);
    }

    [Fact]
    public void Flatten_composite_sin_property_usa_el_nombre_y_devuelve_tambien_las_hojas()
    {
        var expose = new ZigbeeExpose
        {
            Type = "composite",
            Name = "color_xy",
            Features =
            [
                new ZigbeeExpose { Type = "numeric", Property = "x" },
                new ZigbeeExpose { Type = "numeric", Property = "y" }
            ]
        };

        var props = expose.Flatten().Select(e => e.Property).ToList();
        Assert.Equal(["color_xy", "x", "y"], props);
    }

    [Fact]
    public void CanWrite_depende_del_bit_2_de_access()
    {
        Assert.True(new ZigbeeExpose { Access = 7 }.CanWrite);
        Assert.False(new ZigbeeExpose { Access = 5 }.CanWrite);
    }

    [Fact]
    public void ZigbeeDevice_se_deserializa_desde_bridge_devices()
    {
        // Fragmento real (simplificado) de zigbee2mqtt/bridge/devices
        const string json = """
        [{
          "ieee_address": "0x00158d0001a2b3c4",
          "friendly_name": "Puerta entrada",
          "type": "EndDevice",
          "definition": {
            "model": "MCCGQ11LM",
            "vendor": "Aqara",
            "description": "Door and window sensor",
            "exposes": [
              { "type": "binary", "property": "contact", "name": "contact", "access": 1,
                "value_on": false, "value_off": true },
              { "type": "numeric", "property": "battery", "name": "battery", "access": 1, "unit": "%",
                "value_min": 0, "value_max": 100 }
            ]
          }
        }]
        """;

        var devices = JsonSerializer.Deserialize<List<ZigbeeDevice>>(json)!;

        var d = Assert.Single(devices);
        Assert.Equal("Puerta entrada", d.friendly_name);
        Assert.Equal("Aqara", d.definition!.vendor);
        Assert.Equal(2, d.definition.exposes!.Count);
        Assert.Equal(DeviceKind.SensorPuerta, DeviceKindHelper.FromDescription(d.definition.description));
    }
}

/// <summary>Clasificación de dispositivos a partir de la descripción de Zigbee2MQTT.</summary>
public class DeviceKindHelperTests
{
    [Theory]
    [InlineData("Door sensor", DeviceKind.SensorPuerta)]
    [InlineData("Temperature & humidity sensor with display", DeviceKind.SensorTemperatura)]
    [InlineData("Motion sensor", DeviceKind.SensorMovimiento)]
    [InlineData("Human presence sensor", DeviceKind.SensorMovimiento)]
    [InlineData("Water leak detector", DeviceKind.SensorInundacion)]
    [InlineData("Smart plug (with power monitoring)", DeviceKind.ActuatorEnchufe)]
    public void Clasifica_el_dispositivo_por_su_descripcion(string descripcion, DeviceKind esperado)
        => Assert.Equal(esperado, DeviceKindHelper.FromDescription(descripcion));
}
