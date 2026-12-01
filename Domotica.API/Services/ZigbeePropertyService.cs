using System.Text.Json;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Models;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services
{
    /// <summary>
    /// Gestiona las capacidades dinámicas de dispositivos Zigbee derivadas de definition.exposes.
    /// </summary>
    public class ZigbeePropertyService
    {
        private readonly AppDbContext _db;
        private readonly IMqttService _mqttService;
        private readonly ILogger<ZigbeePropertyService> _logger;

        public ZigbeePropertyService(
            AppDbContext db,
            IMqttService mqttService,
            ILogger<ZigbeePropertyService> logger)
        {
            _db = db;
            _mqttService = mqttService;
            _logger = logger;
        }

        // ── Sincronización ──────────────────────────────────────────────────

        /// <summary>
        /// Sincroniza las capacidades de un dispositivo a partir de su lista de exposes Z2M.
        /// Crea las que no existan y actualiza las existentes. No borra para preservar settings.
        /// </summary>
        public async Task SyncPropertiesAsync(string ieeeAddress, List<ZigbeeExpose> exposes)
        {
            var flatExposes = exposes
                .SelectMany(e => e.Flatten())
                .Where(e => !string.IsNullOrEmpty(e.Property))
                .ToList();

            foreach (var expose in flatExposes)
            {
                var prop = expose.Property!;

                var existing = await _db.DeviceProperties
                    .Include(c => c.Settings)
                    .FirstOrDefaultAsync(c => c.DeviceId == ieeeAddress && c.PropertyName == prop);

                if (existing == null)
                {
                    var property = new DeviceProperty
                    {
                        DeviceId     = ieeeAddress,
                        PropertyName = prop,
                        Label        = expose.Label ?? expose.Name ?? prop,
                        Type         = expose.Type,
                        Unit         = expose.Unit,
                        MinValue     = expose.ValueMin,
                        MaxValue     = expose.ValueMax,
                        ValuesJson   = BinaryValuesJson(expose) ?? (expose.Values != null
                                        ? JsonSerializer.Serialize(expose.Values)
                                        : null),
                        ValueOn      = expose.ValueOn,
                        ValueOff     = expose.ValueOff,
                        ValueToggle  = expose.ValueToggle,
                        Category     = expose.Category,
                        Access       = expose.Access
                    };

                    // Settings por defecto
                    property.Settings = new DevicePropertySettings
                    {
                        IsPrincipal = false,
                        IsVisible   = true
                    };

                    _db.DeviceProperties.Add(property);
                }
                else
                {
                    // Actualizar metadatos sin tocar la configuración del usuario
                    existing.Label      = expose.Label ?? expose.Name ?? prop;
                    existing.Type       = expose.Type;
                    existing.Unit       = expose.Unit;
                    existing.MinValue   = expose.ValueMin;
                    existing.MaxValue   = expose.ValueMax;
                    existing.ValuesJson  = BinaryValuesJson(expose) ?? (expose.Values != null
                                           ? JsonSerializer.Serialize(expose.Values)
                                           : null);
                    existing.ValueOn    = expose.ValueOn;
                    existing.ValueOff   = expose.ValueOff;
                    existing.ValueToggle = expose.ValueToggle;
                    existing.Category   = expose.Category;
                    existing.Access     = expose.Access;

                    // Crear settings si no existen
                    if (existing.Settings == null)
                    {
                        existing.Settings = new DevicePropertySettings
                        {
                            PropertyId  = existing.Id,
                            IsPrincipal = false,
                            IsVisible   = true
                        };
                    }
                }
            }

            await _db.SaveChangesAsync();
            _logger.LogInformation("Capacidades sincronizadas para {DeviceId}: {Count} propiedades", ieeeAddress, flatExposes.Count);
        }

        // ── Consultas ───────────────────────────────────────────────────────

        /// <summary>Devuelve todas las propiedades de un dispositivo con su configuración.</summary>
        public async Task<List<DevicePropertyDto>> GetPropertiesAsync(string ieeeAddress)
        {
            var caps = await _db.DeviceProperties
                .Include(c => c.Settings)
                .Where(c => c.DeviceId == ieeeAddress)
                .OrderBy(c => c.PropertyName)
                .ToListAsync();

            return caps.Select(MapToDto).ToList();
        }

        /// <summary>Devuelve solo las propiedades visibles de un dispositivo (para el dashboard).</summary>
        public async Task<List<DevicePropertyDto>> GetVisiblePropertiesAsync(string ieeeAddress)
        {
            var caps = await _db.DeviceProperties
                .Include(c => c.Settings)
                .Where(c => c.DeviceId == ieeeAddress && (c.Settings == null || c.Settings.IsVisible))
                .OrderBy(c => c.PropertyName)
                .ToListAsync();

            return caps.Select(MapToDto).ToList();
        }

        // ── Persistencia de configuración ───────────────────────────────────

        /// <summary>Guarda la configuración de visualización de una propiedad.</summary>
        public async Task SaveSettingsAsync(SavePropertySettingsRequest request)
        {
            var settings = await _db.DevicePropertySettings
                .FirstOrDefaultAsync(s => s.PropertyId == request.PropertyId);

            if (settings == null)
            {
                settings = new DevicePropertySettings { PropertyId = request.PropertyId };
                _db.DevicePropertySettings.Add(settings);
            }

            settings.CustomLabel = request.CustomLabel;
            settings.IsVisible   = request.IsVisible;
            settings.IsPrincipal = request.IsPrincipal;

            await _db.SaveChangesAsync();
        }

        // ── Mapeo ───────────────────────────────────────────────────────────

        private static DevicePropertyDto MapToDto(DeviceProperty c) => new()
        {
            Id           = c.Id,
            DeviceId     = c.DeviceId,
            PropertyName = c.PropertyName,
            Label        = c.Label,
            Type         = c.Type,
            Unit         = c.Unit,
            MinValue     = c.MinValue,
            MaxValue     = c.MaxValue,
            Values       = c.ValuesJson != null
                            ? JsonSerializer.Deserialize<List<string>>(c.ValuesJson)
                            : null,
            Category     = c.Category,
            Access       = c.Access,
            Settings     = c.Settings == null ? null : new DevicePropertySettingsDto
            {
                Id          = c.Settings.Id,
                PropertyId  = c.Settings.PropertyId,
                CustomLabel = c.Settings.CustomLabel,
                IsVisible   = c.Settings.IsVisible,
                IsPrincipal = c.Settings.IsPrincipal
            }
        };

    /// <summary>
    /// Para exposes de tipo binary con value_on/value_off, devuelve el JSON de la lista [on, off].
    /// Devuelve null si no aplica.
    /// </summary>
    private static string? BinaryValuesJson(Domotica.API.Models.ZigbeeExpose expose)
    {
        if (expose.Type != "binary") return null;
        if (string.IsNullOrEmpty(expose.ValueOn) && string.IsNullOrEmpty(expose.ValueOff)) return null;

        var list = new List<string>();
        if (!string.IsNullOrEmpty(expose.ValueOn))  list.Add(expose.ValueOn);
        if (!string.IsNullOrEmpty(expose.ValueOff)) list.Add(expose.ValueOff);
        return JsonSerializer.Serialize(list);
    }
}
}