using Microsoft.AspNetCore.Authorization;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;

namespace Domotica.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CamerasController : ControllerBase
{
    private readonly ICameraService _cameraService;
    private readonly IOnvifService _onvifService;
    private readonly ILogger<CamerasController> _logger;

    public CamerasController(ICameraService cameraService, IOnvifService onvifService, ILogger<CamerasController> logger)
    {
        _cameraService = cameraService;
        _onvifService = onvifService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<OnvifCameraDto>>> GetAllOnvifCameras()
    {
        try
        {
            var cameras = await _cameraService.GetAllOnvifCamerasAsync();
            return Ok(cameras);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo cámaras");
            return StatusCode(500, new { error = "Error obteniendo cámaras" });
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<OnvifCameraDto>> GetCamera(Guid id)
    {
        try
        {
            var camera = await _cameraService.GetCameraAsync(id);
            if (camera == null)
                return NotFound(new { error = "Cámara no encontrada" });

            return Ok(camera);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo cámara {CameraId}", id);
            return StatusCode(500, new { error = "Error obteniendo cámara" });
        }
    }

    [Authorize(Roles = Roles.Administrador)]
    [HttpPost]
    public async Task<ActionResult<OnvifCameraDto>> CreateCamera([FromBody] OnvifCameraDto dto)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return BadRequest(new { error = "El nombre es requerido" });

            if (string.IsNullOrWhiteSpace(dto.Host))
                return BadRequest(new { error = "El host es requerido" });

            var camera = await _cameraService.CreateCameraAsync(dto);
            return CreatedAtAction(nameof(GetCamera), new { id = camera.Id }, camera);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creando cámara");
            return StatusCode(500, new { error = "Error creando cámara" });
        }
    }

    [Authorize(Roles = Roles.Administrador)]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateCamera(Guid id, [FromBody] OnvifCameraDto dto)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                return BadRequest(new { error = "El nombre es requerido" });

            if (string.IsNullOrWhiteSpace(dto.Host))
                return BadRequest(new { error = "El host es requerido" });

            var result = await _cameraService.UpdateCameraAsync(id, dto);
            if (!result)
                return NotFound(new { error = "Cámara no encontrada" });

            return Ok(new { message = "Cámara actualizada correctamente" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando cámara");
            return StatusCode(500, new { error = "Error actualizando cámara" });
        }
    }

    [Authorize(Roles = Roles.Administrador)]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCamera(Guid id)
    {
        try
        {
            var result = await _cameraService.DeleteCameraAsync(id);
            if (!result)
                return NotFound(new { error = "Cámara no encontrada" });

            return Ok(new { message = "Cámara eliminada correctamente" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error eliminando cámara");
            return StatusCode(500, new { error = "Error eliminando cámara" });
        }
    }

    [Authorize(Roles = Roles.Administrador)]
    [HttpPost("reload")]
    public async Task<IActionResult> ReloadCameras()
    {
        try
        {
            await _onvifService.ReloadCamerasAsync();
            return Ok(new { message = "Cámaras recargadas en ONVIF correctamente" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error recargando cámaras en ONVIF");
            return StatusCode(500, new { error = "Error recargando cámaras" });
        }
    }
}
