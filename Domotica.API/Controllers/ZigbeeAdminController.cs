using Microsoft.AspNetCore.Authorization;
using Domotica.API.Data;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Controllers
{
    [ApiController]
    [Route("api/zigbee")]
    public class ZigbeeAdminController : ControllerBase
    {
        private readonly IMqttService _mqttService;
        private readonly ZigbeePairingService _pairingService;
        private readonly ZigbeePropertyService _propertyService;
        private readonly AppDbContext _db;

        public ZigbeeAdminController(
            IMqttService mqttService,
            ZigbeePairingService pairingService,
            ZigbeePropertyService propertyService,
            AppDbContext db)
        {
            _mqttService = mqttService;
            _pairingService = pairingService;
            _propertyService = propertyService;
            _db = db;
        }

        [HttpGet("pairing-status")]
        public ActionResult<bool> GetPairingStatus()
        {
            return Ok(_pairingService.IsPairing);
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPost("start-pairing")]
        public async Task<IActionResult> StartPairing()
        {
            await _mqttService.StartPairingAsync();
            return Ok();
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPost("stop-pairing")]
        public async Task<IActionResult> StopPairing()
        {
            await _mqttService.StopPairingAsync();
            return Ok();
        }

        [HttpGet("devices")]
        public async Task<IActionResult> GetDevices()
        {
            var devices = await _mqttService.GetDevicesAsync();
            var mapped = devices.Select(d => new Shared.ZigbeeDevice
            {
                ieee_address  = d.IeeeAddress,
                friendly_name = d.FriendlyName,
                type          = DeviceKindHelper.FromDescription(d.Description).ToString(),
                definition    = new Domotica.Shared.ZigbeeDevice.Definition
                {
                    vendor      = d.Vendor,
                    model       = d.Model,
                    description = d.Description
                }
            });
            return Ok(mapped);
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPost("remove-device")]
        public async Task<IActionResult> RemoveDevice([FromBody] string ieee)
        {
            await _mqttService.RemoveDeviceAsync(ieee);
            return Ok();
        }

        [Authorize(Roles = Roles.Administrador)]
        [HttpPost("rename-device")]
        public async Task<IActionResult> RenameDevice([FromBody] RenameDeviceRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.old_name) || string.IsNullOrWhiteSpace(request.new_name))
                return BadRequest(new { error = "Old name and new name are required" });

            try
            {
                await _mqttService.RenameDeviceAsync(request.old_name, request.new_name);
                return Ok(new { message = "Device renamed successfully" });
            }
            catch (TimeoutException)
            {
                return StatusCode(504, new { error = "Timeout esperando confirmación del rename" });
            }
            catch (InvalidOperationException ex)
            {
                // Error de zigbee2mqtt (nombre duplicado, etc.)
                return BadRequest(new { error = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = $"Error al renombrar dispositivo: {ex.Message}" });
            }
        }

        // -- API dinámica de capacidades ------------------------------------

        /// <summary>
        /// Devuelve todas las capacidades de un dispositivo con su configuración.
        /// </summary>
        [HttpGet("devices/{ieeeAddress}/properties")]
        public async Task<IActionResult> GetProperties(string ieeeAddress)
        {
            var caps = await _propertyService.GetPropertiesAsync(ieeeAddress);
            return Ok(caps);
        }

        /// <summary>
        /// Devuelve sólo las capacidades visibles y habilitadas (para el dashboard).
        /// </summary>
        [HttpGet("devices/{ieeeAddress}/properties/visible")]
        public async Task<IActionResult> GetVisibleProperties(string ieeeAddress)
        {
            var caps = await _propertyService.GetVisiblePropertiesAsync(ieeeAddress);
            return Ok(caps);
        }

        /// <summary>
        /// Guarda la configuración de visualización de una propiedad.
        /// </summary>
        [Authorize(Roles = Roles.Administrador)]
        [HttpPost("properties/settings")]
        public async Task<IActionResult> SaveSettings([FromBody] SavePropertySettingsRequest request)
        {
            await _propertyService.SaveSettingsAsync(request);
            return Ok();
        }

        /// <summary>
        /// Devuelve los últimos valores conocidos de todas las propiedades de un dispositivo.
        /// </summary>
        [HttpGet("devices/{ieeeAddress}/property-values")]
        public async Task<IActionResult> GetPropertyValues(string ieeeAddress)
        {
            var device = await _db.ZigbeeDevices.AsNoTracking()
                .FirstOrDefaultAsync(d => d.IeeeAddress == ieeeAddress);

            if (device == null) return NotFound();

            var values = await _db.DevicePropertyValues.AsNoTracking()
                .Where(v => v.DeviceId == ieeeAddress)
                .Select(v => new DevicePropertyValueDto
                {
                    DeviceId     = v.DeviceId,
                    FriendlyName = device.FriendlyName,
                    PropertyName = v.PropertyName,
                    Value        = v.Value,
                    UpdatedAtUtc = v.UpdatedAtUtc
                })
                .ToListAsync();

            return Ok(values);
        }

        /// <summary>
        /// Envía un comando de escritura a un dispositivo Zigbee vía MQTT.
        /// POST api/zigbee/set
        /// Body: { "friendlyName": "...", "property": "state", "value": "ON" }
        /// </summary>
        [HttpPost("set")]
        public async Task<IActionResult> SetProperty([FromBody] SetDevicePropertyRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.FriendlyName) || string.IsNullOrWhiteSpace(request.Property))
                return BadRequest(new { error = "FriendlyName y Property son obligatorios." });

            var payload = System.Text.Json.JsonSerializer.Serialize(
                new Dictionary<string, object> { [request.Property] = request.Value ?? (object)"" });

            await _mqttService.PublishAsync($"zigbee2mqtt/{request.FriendlyName}/set", payload);
            return Ok();
        }
    }

    public class RenameDeviceRequest
    {
        public string? old_name { get; set; }
        public string? new_name { get; set; }
    }

    public class SetDevicePropertyRequest
    {
        public string FriendlyName { get; set; } = string.Empty;
        public string Property { get; set; } = string.Empty;
        public object? Value { get; set; }
    }
}
