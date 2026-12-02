using System.Text;
using System.Threading.Channels;
using System.Text.Encodings.Web;
using System.Text.Json;
using Domotica.API.Data;
using Domotica.API.Models;
using Domotica.Shared;
using Domotica.Shared.Models;
using MQTTnet;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Domotica.API.Data.Entities;

namespace Domotica.API.Services;

public class MqttService : BackgroundService, IMqttService
{
    private readonly IMqttClient _client;
    private readonly MqttClientOptions _options;
    private readonly ILogger<MqttService> _logger;
    private readonly ZigbeePairingService _zigbeePairingService;
    private readonly SensorStateService _sensorStateService;
    private readonly IHubContext<DomoticaHub> _hubContext;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptions<AppConfig> _appConfig;
    private readonly IDeviceEventBus _eventBus;
    // Caché en memoria: "ieee:property" -> ultimo valor publicado (para detectar cambios reales)
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _lastKnownValues = new();
    private List<ZigbeeDevice> _devices = new();
    private TaskCompletionSource<bool>? _waitForDevicesUpdate;
    private TaskCompletionSource<bool>? _waitForRenameResponse;

    // Marca de tiempo monotónica basada en ticks UTC: crece siempre, también tras reiniciar la API,
    // así el cliente no descarta como "antiguos" los mensajes posteriores a un reinicio.
    private long _lastTimestamp = DateTime.UtcNow.Ticks;

    // Cola de mensajes recibidos. Un único consumidor los procesa en el orden de llegada,
    // lo que evita condiciones de carrera al actualizar el estado y la base de datos.
    private readonly Channel<ReceivedMessage> _queue = Channel.CreateUnbounded<ReceivedMessage>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    private CancellationToken _stoppingToken;

    private readonly record struct ReceivedMessage(string Topic, string Payload, long Timestamp);

    public MqttService(ILogger<MqttService> logger,
                       ZigbeePairingService zigbeePairingService,
                       SensorStateService sensorStateService,
                       IHubContext<DomoticaHub> hubContext,
                       IServiceProvider serviceProvider,
                       IOptions<AppConfig> appConfig,
                       IDeviceEventBus eventBus)
    {
        _logger = logger;
        _sensorStateService = sensorStateService;
        _hubContext = hubContext;
        _serviceProvider = serviceProvider;
        _appConfig = appConfig;
        _eventBus = eventBus;
        var factory = new MqttClientFactory();
        _client = factory.CreateMqttClient();

        var opciones = new MqttClientOptionsBuilder()
            .WithClientId("Domotica.API")
            .WithTcpServer(_appConfig.Value.MqttBrokerUrl, _appConfig.Value.MqttBrokerPort);
        if (!string.IsNullOrEmpty(_appConfig.Value.MqttUsername))
            opciones = opciones.WithCredentials(_appConfig.Value.MqttUsername, _appConfig.Value.MqttPassword);
        _options = opciones.Build();
        _zigbeePairingService = zigbeePairingService;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stoppingToken = stoppingToken;
        _client.ConnectedAsync += OnConnected;
        _client.ApplicationMessageReceivedAsync += OnMessageReceived;
        _client.DisconnectedAsync += OnDisconnected;

        await ConnectWithRetryAsync(stoppingToken);

        try
        {
            // Consumidor único de la cola: procesa los mensajes de uno en uno y en orden
            await foreach (var msg in _queue.Reader.ReadAllAsync(stoppingToken))
                await ProcessMessage(msg);
        }
        catch (OperationCanceledException) { }

        if (_client.IsConnected)
            await _client.DisconnectAsync();
    }

