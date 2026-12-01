namespace Domotica.API.Services;

/// <summary>
/// Evento lanzado cuando cambia el estado de un dispositivo Zigbee.
/// </summary>
public record DeviceStateEvent(
    string DeviceId,        // IeeeAddress o FriendlyName
    string FriendlyName,
    string Property,        // "contact", "temperature", "occupancy", "state"…
    object Value,           // valor actual (bool, double, string)
    DateTime Timestamp);

/// <summary>
/// Evento lanzado cuando cambia el modo de la casa.
/// </summary>
public record HomeModeChangedEvent(
    HomeMode OldMode,
    HomeMode NewMode,
    DateTime Timestamp);

/// <summary>
/// Bus de eventos en memoria para comunicar cambios de dispositivos y modo al motor de reglas.
/// </summary>
public interface IDeviceEventBus
{
    event Func<DeviceStateEvent, Task>?    OnDeviceStateChanged;
    event Func<HomeModeChangedEvent, Task>? OnHomeModeChanged;

    Task PublishDeviceStateAsync(DeviceStateEvent evt);
    Task PublishHomeModeAsync(HomeModeChangedEvent evt);
}

public class DeviceEventBus : IDeviceEventBus
{
    public event Func<DeviceStateEvent, Task>?    OnDeviceStateChanged;
    public event Func<HomeModeChangedEvent, Task>? OnHomeModeChanged;

    public async Task PublishDeviceStateAsync(DeviceStateEvent evt)
    {
        var handlers = OnDeviceStateChanged;
        if (handlers == null) return;
        foreach (var h in handlers.GetInvocationList().Cast<Func<DeviceStateEvent, Task>>())
            await h(evt);
    }

    public async Task PublishHomeModeAsync(HomeModeChangedEvent evt)
    {
        var handlers = OnHomeModeChanged;
        if (handlers == null) return;
        foreach (var h in handlers.GetInvocationList().Cast<Func<HomeModeChangedEvent, Task>>())
            await h(evt);
    }
}
