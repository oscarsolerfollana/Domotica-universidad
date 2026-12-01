using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services
{
    public class HomeElementsService
    {
        private readonly AppDbContext _db;
        private readonly IRuleEngine _ruleEngine;

        public HomeElementsService(AppDbContext db, IRuleEngine ruleEngine)
        {
            _db = db;
            _ruleEngine = ruleEngine;
        }

        public async Task<List<HomeElementDto>> GetAllAsync()
        {
            var elements = await _db.HomeElements
                .Include(e => e.Bindings)
                .Include(e => e.Macros)
                .ToListAsync();

            var friendlyNames = await GetFriendlyNamesAsync(elements.SelectMany(e => e.Bindings).Select(b => b.DevicePhysicalId));
            return elements.Select(e => ToDto(e, friendlyNames)).ToList();
        }

        public async Task<HomeElementDto?> GetByIdAsync(Guid id)
        {
            var element = await _db.HomeElements
                .Include(e => e.Bindings)
                .Include(e => e.Macros)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (element == null) return null;
            var friendlyNames = await GetFriendlyNamesAsync(element.Bindings.Select(b => b.DevicePhysicalId));
            return ToDto(element, friendlyNames);
        }

        public async Task<HomeElementDto> CreateAsync(SaveHomeElementRequest request)
        {
            var element = new HomeElement
            {
                Id          = Guid.NewGuid(),
                Name        = request.Name,
                ElementType = request.ElementType,
                CameraId    = request.CameraId,
                Bindings    = request.Bindings.Select(b => new HomeElementBinding
                {
                    Id                    = Guid.NewGuid(),
                    DevicePhysicalId      = b.DevicePhysicalId,
                    PropertyName          = b.PropertyName,
                    Label                 = b.Label,
                    IsStateChangeProperty = b.IsStateChangeProperty,
                    StateValueOn          = b.StateValueOn,
                    StateOperatorOn       = b.StateOperatorOn,
                    StateValueOff         = b.StateValueOff,
                    StateOperatorOff      = b.StateOperatorOff
                }).ToList(),
                Macros = request.Macros.Select(m => new HomeElementMacro
                {
                    Id               = Guid.NewGuid(),
                    Name             = m.Name,
                    DevicePhysicalId = m.DevicePhysicalId,
                    PropertyName     = m.PropertyName,
                    Value            = m.Value
                }).ToList()
            };

            _db.HomeElements.Add(element);
            await _db.SaveChangesAsync();
            // Las reglas guardan en caché los vínculos de los elementos: hay que recargarlas
            await _ruleEngine.NotifyRulesChangedAsync();

            return ToDto(element);
        }

        public async Task<HomeElementDto?> UpdateAsync(Guid id, SaveHomeElementRequest request)
        {
            var element = await _db.HomeElements
                .Include(e => e.Bindings)
                .Include(e => e.Macros)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (element == null) return null;

            element.Name        = request.Name;
            element.ElementType = request.ElementType;
            element.CameraId    = request.CameraId;

            _db.HomeElementBindings.RemoveRange(element.Bindings.ToList());
            _db.HomeElementMacros.RemoveRange(element.Macros.ToList());

            var newBindings = request.Bindings.Select(b => new HomeElementBinding
            {
                Id                    = Guid.NewGuid(),
                HomeElementId         = element.Id,
                DevicePhysicalId      = b.DevicePhysicalId,
                PropertyName          = b.PropertyName,
                Label                 = b.Label,
                IsStateChangeProperty = b.IsStateChangeProperty,
                    StateValueOn          = b.StateValueOn,
                    StateOperatorOn       = b.StateOperatorOn,
                    StateValueOff         = b.StateValueOff,
                    StateOperatorOff      = b.StateOperatorOff
            }).ToList();

            _db.HomeElementBindings.AddRange(newBindings);

            var newMacros = request.Macros.Select(m => new HomeElementMacro
            {
                Id               = Guid.NewGuid(),
                HomeElementId    = element.Id,
                Name             = m.Name,
                DevicePhysicalId = m.DevicePhysicalId,
                PropertyName     = m.PropertyName,
                Value            = m.Value
            }).ToList();
            _db.HomeElementMacros.AddRange(newMacros);

            await _db.SaveChangesAsync();
            await _ruleEngine.NotifyRulesChangedAsync();

            element.Bindings = newBindings;
            element.Macros   = newMacros;
            var friendlyNames = await GetFriendlyNamesAsync(newBindings.Select(b => b.DevicePhysicalId));
            return ToDto(element, friendlyNames);
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var element = await _db.HomeElements.FindAsync(id);
            if (element == null) return false;

            _db.HomeElements.Remove(element);
            await _db.SaveChangesAsync();
            await _ruleEngine.NotifyRulesChangedAsync();
            return true;
        }

        public static HomeElementDto ToDto(HomeElement e, Dictionary<string, string>? friendlyNames = null) => new HomeElementDto
        {
            Id          = e.Id,
            Name        = e.Name,
            ElementType = e.ElementType,
            CameraId    = e.CameraId,
            Bindings    = e.Bindings.Select(b => new HomeElementBindingDto
            {
                Id                    = b.Id,
                HomeElementId         = b.HomeElementId,
                DevicePhysicalId      = b.DevicePhysicalId,
                DeviceFriendlyName    = friendlyNames != null && friendlyNames.TryGetValue(b.DevicePhysicalId, out var fn) ? fn : b.DevicePhysicalId,
                PropertyName          = b.PropertyName,
                Label                 = b.Label,
                IsStateChangeProperty = b.IsStateChangeProperty,
                StateValueOn          = b.StateValueOn,
                StateOperatorOn       = b.StateOperatorOn,
                StateValueOff         = b.StateValueOff,
                StateOperatorOff      = b.StateOperatorOff
            }).ToList(),
            Macros = e.Macros.Select(m => new HomeElementMacroDto
            {
                Id               = m.Id,
                HomeElementId    = m.HomeElementId,
                Name             = m.Name,
                DevicePhysicalId = m.DevicePhysicalId,
                DeviceFriendlyName = friendlyNames != null && friendlyNames.TryGetValue(m.DevicePhysicalId, out var mfn) ? mfn : m.DevicePhysicalId,
                PropertyName     = m.PropertyName,
                Value            = m.Value
            }).ToList()
        };

        private async Task<Dictionary<string, string>> GetFriendlyNamesAsync(IEnumerable<string> ieeeAddresses)
        {
            var ids = ieeeAddresses.Distinct().ToList();
            return await _db.ZigbeeDevices
                .AsNoTracking()
                .Where(d => ids.Contains(d.IeeeAddress))
                .ToDictionaryAsync(d => d.IeeeAddress, d => d.FriendlyName);
        }

        /// <summary>
        /// Rellena IsWritable y los metadatos de tipo (Type, ValuesJson, MinValue, MaxValue, Unit)
        /// en cada binding consultando DeviceProperties.
        /// </summary>
        public async Task EnrichWritableAsync(List<HomeElementBindingDto> bindings)
        {
            var deviceIds = bindings.Select(b => b.DevicePhysicalId).Distinct().ToList();
            var propNames = bindings.Select(b => b.PropertyName).Distinct().ToList();

            var props = await _db.DeviceProperties
                .AsNoTracking()
                .Where(p => deviceIds.Contains(p.DeviceId) && propNames.Contains(p.PropertyName))
                .Select(p => new
                {
                    p.DeviceId,
                    p.PropertyName,
                    p.Access,
                    p.Type,
                    p.ValuesJson,
                    p.MinValue,
                    p.MaxValue,
                    p.Unit,
                    p.ValueOn,
                    p.ValueOff,
                    p.ValueToggle
                })
                .ToListAsync();

            foreach (var b in bindings)
            {
                var match = props.FirstOrDefault(p =>
                    p.DeviceId == b.DevicePhysicalId && p.PropertyName == b.PropertyName);

                if (match != null)
                {
                    b.IsWritable = (match.Access & 2) != 0;
                    b.Type       = match.Type ?? string.Empty;
                    b.MinValue   = match.MinValue;
                    b.MaxValue   = match.MaxValue;
                    b.Unit       = match.Unit;

                    if (match.Type == "binary")
                    {
                        // 1ª opción: ValueOn/ValueOff de DeviceProperty (sincronizados desde Z2M exposes)
                        var onVal  = match.ValueOn;
                        var offVal = match.ValueOff;

                        // 2ª opción: extraer de ValuesJson filtrando literales boolean incorrectos
                        if (string.IsNullOrEmpty(onVal) || string.IsNullOrEmpty(offVal))
                        {
                            var parsed = TryParseBinaryValues(match.ValuesJson);
                            if (parsed != null)
                            {
                                onVal  ??= parsed.Value.on;
                                offVal ??= parsed.Value.off;
                            }
                        }

                        // 3ª opción: valores por defecto Z2M
                        onVal  = string.IsNullOrEmpty(onVal)  ? "ON"  : onVal;
                        offVal = string.IsNullOrEmpty(offVal) ? "OFF" : offVal;

                        b.ValuesJson = System.Text.Json.JsonSerializer.Serialize(new[] { onVal, offVal });
                    }
                    else
                    {
                        b.ValuesJson = match.ValuesJson;
                    }
                }
            }
        }

        /// <summary>
        /// Extrae (on, off) de un ValuesJson descartando literales "true"/"false" inválidos para MQTT.
        /// Devuelve null si no hay al menos dos valores válidos.
        /// </summary>
        private static (string on, string off)? TryParseBinaryValues(string? valuesJson)
        {
            if (string.IsNullOrEmpty(valuesJson)) return null;
            try
            {
                var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(valuesJson);
                if (list == null) return null;
                var valid = list.Where(v =>
                    !v.Equals("true",  StringComparison.OrdinalIgnoreCase) &&
                    !v.Equals("false", StringComparison.OrdinalIgnoreCase)).ToList();
                return valid.Count >= 2 ? (valid[0], valid[1]) : null;
            }
            catch { return null; }
        }
    }
}
