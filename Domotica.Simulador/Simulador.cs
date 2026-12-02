using System.Text.Json;
using System.Text.Json.Nodes;

namespace Domotica.Simulador;

/// <summary>
/// Simula Zigbee2MQTT para poder probar el sistema sin coordinador USB ni dispositivos reales.
/// Publica los mismos topics y con el mismo formato que Zigbee2MQTT 2.x:
///   zigbee2mqtt/bridge/state, bridge/info, bridge/devices (retenidos),
///   zigbee2mqtt/&lt;nombre&gt; con el estado de cada dispositivo,
/// y responde a las peticiones que envía la API:
///   &lt;nombre&gt;/set, bridge/request/permit_join, bridge/request/device/rename y device/remove.
/// </summary>
public class Simulador
{
    public const string Sonda = "Sonda medición";

    private readonly Opciones _o;
    private readonly Random _rnd = new();
    private readonly object _lock = new();
    private readonly List<Dispositivo> _dispositivos = Dispositivo.Iniciales();
    private readonly double _factor;
    private Mqtt _mqtt = null!;
    private bool _nuevoEmparejado;

    public Simulador(Opciones o)
    {
        _o = o;
        // --rapido 10 hace que todo ocurra 10 veces más deprisa (útil en demostraciones)
        _factor = Math.Max(0.1, double.TryParse(o.Texto("rapido", "SIM_RAPIDO", "1"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 1);
    }

    public async Task EjecutarAsync(CancellationToken ct)
    {
        await using var mqtt = new Mqtt(_o, "Domotica.Simulador",
            "zigbee2mqtt/+/set", "zigbee2mqtt/bridge/request/#");
        _mqtt = mqtt;
        mqtt.OnMessage = AlRecibirAsync;

        Console.WriteLine($"Simulador de Zigbee2MQTT → {_o.MqttHost}:{_o.MqttPort} (velocidad x{_factor})");
        await mqtt.ConectarAsync(ct, 2000);
        await PublicarPuenteAsync();
        foreach (var d in Copia()) await PublicarEstadoAsync(d);
        Console.WriteLine($"{_dispositivos.Count} dispositivos simulados publicados. Ctrl+C para salir.");

        await Task.WhenAll(
            Bucle(ct, 20, 30, TemperaturaAsync),
            Bucle(ct, 45, 90, PuertaAsync),
            Bucle(ct, 30, 60, MovimientoAsync),
            Bucle(ct, 30, 30, ConsumoAsync),
            Bucle(ct, 300, 300, PuenteVivoAsync));
    }

    // ─── Comportamiento periódico ─────────────────────────────────────────

    private async Task Bucle(CancellationToken ct, int minS, int maxS, Func<Task> accion)
    {
        while (!ct.IsCancellationRequested)
        {
            var espera = TimeSpan.FromSeconds(_rnd.Next(minS, maxS + 1) / _factor);
            try { await Task.Delay(espera, ct); } catch (OperationCanceledException) { return; }
            try { await accion(); }
            catch (Exception ex) { Console.WriteLine($"[simulador] {ex.Message}"); }
        }
    }

    private Task TemperaturaAsync() => Modificar("Temperatura salón", e =>
    {
        // Paseo aleatorio suave alrededor de 21 °C y 45 %
        var t = e["temperature"]!.GetValue<double>() + (_rnd.NextDouble() - 0.5) * 0.6;
        var h = e["humidity"]!.GetValue<double>() + (_rnd.NextDouble() - 0.5) * 2;
        e["temperature"] = Math.Round(Math.Clamp(t, 17, 26), 1);
        e["humidity"] = Math.Round(Math.Clamp(h, 30, 70), 0);
    });

    private Task PuertaAsync() => Modificar("Puerta entrada", e =>
        e["contact"] = !e["contact"]!.GetValue<bool>());

    private async Task MovimientoAsync()
    {
        await Modificar("Movimiento pasillo", e => e["occupancy"] = true);
        await Task.Delay(TimeSpan.FromSeconds(10 / _factor));
        await Modificar("Movimiento pasillo", e => e["occupancy"] = false);
    }

    private Task ConsumoAsync() => Modificar("Enchufe salón", e =>
    {
        var on = e["state"]!.GetValue<string>() == "ON";
        e["power"] = on ? Math.Round(55 + _rnd.NextDouble() * 10, 1) : 0;
        if (on) e["energy"] = Math.Round(e["energy"]!.GetValue<double>() + 0.01, 2);
    });

    private Task PuenteVivoAsync() => _mqtt.PublicarAsync("zigbee2mqtt/bridge/state", """{"state":"online"}""", retener: true);

    // ─── Peticiones de la API ─────────────────────────────────────────────

    private async Task AlRecibirAsync(string topic, string payload)
    {
        try
        {
            if (topic.EndsWith("/set") && !topic.StartsWith("zigbee2mqtt/bridge/"))
                await SetAsync(topic["zigbee2mqtt/".Length..^"/set".Length], payload);
            else if (topic == "zigbee2mqtt/bridge/request/permit_join")
                await PermitJoinAsync(payload);
            else if (topic == "zigbee2mqtt/bridge/request/device/rename")
                await RenombrarAsync(payload);
            else if (topic == "zigbee2mqtt/bridge/request/device/remove")
                await EliminarAsync(payload);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[simulador] Error procesando {topic}: {ex.Message}");
        }
    }

    private async Task SetAsync(string nombre, string payload)
    {
        var cambios = JsonNode.Parse(payload)!.AsObject();
        Dispositivo? d;
        lock (_lock) d = _dispositivos.FirstOrDefault(x => x.Nombre == nombre);
        if (d == null) return;

        // Un actuador real tarda unas decenas de milisegundos en confirmar
        await Task.Delay(_rnd.Next(30, 80));
        await Modificar(nombre, e =>
        {
            foreach (var (k, v) in cambios)
            {
                if (k == "state" && v?.GetValue<string>() is { } s)
                {
                    var actual = e["state"]?.GetValue<string>();
                    e["state"] = s.Equals("TOGGLE", StringComparison.OrdinalIgnoreCase)
                        ? (actual == "ON" ? "OFF" : "ON")
                        : s.ToUpperInvariant();
                    if (e.ContainsKey("power"))
                        e["power"] = e["state"]!.GetValue<string>() == "ON" ? 58.0 : 0.0;
                }
                else if (e.ContainsKey(k))
                {
                    e[k] = v?.DeepClone();
                }
            }
        });
        Console.WriteLine($"[simulador] {nombre} ← {payload}");
    }

    private async Task PermitJoinAsync(string payload)
    {
        var doc = JsonNode.Parse(payload)!;
        var activo = doc["value"]?.GetValue<bool>() ?? true;
        var tiempo = doc["time"]?.GetValue<int>() ?? 254;
        await _mqtt.PublicarAsync("zigbee2mqtt/bridge/response/permit_join",
            JsonSerializer.Serialize(new { data = new { time = activo ? tiempo : 0, value = activo }, status = "ok" }));
        await PublicarInfoAsync(activo);
        Console.WriteLine($"[simulador] Emparejamiento {(activo ? "abierto" : "cerrado")}");

        // La primera vez que se abre el emparejamiento se «une» un sensor nuevo a los pocos segundos
        if (activo && !_nuevoEmparejado)
        {
            _nuevoEmparejado = true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(4));
                var nuevo = Dispositivo.SensorAgua();
                lock (_lock) _dispositivos.Add(nuevo);
                await _mqtt.PublicarAsync("zigbee2mqtt/bridge/event", JsonSerializer.Serialize(new
                {
                    type = "device_joined",
                    data = new { friendly_name = nuevo.Nombre, ieee_address = nuevo.Ieee }
                }));
                await PublicarDispositivosAsync();
                await PublicarEstadoAsync(nuevo);
                Console.WriteLine($"[simulador] Se ha unido «{nuevo.Nombre}»");
            });
        }
    }

    private async Task RenombrarAsync(string payload)
    {
        var doc = JsonNode.Parse(payload)!;
        var desde = doc["from"]!.GetValue<string>();
        var hasta = doc["to"]!.GetValue<string>();
        string? error = null;
        lock (_lock)
        {
            var d = _dispositivos.FirstOrDefault(x => x.Nombre == desde || x.Ieee == desde);
            if (d == null) error = $"Device '{desde}' does not exist";
            else if (_dispositivos.Any(x => x.Nombre == hasta)) error = $"friendly_name '{hasta}' is already in use";
            else d.Nombre = hasta;
        }
        await _mqtt.PublicarAsync("zigbee2mqtt/bridge/response/device/rename", error == null
            ? JsonSerializer.Serialize(new { data = new { from = desde, to = hasta, homeassistant_rename = false }, status = "ok" })
            : JsonSerializer.Serialize(new { data = new { }, status = "error", error }));
        if (error == null) await PublicarDispositivosAsync();
    }

    private async Task EliminarAsync(string payload)
    {
        var id = JsonNode.Parse(payload)!["id"]!.GetValue<string>();
        int quitados;
        lock (_lock) quitados = _dispositivos.RemoveAll(x => x.Ieee == id || x.Nombre == id);
        await _mqtt.PublicarAsync("zigbee2mqtt/bridge/response/device/remove", quitados > 0
            ? JsonSerializer.Serialize(new { data = new { id, block = false, force = true }, status = "ok" })
            : JsonSerializer.Serialize(new { data = new { }, status = "error", error = $"Device '{id}' does not exist" }));
        await PublicarDispositivosAsync();
    }

    // ─── Publicación ──────────────────────────────────────────────────────

    private async Task Modificar(string nombre, Action<JsonObject> cambio)
    {
        Dispositivo? d;
        lock (_lock)
        {
            d = _dispositivos.FirstOrDefault(x => x.Nombre == nombre);
            if (d == null) return;
            cambio(d.Estado);
            d.Estado["linkquality"] = _rnd.Next(60, 200);
        }
        await PublicarEstadoAsync(d);
    }

    private Task PublicarEstadoAsync(Dispositivo d)
    {
        string json;
        lock (_lock) json = d.Estado.ToJsonString();
        return _mqtt.PublicarAsync($"zigbee2mqtt/{d.Nombre}", json);
    }

    private async Task PublicarPuenteAsync()
    {
        await _mqtt.PublicarAsync("zigbee2mqtt/bridge/state", """{"state":"online"}""", retener: true);
        await PublicarInfoAsync(false);
        await PublicarDispositivosAsync();
    }

    private Task PublicarInfoAsync(bool permitJoin) => _mqtt.PublicarAsync("zigbee2mqtt/bridge/info",
        JsonSerializer.Serialize(new
        {
            version = "2.6.0-simulado",
            coordinator = new { ieee_address = "0x00124b00ffff0000", type = "zStack3x0" },
            network = new { channel = 15, pan_id = 6754 },
            permit_join = permitJoin,
            log_level = "info"
        }), retener: true);

    private Task PublicarDispositivosAsync()
    {
        JsonArray lista;
        lock (_lock)
        {
            lista = new JsonArray(new JsonObject
            {
                ["ieee_address"] = "0x00124b00ffff0000",
                ["friendly_name"] = "Coordinator",
                ["type"] = "Coordinator",
                ["interview_completed"] = true,
                ["supported"] = true
            });
            foreach (var d in _dispositivos) lista.Add(d.ComoBridgeDevice());
        }
        return _mqtt.PublicarAsync("zigbee2mqtt/bridge/devices", lista.ToJsonString(), retener: true);
    }

    private List<Dispositivo> Copia() { lock (_lock) return _dispositivos.ToList(); }
}