    private async Task ConnectWithRetryAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _client.ConnectAsync(_options, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "[MQTT] No se pudo conectar al broker. Reintentando en 10 s…");
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    private async Task OnConnected(MqttClientConnectedEventArgs arg)
    {
        _logger.LogInformation("[MQTT] Conectado al bróker");

        try
        {
            await SubscribeAsync("zigbee2mqtt/#");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] No se pudo suscribir a zigbee2mqtt/#");
        }
    }

    private async Task OnDisconnected(MqttClientDisconnectedEventArgs arg)
    {
        // Durante el apagado de la aplicación no se reconecta
        if (_stoppingToken.IsCancellationRequested)
            return;

        _logger.LogWarning("[MQTT] Desconectado del bróker. Reconectando en 5 s…");
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), _stoppingToken);
            await _client.ReconnectAsync(_stoppingToken);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] Error al reconectar. Se reintentará en la próxima desconexión.");
        }
    }

    private Task OnMessageReceived(MqttApplicationMessageReceivedEventArgs e)
    {
        // Se copian topic y payload en el momento de recibirlos (el búfer del cliente se reutiliza)
        var msg = new ReceivedMessage(
            e.ApplicationMessage.Topic,
            Encoding.UTF8.GetString(e.ApplicationMessage.Payload),
            NextTimestamp());

        _queue.Writer.TryWrite(msg);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Procesa un mensaje como si acabara de llegar del bróker. Solo lo usan las pruebas
    /// (visible para Domotica.Tests mediante InternalsVisibleTo) para no necesitar Mosquitto.
    /// </summary>
    internal Task ProcessIncomingForTestsAsync(string topic, string payload)
        => ProcessMessage(new ReceivedMessage(topic, payload, NextTimestamp()));

    /// <summary>Devuelve una marca de tiempo estrictamente creciente (ticks UTC).</summary>
    private long NextTimestamp()
    {
        while (true)
        {
            var last = Interlocked.Read(ref _lastTimestamp);
            var next = Math.Max(last + 1, DateTime.UtcNow.Ticks);
            if (Interlocked.CompareExchange(ref _lastTimestamp, next, last) == last)
                return next;
        }
    }

    private async Task ProcessMessage(ReceivedMessage msg)
    {
        var monoTimestamp = msg.Timestamp;

        try
        {
            var topic = msg.Topic;
            var payload = msg.Payload;

            if (topic == "zigbee2mqtt/bridge/info")
            {
                using var doc = JsonDocument.Parse(payload);

                if (doc.RootElement.TryGetProperty("permit_join", out var permitJoin))
                {
                    bool isPairing = permitJoin.GetBoolean();
                    _zigbeePairingService.UpdatePairingState(isPairing);

                    // Notificar a los clientes para que recarguen el listado de dispositivos
                    await _hubContext.Clients.All.SendAsync("DevicesUpdated");
                }
            }
            else if (topic == "zigbee2mqtt/bridge/event")
            {
                using var doc = JsonDocument.Parse(payload);

                if (doc.RootElement.TryGetProperty("type", out var typeProp))
                {
                    var type = typeProp.GetString();

                    if (type == "device_joined")
                    {
                        var data = doc.RootElement.GetProperty("data");
                        var ieee = data.GetProperty("ieee_address").GetString();
                        var friendlyName = data.GetProperty("friendly_name").GetString();

                        _logger.LogInformation("Nuevo dispositivo unido: {Name}", friendlyName);
                    }
                }
            }
            else if (topic == "zigbee2mqtt/bridge/devices")
            {
                var devices = JsonSerializer.Deserialize<List<ZigbeeDevice>>(payload);

                if (devices != null)
                {
                    _devices = devices
                        .Where(d => d.type != "Coordinator") // opcional
                        .ToList();

                    await SyncDeviceKindsToDatabaseAsync(_devices);
                }
                _waitForDevicesUpdate?.TrySetResult(true);
            }
            else if (topic == "zigbee2mqtt/bridge/response/device/rename")
            {
                // Respuesta del rename (éxito o error)
                using var doc = JsonDocument.Parse(payload);

                if (doc.RootElement.TryGetProperty("status", out var statusProp))
                {
                    var status = statusProp.GetString();
                    if (status == "ok")
                    {
                        _logger.LogInformation("Dispositivo renombrado exitosamente");
                        _waitForRenameResponse?.TrySetResult(true);
                    }
                    else if (status == "error")
                    {
                        if (doc.RootElement.TryGetProperty("error", out var errorProp))
                        {
                            var errorMessage = errorProp.GetString() ?? "Error desconocido";
                            _logger.LogWarning("Error al renombrar dispositivo: {Error}", errorMessage);
                            _waitForRenameResponse?.TrySetException(new InvalidOperationException(errorMessage));
                        }
                        else
                        {
                            _waitForRenameResponse?.TrySetException(new InvalidOperationException("Error desconocido al renombrar dispositivo"));
                        }
                    }
                }
            }
            else if (topic.StartsWith("zigbee2mqtt/") && !topic.StartsWith("zigbee2mqtt/bridge"))
            {
                // Mensaje de dispositivo específico (ej: zigbee2mqtt/puerta_entrada, zigbee2mqtt/sensor_temperatura)
                var deviceName = topic.Replace("zigbee2mqtt/", "");
                await ProcessDeviceMessageAsync(deviceName, payload, monoTimestamp);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error procesando mensaje MQTT");
        }
    }

    /// <summary>
    /// Procesa un mensaje de un dispositivo específico, actualiza el estado en SensorStateService
    /// y notifica a los clientes del dashboard a través de SignalR
    /// </summary>
    private async Task ProcessDeviceMessageAsync(string deviceName, string payload, long monoTimestamp)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            var messageTimestamp = DateTime.UtcNow;

            ZigbeePhysicalDevice? device;
            List<DeviceProperty> properties;

            using (var scope = _serviceProvider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                device = await db.ZigbeeDevices
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.FriendlyName == deviceName);

                if (device == null)
                {
                    _logger.LogDebug("Dispositivo {DeviceName} no encontrado en la base de datos, ignorando mensaje", deviceName);
                    return;
                }

                properties = await db.DeviceProperties
                    .AsNoTracking()
                    .Where(c => c.DeviceId == device.IeeeAddress && c.Access != 4)
                    .ToListAsync();
            }

            // Construir el diccionario de datos dinámicamente a partir de las properties
            var data = new Dictionary<string, object>();

            foreach (var prop in properties)
            {
                if (!root.TryGetProperty(prop.PropertyName, out var element))
                    continue;

                object? value = prop.Type switch
                {
                    "numeric" => element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var d)
                                    ? d
                                    : (object?)element.ToString(),
                    "binary"  => element.ValueKind == JsonValueKind.True  ? true  :
                                 element.ValueKind == JsonValueKind.False ? false :
                                 element.GetString()?.Equals("ON", StringComparison.OrdinalIgnoreCase),
                    "enum" or "text" => element.ValueKind == JsonValueKind.Number
                                        ? (element.TryGetInt64(out var l) ? l : element.GetDouble())
                                        : element.ValueKind == JsonValueKind.True  ? (object?)true
                                        : element.ValueKind == JsonValueKind.False ? false
                                        : element.GetString(),
                    _                => element.ToString()
                };

                if (value is not null)
                    data[prop.PropertyName] = value;
            }

            if (data.Count > 0)
            {
                var updatedState = new SensorStateData
                {
                    Name              = deviceName,
                    Type              = DeviceKindHelper.FromDescription(device.Description).ToString(),
                    LastUpdate        = messageTimestamp,
                    MonotonicTimestamp = monoTimestamp,
                    Data              = data
                };

                _sensorStateService.SetSensorState(deviceName, updatedState);

                await _hubContext.Clients.All.SendAsync("SensorStateUpdated", updatedState);
                _logger.LogInformation(
                    "Dispositivo {DeviceName} ({Kind}) actualizado: {Count} propiedades",
                    deviceName, DeviceKindHelper.FromDescription(device.Description), data.Count);

                // Publicar en el bus de eventos solo cuando el valor cambia realmente
                // (los valores iniciales al arrancar no deben disparar reglas)
                var busTs = messageTimestamp;
                foreach (var kv in data)
                {
                    var cacheKey = $"{device.IeeeAddress}:{kv.Key}";
                    var newVal   = kv.Value.ToString() ?? string.Empty;

                    if (_lastKnownValues.TryGetValue(cacheKey, out var prevVal))
                    {
                        // Ya teníamos un valor previo: solo publicamos si cambió
                        if (prevVal != newVal)
                        {
                            _lastKnownValues[cacheKey] = newVal;
                            await _eventBus.PublishDeviceStateAsync(new DeviceStateEvent(
                                DeviceId:     device.IeeeAddress,
                                FriendlyName: deviceName,
                                Property:     kv.Key,
                                Value:        kv.Value,
                                Timestamp:    busTs));
                        }
                    }
                    else
                    {
                        // Primera vez que vemos esta propiedad: guardamos pero no disparamos
                        _lastKnownValues[cacheKey] = newVal;
                    }
                }
            }

            // ── Persistencia dinámica de todas las propiedades del payload ───
            await PersistDynamicPropertiesAsync(device.IeeeAddress, root, data);
        }
        catch (JsonException jsonEx)
        {
            _logger.LogWarning(jsonEx, "Error al parsear JSON del mensaje de dispositivo {DeviceName}", deviceName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error procesando mensaje de dispositivo {DeviceName}", deviceName);
        }
    }


    /// <summary>
    /// Persiste dinámicamente todas las propiedades del payload JSON de un dispositivo
    /// en la tabla DevicePropertyValues (upsert por DeviceId + PropertyName).
    /// </summary>
    private async Task PersistDynamicPropertiesAsync(string ieeeAddress, JsonElement root,
                                                     IReadOnlyDictionary<string, object> declaredValues)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var now = DateTime.UtcNow;

            var propNames = root.EnumerateObject().Select(p => p.Name).ToList();

            // Una sola query para cargar todos los valores existentes del dispositivo
            var existingValues = await db.DevicePropertyValues
                .Where(v => v.DeviceId == ieeeAddress && propNames.Contains(v.PropertyName))
                .ToDictionaryAsync(v => v.PropertyName);

            foreach (var prop in root.EnumerateObject())
            {
                var value = prop.Value.ValueKind == JsonValueKind.String
                    ? prop.Value.GetString()
                    : prop.Value.ToString();

                // Histórico (RF15): una lectura por cada cambio de valor de una propiedad declarada
                if (declaredValues.TryGetValue(prop.Name, out var typed)
                    && (!existingValues.TryGetValue(prop.Name, out var previo) || previo.Value != value))
                {
                    db.PropertyReadings.Add(new Data.Entities.PropertyReading
                    {
                        DeviceId     = ieeeAddress,
                        PropertyName = prop.Name,
                        Value        = value ?? string.Empty,
                        NumericValue = HistoryService.ToNumeric(typed),
                        TimestampUtc = now
                    });
                }

                if (existingValues.TryGetValue(prop.Name, out var existing))
                {
                    existing.Value        = value;
                    existing.UpdatedAtUtc = now;
                }
                else
                {
                    db.DevicePropertyValues.Add(new Data.Entities.DevicePropertyValue
                    {
                        DeviceId     = ieeeAddress,
                        PropertyName = prop.Name,
                        Value        = value,
                        UpdatedAtUtc = now
                    });
                }
            }

            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error persistiendo propiedades dinámicas para {IeeeAddress}", ieeeAddress);
        }
    }

    public async Task<List<ZigbeePhysicalDevice>> GetDevicesAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ZigbeeDevices.ToListAsync();
    }

    public async Task RemoveDeviceAsync(string ieee)
    {
        var payload = JsonSerializer.Serialize(new
        {
            id = ieee,
            force = true
        });

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _waitForDevicesUpdate = tcs;

        await PublishAsync("zigbee2mqtt/bridge/request/device/remove", payload);

        var timeoutTask = Task.Delay(5000);
        var completedTask = await Task.WhenAny(tcs.Task, timeoutTask);

        _waitForDevicesUpdate = null;

        if (completedTask == timeoutTask)
        {
            // ⏱ Timeout: no llegó bridge/devices en 5 segundos
            _logger.LogWarning("Timeout esperando bridge/devices tras eliminar dispositivo.");
        }
    }

    public async Task RenameDeviceAsync(string oldName, string newName)
    {
        var options = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true
        };

        var payload = JsonSerializer.Serialize(new
        {
            @from = oldName,
            to = newName
        }, options);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _waitForRenameResponse = tcs;

        await PublishAsync("zigbee2mqtt/bridge/request/device/rename", payload);

        var timeoutTask = Task.Delay(5000);
        var completedTask = await Task.WhenAny(tcs.Task, timeoutTask);

        _waitForRenameResponse = null;

        if (completedTask == timeoutTask)
        {
            _logger.LogWarning("Timeout esperando respuesta de rename para el dispositivo: {OldName} -> {NewName}", oldName, newName);
            throw new TimeoutException("No se recibió confirmación del rename en el tiempo esperado");
        }
        else if (completedTask.Status == TaskStatus.Faulted)
        {
            throw new Exception(completedTask?.Exception?.InnerException?.Message ?? completedTask?.Exception?.Message);
        }

        _logger.LogInformation("Dispositivo renombrado correctamente: {OldName} -> {NewName}", oldName, newName);
    }


    public async Task PublishAsync(string topic, string payload)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();

        if (!_client.IsConnected)
            throw new MqttNotConnectedException($"No hay conexión con el bróker MQTT; no se pudo publicar en {topic}");

        try
        {
            await _client.PublishAsync(message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] Error al publicar en {Topic}", topic);
            throw;
        }
    }

    public async Task SubscribeAsync(string topic)
    {
        try
        {
            await _client.SubscribeAsync(topic);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MQTT] Error al suscribirse a {Topic}", topic);
            throw;
        }
    }

    public async Task StartPairingAsync(int seconds = 60)
    {
        var payload = JsonSerializer.Serialize(new
        {
            value = true,
            time = seconds
        });

        await PublishAsync("zigbee2mqtt/bridge/request/permit_join", payload);
    }

    public async Task StopPairingAsync()
    {
        var payload = JsonSerializer.Serialize(new
        {
            value = false
        });

        await PublishAsync("zigbee2mqtt/bridge/request/permit_join", payload);
    }

    /// <summary>
    /// Sincroniza los DeviceKind de los dispositivos Zigbee en la base de datos
    /// y persiste las capacidades dinámicas derivadas de definition.exposes.
    /// </summary>
    private async Task SyncDeviceKindsToDatabaseAsync(List<ZigbeeDevice> devices)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var propertyService = scope.ServiceProvider.GetRequiredService<ZigbeePropertyService>();

        var existingIeees = await db.ZigbeeDevices
            .Select(d => d.IeeeAddress)
            .ToHashSetAsync();

        var incomingIeees = devices
            .Where(d => d.ieee_address != null)
            .Select(d => d.ieee_address!)
            .ToHashSet();

        // Eliminar solo los dispositivos que ya no reporta el bridge
        var toDelete = existingIeees.Except(incomingIeees).ToList();
        if (toDelete.Count > 0)
            await db.ZigbeeDevices
                .Where(d => toDelete.Contains(d.IeeeAddress))
                .ExecuteDeleteAsync();

        // Upsert: actualizar existentes, insertar nuevos
        foreach (var device in devices.Where(d => d.ieee_address != null && d.friendly_name != null))
        {
            var existing = await db.ZigbeeDevices
                .FirstOrDefaultAsync(d => d.IeeeAddress == device.ieee_address);

            if (existing != null)
            {
                existing.FriendlyName = device.friendly_name!;
                existing.Model        = device.definition?.model ?? string.Empty;
                existing.Vendor       = device.definition?.vendor ?? string.Empty;
                existing.Description  = device.definition?.description ?? string.Empty;
            }
            else
            {
                db.ZigbeeDevices.Add(new ZigbeePhysicalDevice
                {
                    IeeeAddress  = device.ieee_address!,
                    FriendlyName = device.friendly_name!,
                    Model        = device.definition?.model ?? string.Empty,
                    Vendor       = device.definition?.vendor ?? string.Empty,
                    Description  = device.definition?.description ?? string.Empty,
                    PairedAtUtc  = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync();

        // Sincronizar capacidades dinámicas usando los exposes ya deserializados en ZigbeeDevice
        foreach (var device in devices.Where(d => d.ieee_address != null && d.definition?.exposes != null))
        {
            try
            {
                var exposes = device.definition!.exposes!.Select(MapExposeDto).ToList();
                await propertyService.SyncPropertiesAsync(device.ieee_address!, exposes);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error sincronizando capacidades para {Device}", device.ieee_address);
            }
        }

        _logger.LogInformation("Dispositivos sincronizados en la base de datos ({Count} dispositivos)", devices.Count);
    }

    private static ZigbeeExpose MapExposeDto(ZigbeeDevice.ExposeDto e) => new()
    {
        Type     = e.type ?? string.Empty,
        Property = e.property,
        Name     = e.name,
        Access   = e.access,
        Unit     = e.unit,
        ValueMin = e.value_min,
        ValueMax = e.value_max,
        Values   = e.values,
        Label    = e.label,
        Features = e.features?.Select(MapExposeDto).ToList()
    };
}

/// <summary>Se lanza al intentar publicar sin conexión con el bróker.</summary>
public class MqttNotConnectedException(string message) : Exception(message);
