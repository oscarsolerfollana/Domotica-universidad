using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Models;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services;

public interface ICameraService
{
    Task<List<OnvifCameraDto>> GetAllOnvifCamerasAsync();

    Task<OnvifCameraDto?> GetCameraAsync(Guid id);
    Task<OnvifCameraDto> CreateCameraAsync(OnvifCameraDto dto);
    Task<bool> UpdateCameraAsync(Guid id, OnvifCameraDto dto);
    Task<bool> DeleteCameraAsync(Guid id);
}

public class CameraService : ICameraService
{
    private readonly AppDbContext _context;
    private readonly ILogger<CameraService> _logger;
    private readonly IMediaMtxService _mediaMtxService;

    public CameraService(AppDbContext context, ILogger<CameraService> logger, IMediaMtxService mediaMtxService)
    {
        _context = context;
        _logger = logger;
        _mediaMtxService = mediaMtxService;
    }

    public async Task<List<OnvifCameraDto>> GetAllOnvifCamerasAsync()
    {
        try
        {
            var cameras = await _context.Cameras
                .OrderByDescending(c => c.Name)
                .ToListAsync();

            return cameras.Select(MapToOnvifDto).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo todas las cámaras");
            throw;
        }
    }

    public async Task<OnvifCameraDto?> GetCameraAsync(Guid id)
    {
        try
        {
            var camera = await _context.Cameras.FindAsync(id);
            return camera == null ? null : MapToOnvifDto(camera);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo cámara {CameraId}", id);
            throw;
        }
    }

    public async Task<OnvifCameraDto> CreateCameraAsync(OnvifCameraDto dto)
    {
        using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            try
            {
                var camera = new Camera
                {
                    Id = Guid.NewGuid(),
                    Name = dto.Name,
                    Host = dto.Host,
                    Port = dto.Port,
                    Username = dto.Username,
                    Password = dto.Password
                };

                _context.Cameras.Add(camera);
                await _context.SaveChangesAsync();

                // Crear DTO con el ID generado para agregar a MediaMTX
                var cameraDto = MapToOnvifDto(camera);

                // Agregar fuente a MediaMTX
                bool mediaMtxSuccess = await _mediaMtxService.AddCameraSourceAsync(cameraDto);

                if (!mediaMtxSuccess)
                {
                    _logger.LogError("❌ Error al agregar fuente en MediaMTX, revirtiendo transacción");
                    await transaction.RollbackAsync();
                    throw new Exception("Error agregando fuente de cámara a MediaMTX");
                }

                await transaction.CommitAsync();

                _logger.LogInformation("✅ Cámara creada y fuente agregada a MediaMTX: {CameraName} ({CameraId})", camera.Name, camera.Id);

                return cameraDto;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "❌ Error creando cámara {CameraName}, transacción revertida", dto.Name);
                throw;
            }
        }
    }

    public async Task<bool> UpdateCameraAsync(Guid id, OnvifCameraDto dto)
    {
        using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            try
            {
                var camera = await _context.Cameras.FindAsync(id);
                if (camera == null)
                {
                    _logger.LogWarning("Cámara no encontrada: {CameraId}", id);
                    await transaction.RollbackAsync();
                    return false;
                }

                camera.Name = dto.Name;
                camera.Host = dto.Host;
                camera.Port = dto.Port;
                camera.Username = dto.Username;
                camera.Password = dto.Password;

                _context.Cameras.Update(camera);
                await _context.SaveChangesAsync();

                // Actualizar fuente en MediaMTX
                var cameraDto = MapToOnvifDto(camera);
                bool mediaMtxSuccess = await _mediaMtxService.UpdateCameraSourceAsync(id, cameraDto);

                if (!mediaMtxSuccess)
                {
                    _logger.LogError("❌ Error al actualizar fuente en MediaMTX, revirtiendo transacción");
                    await transaction.RollbackAsync();
                    return false;
                }

                await transaction.CommitAsync();

                _logger.LogInformation("✅ Cámara actualizada y fuente actualizada en MediaMTX: {CameraName} ({CameraId})", camera.Name, camera.Id);

                return true;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "❌ Error actualizando cámara {CameraId}, transacción revertida", id);
                throw;
            }
        }
    }

    public async Task<bool> DeleteCameraAsync(Guid id)
    {
        try
        {
            var camera = await _context.Cameras.FindAsync(id);
            if (camera == null)
            {
                _logger.LogWarning("Cámara no encontrada: {CameraId}", id);
                return false;
            }

            // Eliminar fuente de MediaMTX primero
            bool mediaMtxSuccess = await _mediaMtxService.RemoveCameraSourceAsync(id);

            if (!mediaMtxSuccess)
            {
                _logger.LogError("❌ Error al eliminar fuente de MediaMTX, revirtiendo transacción");
                return false;
            }

            _context.Cameras.Remove(camera);
            await _context.SaveChangesAsync();


            _logger.LogInformation("✅ Cámara eliminada y fuente eliminada de MediaMTX: {CameraName} ({CameraId})", camera.Name, camera.Id);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error eliminando cámara {CameraId}, transacción revertida", id);
            throw;
        }
    }

    private OnvifCameraDto MapToOnvifDto(Camera camera)
    {
        return new OnvifCameraDto
        {
            Id = camera.Id,
            Name = camera.Name,
            Host = camera.Host,
            Port = camera.Port,
            Username = camera.Username,
            Password = camera.Password
        };
    }
}