/// <summary>Un dispositivo simulado: su descripción (como en bridge/devices) y su estado actual.</summary>
public class Dispositivo
{
    public required string Nombre { get; set; }
    public required string Ieee { get; init; }
    public required string Tipo { get; init; }           // EndDevice o Router
    public required string Modelo { get; init; }
    public required string Fabricante { get; init; }
    public required string Descripcion { get; init; }
    public required JsonArray Exposes { get; init; }
    public required JsonObject Estado { get; init; }

    public JsonObject ComoBridgeDevice() => new()
    {
        ["ieee_address"] = Ieee,
        ["friendly_name"] = Nombre,
        ["type"] = Tipo,
        ["power_source"] = Tipo == "Router" ? "Mains (single phase)" : "Battery",
        ["interview_completed"] = true,
        ["supported"] = true,
        ["definition"] = new JsonObject
        {
            ["model"] = Modelo,
            ["vendor"] = Fabricante,
            ["description"] = Descripcion,
            ["exposes"] = Exposes.DeepClone()
        }
    };

    private static JsonObject Binario(string p, string desc, object on, object off, int access = 1) => new()
    {
        ["type"] = "binary", ["name"] = p, ["property"] = p, ["access"] = access, ["description"] = desc,
        ["value_on"] = JsonValue.Create(on), ["value_off"] = JsonValue.Create(off)
    };

