using System.Collections.Concurrent;

namespace Domotica.API.Services
{
    /// <summary>
    /// Servicio que mantiene el estado centralizado de todos los sensores
    /// Con validación de timestamp y sincronización thread-safe
    /// </summary>
    public class SensorStateService
    {
        private readonly ConcurrentDictionary<string, SensorStateData> _sensorStates;
        private readonly SemaphoreSlim _updateSemaphore;
        private readonly ILogger<SensorStateService> _logger;
        private readonly IDeviceEventBus _eventBus;

        public SensorStateService(ILogger<SensorStateService> logger, IDeviceEventBus eventBus)
        {
            _sensorStates = new ConcurrentDictionary<string, SensorStateData>();
            _updateSemaphore = new SemaphoreSlim(1, 1);
            _logger = logger;
            _eventBus = eventBus;
        }

        /// <summary>
        /// Obtiene todos los estados de los sensores
        /// </summary>
        public Dictionary<string, SensorStateData> GetAllSensorStates()
        {
            return new Dictionary<string, SensorStateData>(_sensorStates);
        }

        /// <summary>
        /// Actualiza el estado de cualquier dispositivo de forma genérica (sin lógica por tipo).
        /// </summary>
        public void SetSensorState(string sensorName, SensorStateData state)
        {
            _sensorStates.AddOrUpdate(sensorName, state, (_, _) => state);
        }
    }

    /// <summary>
    /// Representa el estado completo de un sensor con todos sus datos
    /// </summary>
    public class SensorStateData
    {
        /// <summary>
        /// Nombre del sensor
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Tipo de sensor (Door, TemperatureSensor, Socket, etc.)
        /// </summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// Última vez que se actualizó el estado (timestamp del mensaje MQTT)
        /// </summary>
        public DateTime LastUpdate { get; set; }

        /// <summary>
        /// Marca de tiempo monotónica (ticks UTC, estrictamente creciente) asignada al recibir el mensaje MQTT.
        /// Permite al cliente descartar mensajes llegados fuera de orden.
        /// </summary>
        public long MonotonicTimestamp { get; set; }

        /// <summary>
        /// Datos espec
        /// </summary>
        public Dictionary<string, object> Data { get; set; } = new();
    }
}
