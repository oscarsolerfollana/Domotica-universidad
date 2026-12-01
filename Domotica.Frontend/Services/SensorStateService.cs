using System.Collections.Concurrent;
using System.Net.Http.Json;
using Domotica.Shared.Models;
using Action = System.Action;

namespace Domotica.Frontend.Services;

/// <summary>
/// Mantiene el estado centralizado de todos los sensores en el cliente.
/// Los estados iniciales se cargan vía REST y las actualizaciones llegan por SignalR.
/// En ambos casos se valida el timestamp monotónico para descartar mensajes obsoletos.
/// </summary>
public class SensorStateService
{
    private readonly ConcurrentDictionary<string, SensorStateData> _sensorStates = new();
    private readonly HttpClient _http;
    private readonly AlertService _alertService;

    public event System.Action? OnChange;

    /// <summary>Indica si los estados iniciales ya han sido cargados al menos una vez.</summary>
    public bool IsLoaded { get; private set; }

    public SensorStateService(DomoticaHubService hub, HttpClient http, AlertService alertService)
    {
        _http = http;
        _alertService = alertService;
        hub.SensorStateUpdated += OnSensorStateUpdated;
        hub.AlertCreated       += OnAlertCreated;
        hub.AlertDismissed     += OnAlertDismissed;
        hub.AllAlertsDismissed += OnAllAlertsDismissed;
    }

    /// <summary>
    /// Carga los estados iniciales de los sensores y las alertas activas desde la API REST
    /// en una única llamada a GET api/sensors/states.
    /// </summary>
    public async Task LoadInitialStatesAsync()
    {
        try
        {
            var data = await _http.GetFromJsonAsync<SensorsInitialDataDto>("api/sensors/states");
            if (data is null) return;

            foreach (var kvp in data.SensorStates)
            {
                var name  = kvp.Key;
                var state = kvp.Value;
                var local = new SensorStateData
                {
                    Name               = state.Name,
                    LastUpdate         = state.LastUpdate,
                    MonotonicTimestamp = state.MonotonicTimestamp,
                    Data               = state.Data
                };

                _sensorStates.AddOrUpdate(name, local, (_, existing) =>
                    local.MonotonicTimestamp >= existing.MonotonicTimestamp ? local : existing);
            }

            _alertService.LoadFromList(data.ActiveAlerts);

            IsLoaded = true;
            OnChange?.Invoke();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SensorStateService] Error cargando estados iniciales: {ex.Message}");
        }
    }

    /// <summary>
    /// Obtiene todos los estados actuales de los sensores.
    /// </summary>
    public Dictionary<string, SensorStateData> GetAllSensorStates()
        => new(_sensorStates);

    /// <summary>
    /// Obtiene el estado de un sensor concreto, o null si no existe.
    /// </summary>
    public SensorStateData? GetSensorState(string name)
        => _sensorStates.TryGetValue(name, out var state) ? state : null;

    /// <summary>
    /// Actualiza o inserta el estado de un sensor.
    /// </summary>
    public void SetSensorState(string sensorName, SensorStateData state)
    {
        _sensorStates.AddOrUpdate(sensorName, state, (_, existing) =>
            state.MonotonicTimestamp >= existing.MonotonicTimestamp ? state : existing);
        OnChange?.Invoke();
    }

    private void OnSensorStateUpdated(SensorStateData state)
    {
        if (state == null) return;

        _sensorStates.AddOrUpdate(state.Name, state, (_, existing) =>
        {
            if (state.MonotonicTimestamp < existing.MonotonicTimestamp)
                return existing;
            return state;
        });

        OnChange?.Invoke();
    }

    private void OnAlertCreated(AlertDto alert)
    {
        _alertService.AddFromSignalR(alert);
    }

    private void OnAlertDismissed(Guid alertId)
    {
        _alertService.RemoveAlert(alertId);
    }

    private void OnAllAlertsDismissed()
    {
        _alertService.ClearAlerts();
    }
}
