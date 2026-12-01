using Microsoft.AspNetCore.SignalR;

namespace Domotica.API.Services
{
    public class DomoticaHub : Hub
    {
        private readonly IOnvifService _onvifService;
        private readonly ILogger<DomoticaHub> _logger;

        public DomoticaHub(IOnvifService onvifService, ILogger<DomoticaHub> logger)
        {
            _onvifService = onvifService;
            _logger = logger;
        }

        /// <summary>
        /// Cuando un cliente se conecta al Hub SignalR
        /// </summary>
        public override async Task OnConnectedAsync()
        {
            try
            {
                _logger.LogInformation("🟢 [CONECTADO] Cliente conectado al Hub SignalR: {ConnectionId}", Context.ConnectionId);
                await base.OnConnectedAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ [ERROR CONEXION] Error en OnConnectedAsync para cliente {ConnectionId}", Context.ConnectionId);
                throw;
            }
        }

        /// <summary>
        /// Cuando un cliente se desconecta
        /// </summary>
        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            try
            {
                _logger.LogInformation(
                     "Cliente desconectado: {ConnectionId}. Excepción: {Exception}",
               Context.ConnectionId,
                 exception?.Message ?? "Sin excepción");

                await base.OnDisconnectedAsync(exception);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en OnDisconnectedAsync para cliente {ConnectionId}", Context.ConnectionId);
            }
        }

        public async Task MoveCamera(Guid cameraId, float panDir, float tiltDir, float speed)
        {
            try
            {
                _logger.LogInformation("🎥 [MOVER CÁMARA] Recibido comando para {CameraId}: Pan={panDir}, Tilt={tiltDir}, Speed={soeed}", cameraId, panDir, tiltDir, speed);

                var result = await _onvifService.MoveContinuousAsync(cameraId, panDir, tiltDir, speed);

                if (result)
                {
                    _logger.LogInformation("✅ [MOVER CÁMARA] Movimiento ejecutado exitosamente para {CameraId}", cameraId);
                }
                else
                {
                    _logger.LogWarning("❌ [MOVER CÁMARA] Fallo moviendo cámara {CameraId}", cameraId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ [ERROR MOVER CÁMARA] Error moviendo cámara {CameraId}", cameraId);
            }
        }

        public async Task StopCamera(Guid cameraId)
        {
            try
            {
                _logger.LogInformation("🎥 [MOVER CÁMARA] Recibido comando para {CameraId}", cameraId);

                var result = await _onvifService.MoveStopAsync(cameraId);

                if (result)
                {
                    _logger.LogInformation("✅ [MOVER CÁMARA] Movimiento ejecutado exitosamente para {CameraId}", cameraId);
                }
                else
                {
                    _logger.LogWarning("❌ [MOVER CÁMARA] Fallo moviendo cámara {CameraId}", cameraId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ [ERROR MOVER CÁMARA] Error moviendo cámara {CameraId}", cameraId);
            }
        }
    }
}
