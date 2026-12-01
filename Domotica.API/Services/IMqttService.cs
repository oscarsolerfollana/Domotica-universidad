using Domotica.API.Data.Entities;
using Domotica.Shared;

namespace Domotica.API.Services
{
    public interface IMqttService
    {
        Task StartPairingAsync(int seconds = 60);
        Task StopPairingAsync();
        Task PublishAsync(string topic, string payload);
        Task<List<ZigbeePhysicalDevice>> GetDevicesAsync();
        Task RemoveDeviceAsync(string ieee);
        Task RenameDeviceAsync(string ieee, string friendlyName);
    }
}
