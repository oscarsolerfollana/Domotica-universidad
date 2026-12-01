using Domotica.Shared.Models;
using System.Net.Http.Json;

namespace Domotica.Frontend.Services;

public class AlertService
{
    private readonly HttpClient _http;
    private List<AlertDto> _alerts = new();

    public event System.Action? OnChange;

    public AlertService(HttpClient http)
    {
        _http = http;
    }

    public IReadOnlyList<AlertDto> ActiveAlerts => _alerts.Where(a => !a.Dismissed).ToList().AsReadOnly();

    public bool HasActiveAlerts => _alerts.Any(a => !a.Dismissed);

    /// <summary>
    /// Carga las alertas activas desde la API.
    /// </summary>
    public async Task LoadAsync()
    {
        try
        {
            _alerts = await _http.GetFromJsonAsync<List<AlertDto>>("api/alerts") ?? new();
            OnChange?.Invoke();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AlertService] Error cargando alertas: {ex.Message}");
        }
    }

    /// <summary>
    /// Inicializa la lista de alertas directamente desde un payload ya cargado (sin llamada HTTP extra).
    /// Usado por SensorStateService.LoadInitialStatesAsync para evitar una segunda petición.
    /// </summary>
    public void LoadFromList(IEnumerable<AlertDto> alerts)
    {
        _alerts = alerts.ToList();
        OnChange?.Invoke();
    }

    /// <summary>
    /// Inserta en memoria una alerta recibida en tiempo real vía SignalR (ya persistida en el back).
    /// </summary>
    public void AddFromSignalR(AlertDto alert)
    {
        _alerts.Insert(0, alert);
        OnChange?.Invoke();
    }

    /// <summary>
    /// Crea una nueva alerta en la base de datos.
    /// </summary>
    public async Task AddAlertAsync(string title, string message, AlertSeverity severity = AlertSeverity.Warning, string ruleName = "manual")
    {
        try
        {
            var dto = new CreateAlertDto { Title = title, Message = message, Severity = severity, RuleName = ruleName };
            var response = await _http.PostAsJsonAsync("api/alerts", dto);
            if (response.IsSuccessStatusCode)
            {
                var created = await response.Content.ReadFromJsonAsync<AlertDto>();
                if (created != null)
                {
                    _alerts.Insert(0, created);
                    OnChange?.Invoke();
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AlertService] Error creando alerta: {ex.Message}");
        }
    }

    /// <summary>
    /// Descarta una alerta por Id (persiste en BD).
    /// </summary>
    public async Task DismissAsync(Guid id)
    {
        try
        {
            var response = await _http.PatchAsync($"api/alerts/{id}/dismiss", null);
            if (response.IsSuccessStatusCode)
            {
                var updated = await response.Content.ReadFromJsonAsync<AlertDto>();
                var idx = _alerts.FindIndex(a => a.Id == id);
                if (idx >= 0 && updated != null)
                    _alerts[idx] = updated;
                OnChange?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AlertService] Error descartando alerta: {ex.Message}");
        }
    }

    /// <summary>
    /// Descarta todas las alertas activas.
    /// </summary>
    public async Task DismissAllAsync()
    {
        try
        {
            var response = await _http.PostAsync("api/alerts/dismiss-all", null);
            if (response.IsSuccessStatusCode)
                await LoadAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[AlertService] Error descartando todas las alertas: {ex.Message}");
        }
    }

    /// <summary>
    /// Elimina una alerta del listado local (sin hacer petición HTTP). Llamado por SignalR.
    /// </summary>
    public void RemoveAlert(Guid id)
    {
        var idx = _alerts.FindIndex(a => a.Id == id);
        if (idx >= 0)
        {
            _alerts.RemoveAt(idx);
            OnChange?.Invoke();
        }
    }

    /// <summary>
    /// Limpia todas las alertas del listado local (sin hacer petición HTTP). Llamado por SignalR.
    /// </summary>
    public void ClearAlerts()
    {
        _alerts.Clear();
        OnChange?.Invoke();
    }
}
