using Domotica.API.Controllers;
using Domotica.Shared.Models;
using Onvif.Core.Client.Camera;
using Onvif.Core.Client.Camera.Requests;
using Onvif.Core.Client.Common;

namespace Domotica.API.Services;

public interface IOnvifService
{
    Task<bool> MoveContinuousAsync(Guid cameraId, float panDir, float tiltDir, float speed);
    Task<bool> MoveStopAsync(Guid cameraId);
    void DisconnectCamera(Guid cameraId);
    void DisconnectAllCameras();
    Task ReloadCamerasAsync();
    Dictionary<Guid, OnvifCameraDto> Cameras { get; }
}

public class OnvifService : IOnvifService
{
    private readonly ILogger<OnvifService> _logger;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly Dictionary<Guid, Camera> _cachedConnections = new();
    private readonly object _connectionLock = new();

    public Dictionary<Guid, OnvifCameraDto> Cameras { get; set; } = new();

    public OnvifService(ILogger<OnvifService> logger, IServiceScopeFactory serviceScopeFactory)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        InitializeCamerasAsync().GetAwaiter().GetResult();
    }

    private async Task InitializeCamerasAsync()
    {
        try
        {
            _logger.LogInformation("📹 Inicializando cámaras ONVIF desde base de datos...");

            using var scope = _serviceScopeFactory.CreateScope();
            var cameraService = scope.ServiceProvider.GetRequiredService<ICameraService>();
            var cameras = await cameraService.GetCamerasWithCredentialsAsync();

            if (cameras.Count == 0)
            {
                _logger.LogWarning("⚠️ No hay cámaras configuradas en la base de datos");
                return;
            }

            foreach (var camera in cameras)
            {
                var config = new OnvifCameraDto
                {
                    Id = camera.Id,
                    Host = camera.Host,
                    Port = camera.Port,
                    Username = camera.Username,
                    Password = camera.Password
                };

                Cameras[camera.Id] = config;
                _logger.LogInformation("✅ Cámara cargada: {CameraName} ({CameraId}) - {Host}:{Port}", 
                    camera.Name, camera.Id, camera.Host, camera.Port);
            }

            _logger.LogInformation("📹 {CameraCount} cámaras ONVIF cargadas correctamente", cameras.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error cargando cámaras desde la base de datos");
        }
    }

    public async Task ReloadCamerasAsync()
    {
        try
        {
            _logger.LogInformation("🔄 Recargando cámaras ONVIF desde base de datos...");
            Cameras.Clear();
            await InitializeCamerasAsync();
            _logger.LogInformation("✅ Cámaras recargadas correctamente");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error recargando cámaras");
        }
    }

    private Camera? Connect(OnvifCameraDto config)
    {
        lock (_connectionLock)
        {
            if (_cachedConnections.TryGetValue(config.Id, out var cachedCamera))
            {
                _logger.LogInformation("♻️ Usando conexión en caché para cámara {Camera}", config.Id);
                return cachedCamera;
            }
        }

        try
        {
            var host = $"{config.Host}:{config.Port}";

            _logger.LogInformation("🔗 Creando nueva conexión a cámara ONVIF: {Host}", host);

            var account = new Account(host, config.Username, config.Password);

            var camera = Camera.Create(account, ex =>
            {
                _logger.LogError(ex, "❌ Error conectando cámara ONVIF {Camera} en {Host}", config.Id, host);
            });

            if (camera != null)
            {
                lock (_connectionLock)
                {
                    _cachedConnections[config.Id] = camera;
                }
                _logger.LogInformation("✅ Conexión exitosa a cámara {Camera} y guardada en caché", config.Id);
            }
            else
            {
                _logger.LogWarning("⚠️ Camera.Create retornó null para {Camera}", config.Id);
            }

            return camera;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error en Connect para cámara {Camera}", config.Id);
            return null;
        }
    }

    public void DisconnectCamera(Guid cameraId)
    {
        lock (_connectionLock)
        {
            if (_cachedConnections.TryGetValue(cameraId, out var camera))
            {
                try
                {
                    _cachedConnections.Remove(cameraId);
                    _logger.LogInformation("🔌 Cámara {Camera} removida de caché", cameraId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "⚠️ Error al remover cámara {Camera} de caché", cameraId);
                }
            }
        }
    }

    public void DisconnectAllCameras()
    {
        lock (_connectionLock)
        {
            foreach (var cameraId in _cachedConnections.Keys.ToList())
            {
                try
                {
                    _cachedConnections.Remove(cameraId);
                    _logger.LogInformation("🔌 Cámara {Camera} removida de caché", cameraId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "⚠️ Error al remover cámara {Camera} de caché", cameraId);
                }
            }
        }
    }

    public async Task<bool> MoveContinuousAsync(Guid cameraId, float panDir, float tiltDir, float speed)
    {
        if (!Cameras.TryGetValue(cameraId, out var camConfig))
            return false;

        var camera = Connect(camConfig);

        if (camera == null)
            return false;

        try
        {
            var vector = new PTZVector
            {
                PanTilt = new Vector2D { x = panDir, y = tiltDir }
            };

            var ptzSpeed = new PTZSpeed
            {
                PanTilt = new Vector2D
                {
                    x = panDir * speed,
                    y = tiltDir * speed
                }
            };

            await camera.MoveAsync(MoveType.Continuous, vector, ptzSpeed);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ContinuousMove cámara {Camera}", cameraId);
            return false;
        }
    }

    public async Task<bool> MoveStopAsync(Guid cameraId)
    {
        if (!Cameras.TryGetValue(cameraId, out var camConfig))
            return false;

        var camera = Connect(camConfig);
        if (camera == null)
            return false;

        try
        {
            var profiles = await camera.Media.GetProfilesAsync();
            var token=profiles.Profiles.First().token;
            await camera.Ptz.StopAsync(token, true, true);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error Stop cámara {Camera}", cameraId);
            return false;
        }
    }
}
