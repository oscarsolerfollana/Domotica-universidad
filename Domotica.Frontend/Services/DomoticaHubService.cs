using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.Components;
using Domotica.Shared.Models;
using Domotica.Frontend.Configuration;
using Microsoft.Extensions.Options;

namespace Domotica.Frontend.Services
{
    public class DomoticaHubService : IAsyncDisposable
    {
        private readonly NavigationManager _navigationManager;
        private readonly ILogger<DomoticaHubService> _logger;
        private readonly IOptions<AppConfig> _appConfig;
        private HubConnection? _hubConnection;
        private string hubUrl = string.Empty;
        // Evita que dos llamadas simultáneas a ConnectAsync creen dos conexiones
        private readonly SemaphoreSlim _connectLock = new(1, 1);

        private readonly AuthStateService _auth;

        public DomoticaHubService(NavigationManager navigationManager, ILogger<DomoticaHubService> logger, IOptions<AppConfig> appConfig,
                                  AuthStateService auth)
        {
            _navigationManager = navigationManager;
            _logger = logger;
            _appConfig = appConfig;
            _auth = auth;
        }

        public HubConnectionState? State => _hubConnection?.State;

        public async Task ConnectAsync()
        {
            await _connectLock.WaitAsync();
            try
            {
                if (_hubConnection is not null)
                {
                    // La conexión ya existe (conectada, conectando o reconectando).
                    // Solo se vuelve a arrancar si se cerró del todo, sin registrar otra vez los handlers.
                    if (_hubConnection.State == HubConnectionState.Disconnected)
                        await _hubConnection.StartAsync();
                    return;
                }

                hubUrl = _appConfig.Value.HubUrl;

                // Si la URL es relativa, construir la URL completa
                if (!hubUrl.StartsWith("http"))
                {
                    hubUrl = $"{_navigationManager.BaseUri.TrimEnd('/')}{hubUrl}";
                }

                _hubConnection = new HubConnectionBuilder()
                // El navegador no admite cabeceras en el WebSocket: el token viaja como access_token
                .WithUrl(hubUrl, o => o.AccessTokenProvider = () => Task.FromResult(_auth.Token))
                .WithAutomaticReconnect(new[] {
                    TimeSpan.Zero,
                    TimeSpan.FromSeconds(2),
                    TimeSpan.FromSeconds(5),
                    TimeSpan.FromSeconds(10),
                    TimeSpan.FromSeconds(30),
                    TimeSpan.FromSeconds(60),
                    TimeSpan.FromSeconds(60)
                })
                .Build();

                // Eventos de conexión
                _hubConnection.Reconnecting += OnReconnecting;
                _hubConnection.Reconnected += OnReconnected;
                _hubConnection.Closed += OnClosed;

                // Registrar handlers
                _hubConnection.On<SensorStateData>("SensorStateUpdated", OnSensorStateUpdated);
                _hubConnection.On<DateTime>("Alerta", OnAlerta);
                _hubConnection.On<string, float, float, float>("CameraMoved", OnCameraMoved);
                _hubConnection.On("DevicesUpdated", () => { DevicesUpdated?.Invoke(); });
                _hubConnection.On<AlertDto>("AlertCreated", OnAlertCreated);
                _hubConnection.On<Guid>("AlertDismissed", OnAlertDismissed);
                _hubConnection.On("AllAlertsDismissed", OnAllAlertsDismissed);

                await _hubConnection.StartAsync();
                _logger.LogInformation("Conectado al servidor SignalR en {HubUrl}", hubUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error conectando al servidor SignalR");
                throw;
            }
            finally
            {
                _connectLock.Release();
            }
        }

        public async Task DisconnectAsync()
        {
            if (_hubConnection != null)
            {
                await _hubConnection.StopAsync();
                await _hubConnection.DisposeAsync();
                _hubConnection = null;
                _logger.LogInformation("Desconectado del servidor SignalR");
            }
        }

        public async Task InvokeAsync(string methodName, params object[] args)
        {
            try
            {
                if (_hubConnection?.State == HubConnectionState.Connected)
                {
                    await _hubConnection.InvokeAsync(methodName, args);
                }
                else
                {
                    _logger.LogWarning("No hay conexión activa para invocar {MethodName}", methodName);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error invocando método {MethodName}", methodName);
                throw;
            }
        }

        // Manejadores de Eventos
        private Task OnSensorStateUpdated(SensorStateData sensorState)
        {
            _logger.LogInformation("Actualización de sensor recibida: {SensorName}", sensorState.Name);
            SensorStateUpdated?.Invoke(sensorState);
            return Task.CompletedTask;
        }

        private Task OnAlerta(DateTime timestamp)
        {
            _logger.LogWarning("¡ALERTA! Evento de seguridad a las {Timestamp}", timestamp);
            AlertaTriggered?.Invoke(timestamp);
            return Task.CompletedTask;
        }

        private Task OnCameraMoved(string cameraId, float pan, float tilt, float zoom)
        {
            _logger.LogInformation("Cámara movida: {CameraId}, Pan: {Pan}, Tilt: {Tilt}, Zoom: {Zoom}", cameraId, pan, tilt, zoom);
            CameraMoved?.Invoke((cameraId, pan, tilt, zoom));
            return Task.CompletedTask;
        }

        private Task OnAlertCreated(AlertDto alert)
        {
            _logger.LogWarning("[ALERTA] [{Severity}] {Title}: {Message}", alert.Severity, alert.Title, alert.Message);
            AlertCreated?.Invoke(alert);
            return Task.CompletedTask;
        }

        private Task OnAlertDismissed(Guid alertId)
        {
            _logger.LogInformation("[ALERTA] Alerta descartada: {AlertId}", alertId);
            AlertDismissed?.Invoke(alertId);
            return Task.CompletedTask;
        }

        private Task OnAllAlertsDismissed()
        {
            _logger.LogInformation("[ALERTA] Todas las alertas descartadas");
            AllAlertsDismissed?.Invoke();
            return Task.CompletedTask;
        }

        private Task OnReconnecting(Exception? ex)
        {
            _logger.LogWarning(ex, "Reconectando al servidor SignalR...");
            Reconnecting?.Invoke(ex);
            return Task.CompletedTask;
        }

        private Task OnReconnected(string? connectionId)
        {
            _logger.LogInformation("Reconectado al servidor SignalR. ID: {ConnectionId}", connectionId);
            Reconnected?.Invoke(connectionId);
            return Task.CompletedTask;
        }

        private async Task OnClosed(Exception? ex)
        {
            _logger.LogWarning(ex, "Conexión SignalR cerrada. Intentando reconexion manual…");
            Closed?.Invoke(ex);
            await ReconnectManuallyAsync();
        }

        private async Task ReconnectManuallyAsync()
        {
            var delays = new[] { 5, 10, 30, 60, 120 };
            foreach (var seconds in delays)
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds));
                try
                {
                    if (_hubConnection?.State == HubConnectionState.Disconnected)
                    {
                        await _hubConnection.StartAsync();
                        _logger.LogInformation("Reconexion manual a SignalR exitosa.");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Reconexion manual fallida, reintentando…");
                }
            }
            _logger.LogError("No se pudo reconectar a SignalR tras varios intentos.");
        }

        // Eventos públicos
        // Untyped event to allow Razor components to subscribe without generic type syntax
        public event Action<SensorStateData>? SensorStateUpdated;
        public event Action<DateTime>? AlertaTriggered;
        public event Action<(string CameraId, float Pan, float Tilt, float Zoom)>? CameraMoved;
        public event System.Action? DevicesUpdated;
        public event Action<AlertDto>? AlertCreated;
        public event Action<Guid>? AlertDismissed;
        public event System.Action? AllAlertsDismissed;
        public event Action<Exception?>? Reconnecting;
        public event Action<string?>? Reconnected;
        public event Action<Exception?>? Closed;

        public async ValueTask DisposeAsync()
        {
            await DisconnectAsync();
        }
    }

    public class SensorStateData
    {
        public string Name { get; set; } = string.Empty;
        public DateTime LastUpdate { get; set; }
        public long MonotonicTimestamp { get; set; }
        public Dictionary<string, object> Data { get; set; } = new();
    }
}