    private static JsonObject Numerico(string p, string desc, string unidad, double min, double max) => new()
    {
        ["type"] = "numeric", ["name"] = p, ["property"] = p, ["access"] = 1, ["description"] = desc,
        ["unit"] = unidad, ["value_min"] = min, ["value_max"] = max
    };

    private static JsonObject Bateria() => Numerico("battery", "Remaining battery in %", "%", 0, 100);
    private static JsonObject Enlace() => Numerico("linkquality", "Link quality (signal strength)", "lqi", 0, 255);

    public static List<Dispositivo> Iniciales() =>
    [
        new()
        {
            Nombre = "Puerta entrada", Ieee = "0xa4c1380000000001", Tipo = "EndDevice",
            Modelo = "TS0203", Fabricante = "Tuya", Descripcion = "Door sensor",
            Exposes = [Binario("contact", "Indicates if the contact is closed (= true) or open (= false)", false, true),
                       Binario("battery_low", "Indicates if the battery of this device is almost empty", true, false),
                       Bateria(), Enlace()],
            Estado = new() { ["contact"] = true, ["battery_low"] = false, ["battery"] = 87, ["linkquality"] = 120 }
        },
        new()
        {
            Nombre = "Temperatura salón", Ieee = "0xa4c1380000000002", Tipo = "EndDevice",
            Modelo = "TS0201", Fabricante = "Tuya", Descripcion = "Temperature & humidity sensor with display",
            Exposes = [Numerico("temperature", "Measured temperature value", "°C", -20, 60),
                       Numerico("humidity", "Measured relative humidity", "%", 0, 100),
                       Bateria(), Enlace()],
            Estado = new() { ["temperature"] = 21.4, ["humidity"] = 46.0, ["battery"] = 92, ["linkquality"] = 110 }
        },
        new()
        {
            Nombre = "Movimiento pasillo", Ieee = "0xa4c1380000000003", Tipo = "EndDevice",
            Modelo = "ZG-204ZL", Fabricante = "Tuya", Descripcion = "Human presence sensor",
            Exposes = [Binario("occupancy", "Indicates whether the device detected occupancy", true, false),
                       Bateria(), Enlace()],
            Estado = new() { ["occupancy"] = false, ["battery"] = 78, ["linkquality"] = 95 }
        },
        new()
        {
            Nombre = "Enchufe salón", Ieee = "0xa4c1380000000004", Tipo = "Router",
            Modelo = "TS011F_plug_1", Fabricante = "Tuya", Descripcion = "Smart plug (with power monitoring)",
            Exposes = [new JsonObject
                       {
                           ["type"] = "switch",
                           ["features"] = new JsonArray(Binario("state", "On/off state of the switch", "ON", "OFF", 7))
                       },
                       Numerico("power", "Instantaneous measured power", "W", 0, 3680),
                       Numerico("energy", "Sum of consumed energy", "kWh", 0, 100000),
                       Enlace()],
            Estado = new() { ["state"] = "OFF", ["power"] = 0.0, ["energy"] = 3.42, ["linkquality"] = 180 }
        },
        // Sensor de contacto que solo usa la herramienta de medición: el simulador nunca lo cambia
        new()
        {
            Nombre = Simulador.Sonda, Ieee = "0xa4c13800000000ff", Tipo = "EndDevice",
            Modelo = "TS0203", Fabricante = "Tuya", Descripcion = "Door sensor",
            Exposes = [Binario("contact", "Indicates if the contact is closed (= true) or open (= false)", false, true), Enlace()],
            Estado = new() { ["contact"] = true, ["linkquality"] = 150 }
        }
    ];

    public static Dispositivo SensorAgua() => new()
    {
        Nombre = "Fuga agua cocina", Ieee = "0xa4c1380000000005", Tipo = "EndDevice",
        Modelo = "TS0207_water_leak_detector", Fabricante = "Tuya", Descripcion = "Water leak detector",
        Exposes = [Binario("water_leak", "Indicates whether the device detected a water leak", true, false),
                   Bateria(), Enlace()],
        Estado = new() { ["water_leak"] = false, ["battery"] = 100, ["linkquality"] = 130 }
    };
}
