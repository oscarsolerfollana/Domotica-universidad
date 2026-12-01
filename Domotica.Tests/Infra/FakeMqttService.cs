using System.Collections.Concurrent;
using Domotica.API.Data.Entities;
using Domotica.API.Services;

namespace Domotica.Tests.Infra;

/// <summary>
/// Sustituto del servicio MQTT para las pruebas: no necesita bróker y guarda lo que se publica.
/// </summary>
public class FakeMqttService : IMqttService
{
    public ConcurrentQueue<(string Topic, string Payload)> Published { get; } = new();

    /// <summary>Si es false, PublishAsync se comporta como si el bróker estuviera caído.</summary>
    public bool Connected { get; set; } = true;

    public Task PublishAsync(string topic, string payload)
    {
        if (!Connected)
            throw new MqttNotConnectedException($"Sin conexión con el bróker ({topic})");
        Published.Enqueue((topic, payload));
        return Task.CompletedTask;
    }

    public Task StartPairingAsync(int seconds = 60) =>
        PublishAsync("zigbee2mqtt/bridge/request/permit_join", $"{{\"value\":true,\"time\":{seconds}}}");

    public Task StopPairingAsync() =>
        PublishAsync("zigbee2mqtt/bridge/request/permit_join", "{\"value\":false}");

    public Task<List<ZigbeePhysicalDevice>> GetDevicesAsync() => Task.FromResult(new List<ZigbeePhysicalDevice>());

    public Task RemoveDeviceAsync(string ieee) => Task.CompletedTask;

    public Task RenameDeviceAsync(string ieee, string friendlyName) => Task.CompletedTask;
}
