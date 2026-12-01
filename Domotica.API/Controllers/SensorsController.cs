using Domotica.API.Data;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Controllers
{
    [ApiController]
    [Route("api/sensors")]
    public class SensorsController : ControllerBase
    {
        private readonly SensorStateService _sensorStateService;
        private readonly AppDbContext _db;

        public SensorsController(SensorStateService sensorStateService, AppDbContext db)
        {
            _sensorStateService = sensorStateService;
            _db = db;
        }

        /// <summary>
        /// Devuelve el estado actual de todos los sensores junto con las alertas activas.
        /// El Frontend lo consume en LoadInitialStatesAsync al arrancar.
        /// </summary>
        [HttpGet("states")]
        public async Task<IActionResult> GetStates()
        {
            // Estados de sensores (en memoria, actualizados por MQTT)
            var rawStates = _sensorStateService.GetAllSensorStates();

            var sensorDtos = rawStates.ToDictionary(
                kv => kv.Key,
                kv => new SensorStateDto
                {
                    Name               = kv.Value.Name,
                    Type               = kv.Value.Type,
                    LastUpdate         = kv.Value.LastUpdate,
                    MonotonicTimestamp = kv.Value.MonotonicTimestamp,
                    Data               = kv.Value.Data
                });

            // Alertas activas desde la BD
            var activeAlerts = await _db.Alerts
                .AsNoTracking()
                .Where(a => !a.Dismissed)
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new AlertDto
                {
                    Id          = a.Id,
                    Title       = a.Title,
                    Message     = a.Message,
                    Severity    = a.Severity,
                    RuleName    = a.RuleName,
                    CreatedAt   = a.CreatedAt,
                    Dismissed   = a.Dismissed,
                    DismissedAt = a.DismissedAt
                })
                .ToListAsync();

            var result = new SensorsInitialDataDto
            {
                SensorStates = sensorDtos,
                ActiveAlerts = activeAlerts
            };

            return Ok(result);
        }
    }
}
