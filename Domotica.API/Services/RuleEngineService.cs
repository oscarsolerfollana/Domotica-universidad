using System.Collections.Immutable;
using System.Text.Json;
using Domotica.API.Data;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Services;

/// <summary>
/// Motor de reglas clásicas. Evalúa triggers (dispositivo, elemento, cron, escena)
/// y ejecuta las acciones configuradas (MQTT, alerta, escena).
/// </summary>
public class RuleEngineService : IHostedService, IDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceEventBus _bus;
    private readonly IMqttService _mqtt;
    private readonly HomeModeService _homeModeService;
    private readonly SecurityStateService _security;
    private readonly IHubContext<DomoticaHub> _hub;
    private readonly ILogger<RuleEngineService> _logger;

    private static readonly JsonSerializerOptions _jsonOpts =
        new() { PropertyNameCaseInsensitive = true };

    // Cache de reglas activas: (Id, Nombre, Definición, bindings de elementos)
    private record RuleEntry(
        Guid Id,
        string Name,
        Domotica.Shared.Models.RuleDefinition Def,
        // diccionario elementId -> lista de (ieeeAddress, propertyName)
        Dictionary<string, List<(string Ieee, string Prop)>> ElementBindings);

    private ImmutableList<RuleEntry> _rules = ImmutableList<RuleEntry>.Empty;

    // Timer para triggers de tipo TimeSchedule (cron)
    private Timer? _cronTimer;
    private DateTime _lastCronCheck = DateTime.MinValue;

    // Escena actualmente activa (null = ninguna)
    private Guid? _activeSceneId;

    public RuleEngineService(
        IServiceScopeFactory scopeFactory,
        IDeviceEventBus bus,
        IMqttService mqtt,
        HomeModeService homeModeService,
        SecurityStateService security,
        IHubContext<DomoticaHub> hub,
        ILogger<RuleEngineService> logger)
    {
        _scopeFactory    = scopeFactory;
        _bus             = bus;
        _mqtt            = mqtt;
        _homeModeService = homeModeService;
        _security        = security;
        _hub             = hub;
        _logger          = logger;
    }

    // ═══════════════════════════════════════════════════════════════
    // Lifecycle
    // ═══════════════════════════════════════════════════════════════

    public async Task StartAsync(CancellationToken ct)
    {
        await ReloadRulesAsync();
        _bus.OnDeviceStateChanged += OnDeviceEvent;
        _bus.OnHomeModeChanged    += OnHomeModeEvent;

        // Comprobar triggers cron cada 30 segundos
        _cronTimer = new Timer(OnCronTick, null, TimeSpan.Zero, TimeSpan.FromSeconds(30));

        _logger.LogInformation("RuleEngineService iniciado con {Count} reglas", _rules.Count);
    }

    public Task StopAsync(CancellationToken ct)
    {
        _bus.OnDeviceStateChanged -= OnDeviceEvent;
        _bus.OnHomeModeChanged    -= OnHomeModeEvent;
        _cronTimer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    public void Dispose() => _cronTimer?.Dispose();

    // ═══════════════════════════════════════════════════════════════
    // Carga de reglas desde BD
    // ═══════════════════════════════════════════════════════════════

    private async Task ReloadRulesAsync()
    {
        await ReloadRulesInternalAsync();
    }

    /// <summary>Recarga el caché de reglas desde BD. Llamar tras crear, editar o eliminar una regla.</summary>
    public Task NotifyRulesChangedAsync() => ReloadRulesInternalAsync();

    private async Task ReloadRulesInternalAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var entities = await db.AutomationRules
            .Where(r => r.Enabled && r.Condition != null)
            .ToListAsync();

        // Cargar todos los bindings de elementos para poder mapear ElementEvent triggers
        var elementBindings = await db.Set<Data.Entities.HomeElement>()
            .Include(e => e.Bindings)
            .ToListAsync();

        var bindingMap = elementBindings.ToDictionary(
            e => e.Id.ToString(),
            e => e.Bindings
                  .Select(b => (b.DevicePhysicalId, b.PropertyName))
                  .ToList());

        var list = new List<RuleEntry>();
        foreach (var r in entities)
        {
            try
            {
                var def = JsonSerializer.Deserialize<Domotica.Shared.Models.RuleDefinition>(r.Condition!, _jsonOpts);
                if (def != null)
                    list.Add(new RuleEntry(r.Id, r.Name, def, bindingMap));
            }
            catch { /* JSON inválido, ignorar */ }
        }

        Volatile.Write(ref _rules, list.ToImmutableList());
    }

    // ═══════════════════════════════════════════════════════════════
    // Handlers de eventos
    // ═══════════════════════════════════════════════════════════════

    private async Task OnDeviceEvent(DeviceStateEvent evt)
    {
        var rules = Volatile.Read(ref _rules);
        foreach (var rule in rules)
        {
            try
            {
                bool triggered = rule.Def.Trigger.Kind switch
                {
                    TriggerKind.DeviceEvent  => EvaluateDeviceTrigger(rule.Def.Trigger, evt),
                    TriggerKind.ElementEvent => EvaluateElementTrigger(rule, evt),
                    _                               => false
                };

                if (triggered && EvaluateConditions(rule.Def.Conditions))
                {
                    _logger.LogInformation("Regla '{Name}' activada por {Device}/{Property}={Value}",
                        rule.Name, evt.FriendlyName, evt.Property, evt.Value);
                    await ExecuteActionsAsync(rule.Def.Actions, rule.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error evaluando regla '{Name}'", rule.Name);
            }
        }
    }

    private async Task OnHomeModeEvent(HomeModeChangedEvent evt)
    {
        var rules = Volatile.Read(ref _rules);
        foreach (var rule in rules)
        {
            try
            {
                // Solo reglas con trigger de tipo SceneChanged (modo de hogar)
                if (rule.Def.Trigger.Kind == TriggerKind.SceneChanged &&
                    EvaluateConditions(rule.Def.Conditions))
                {
                    _logger.LogInformation("Regla '{Name}' activada por cambio de modo {Old}->{New}",
                        rule.Name, evt.OldMode, evt.NewMode);
                    await ExecuteActionsAsync(rule.Def.Actions, rule.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error evaluando regla '{Name}' por modo", rule.Name);
            }
        }
    }

    private void OnCronTick(object? state)
    {
        var now = DateTime.Now;
        // Evitar doble disparo en el mismo minuto
        if (now.Minute == _lastCronCheck.Minute && now.Hour == _lastCronCheck.Hour
            && now.Date == _lastCronCheck.Date)
            return;

        var rules = Volatile.Read(ref _rules);
        foreach (var rule in rules)
        {
            if (rule.Def.Trigger.Kind != TriggerKind.TimeSchedule) continue;
            if (string.IsNullOrWhiteSpace(rule.Def.Trigger.Cron)) continue;

            try
            {
                if (CronMatches(rule.Def.Trigger.Cron, now) && EvaluateConditions(rule.Def.Conditions))
                {
                    _logger.LogInformation("Regla '{Name}' activada por cron '{Cron}'",
                        rule.Name, rule.Def.Trigger.Cron);
                    _ = ExecuteActionsAsync(rule.Def.Actions, rule.Name)
                        .ContinueWith(t => _logger.LogError(t.Exception,
                            "Error no controlado ejecutando acciones de regla '{Name}'", rule.Name),
                            TaskContinuationOptions.OnlyOnFaulted);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error evaluando cron de regla '{Name}'", rule.Name);
            }
        }

        _lastCronCheck = now;
    }

    // ═══════════════════════════════════════════════════════════════
    // Evaluación de triggers
    // ═══════════════════════════════════════════════════════════════

    private static bool EvaluateDeviceTrigger(Domotica.Shared.Models.Trigger trigger, DeviceStateEvent evt)
    {
        // El editor guarda IeeeAddress en DeviceId; también aceptamos FriendlyName
        bool deviceMatch = string.IsNullOrEmpty(trigger.DeviceId)
            || trigger.DeviceId == evt.DeviceId
            || trigger.DeviceId == evt.FriendlyName;

        bool propMatch = string.IsNullOrEmpty(trigger.Property)
            || trigger.Property.Equals(evt.Property, StringComparison.OrdinalIgnoreCase);

        return deviceMatch && propMatch && ValueMatches(evt.Value, trigger.Operator, trigger.Value);
    }

    private static bool EvaluateElementTrigger(RuleEntry rule, DeviceStateEvent evt)
    {
        var t = rule.Def.Trigger;
        if (string.IsNullOrEmpty(t.ElementId)) return false;

        // Buscar si el evento corresponde a algún binding del elemento seleccionado
        if (!rule.ElementBindings.TryGetValue(t.ElementId, out var bindings)) return false;

        bool matchedBinding = bindings.Any(b =>
            (b.Ieee == evt.DeviceId || b.Ieee == evt.FriendlyName) &&
            (string.IsNullOrEmpty(t.ElementProp) ||
             t.ElementProp.Equals(b.Prop, StringComparison.OrdinalIgnoreCase)));

        if (!matchedBinding) return false;

        return ValueMatches(evt.Value, t.ElementOp, t.ElementValue);
    }

    // ═══════════════════════════════════════════════════════════════
    // Evaluación de condiciones
    // ═══════════════════════════════════════════════════════════════

    private bool EvaluateConditions(List<Domotica.Shared.Models.Condition> conditions)
        => conditions.All(ConditionMatches);

    private bool ConditionMatches(Domotica.Shared.Models.Condition cond)
    {
        return cond.Kind switch
        {
            ConditionKind.TimeRange => IsInTimeRange(cond.TimeFrom, cond.TimeTo),
            ConditionKind.Scene     => EvaluateSceneCondition(cond.SceneId),
            _                      => true
        };
    }

    private bool EvaluateSceneCondition(string sceneId)
    {
        if (string.IsNullOrEmpty(sceneId)) return true;
        if (!Guid.TryParse(sceneId, out var id)) return false;
        return _activeSceneId.HasValue && _activeSceneId.Value == id;
    }

    private static bool IsInTimeRange(string? from, string? to)
    {
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return true;
        var now = TimeOnly.FromDateTime(DateTime.Now);
        if (!TimeOnly.TryParse(from, out var t0) || !TimeOnly.TryParse(to, out var t1)) return true;
        // Soporta rangos que cruzan medianoche (ej: 22:00 – 06:00)
        return t0 <= t1 ? (now >= t0 && now <= t1) : (now >= t0 || now <= t1);
    }

    // ═══════════════════════════════════════════════════════════════
    // Comparación de valores
    // ═══════════════════════════════════════════════════════════════

    private static bool ValueMatches(object value, string op, string expected)
    {
        if (string.IsNullOrEmpty(expected) || expected.Equals("any", StringComparison.OrdinalIgnoreCase))
            return true;

        if (value is bool b)
        {
            // Comparación directa con "true"/"false"
            if (expected.Equals("true",  StringComparison.OrdinalIgnoreCase)) return op == "!=" ? !b : b;
            if (expected.Equals("false", StringComparison.OrdinalIgnoreCase)) return op == "!=" ?  b : !b;

            // Semántica Z2M: contact=true → "closed", contact=false → "open"
            // state=true → "ON", occupancy=true → "detected"
            bool expVal = expected.Equals("closed",   StringComparison.OrdinalIgnoreCase)
                       || expected.Equals("detected", StringComparison.OrdinalIgnoreCase)
                       || expected.Equals("on",       StringComparison.OrdinalIgnoreCase);
            bool expFalseVal = expected.Equals("open",  StringComparison.OrdinalIgnoreCase)
                            || expected.Equals("clear", StringComparison.OrdinalIgnoreCase)
                            || expected.Equals("off",   StringComparison.OrdinalIgnoreCase);

            if (!expVal && !expFalseVal) return false; // valor desconocido
            bool expectedBool = expVal; // expFalseVal → false
            return op == "!=" ? b != expectedBool : b == expectedBool;
        }

        if (value is string s)
        {
            return op == "!="
                ? !s.Equals(expected, StringComparison.OrdinalIgnoreCase)
                :  s.Equals(expected, StringComparison.OrdinalIgnoreCase);
        }

        // Intentar convertir desde JsonElement (al deserializar desde MQTT)
        double dVal;
        if (value is System.Text.Json.JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.True)  return ValueMatches(true,  op, expected);
            if (je.ValueKind == JsonValueKind.False) return ValueMatches(false, op, expected);
            if (je.ValueKind == JsonValueKind.String) return ValueMatches(je.GetString()!, op, expected);
            if (je.ValueKind == JsonValueKind.Number && je.TryGetDouble(out dVal))
                return CompareNumeric(dVal, op, expected);
            return false;
        }

        if (value is double d) return CompareNumeric(d, op, expected);
        if (value is int    i) return CompareNumeric(i, op, expected);
        if (value is long   l) return CompareNumeric(l, op, expected);
        if (value is float  f) return CompareNumeric(f, op, expected);

        // Fallback: comparar como string
        return ValueMatches(value.ToString() ?? "", op, expected);
    }

    private static bool CompareNumeric(double d, string op, string expected)
    {
        if (!double.TryParse(expected,
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var expD))
            return false;

        return op switch
        {
            "==" => Math.Abs(d - expD) < 0.001,
            "!=" => Math.Abs(d - expD) >= 0.001,
            ">"  => d > expD,
            ">=" => d >= expD,
            "<"  => d < expD,
            "<=" => d <= expD,
            _    => false
        };
    }

    // ═══════════════════════════════════════════════════════════════
    // Ejecución de acciones
    // ═══════════════════════════════════════════════════════════════

    private async Task ExecuteActionsAsync(List<Domotica.Shared.Models.Action> actions, string ruleName)
    {
        foreach (var action in actions)
        {
            try   { await ExecuteActionAsync(action, ruleName); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error ejecutando acción en regla '{Rule}'", ruleName);
            }
        }
    }

    private async Task ExecuteActionAsync(Domotica.Shared.Models.Action action, string ruleName)
    {
        switch (action.Kind)
        {
            // ── 1. Controlar dispositivo directamente vía MQTT ──────────────
            case ActionKind.ControlDevice:
            {
                if (string.IsNullOrEmpty(action.DeviceId) || string.IsNullOrEmpty(action.Property))
                {
                    _logger.LogWarning("ControlDevice en regla '{Rule}': DeviceId o Property vacíos", ruleName);
                    break;
                }

                // Resolver FriendlyName (el editor puede haber guardado IeeeAddress o FriendlyName)
                var friendlyName = await ResolveFriendlyNameAsync(action.DeviceId);
                var topic   = $"zigbee2mqtt/{friendlyName}/set";
                var payload = JsonSerializer.Serialize(
                    new Dictionary<string, string> { [action.Property] = action.Value });

                await _mqtt.PublishAsync(topic, payload);
                _logger.LogInformation(
                    "[{Rule}] ControlDevice → {FN}.{Prop} = {Val}",
                    ruleName, friendlyName, action.Property, action.Value);
                break;
            }

            // ── 2. Alerta ───────────────────────────────────────────────────
            case ActionKind.Alert:
            {
                using var alertScope = _scopeFactory.CreateScope();
                var alertDb = alertScope.ServiceProvider.GetRequiredService<AppDbContext>();

                var alert = new Data.Entities.Alert
                {
                    Title    = action.NotifTitle,
                    Message  = action.NotifMessage,
                    Severity = action.AlertSeverity,
                    RuleName = ruleName
                };
                alertDb.Alerts.Add(alert);
                await alertDb.SaveChangesAsync();

                var dto = new AlertDto
                {
                    Id        = alert.Id,
                    Title     = alert.Title,
                    Message   = alert.Message,
                    Severity  = action.AlertSeverity,
                    RuleName  = alert.RuleName,
                    CreatedAt = alert.CreatedAt,
                    Dismissed = false
                };
                await _hub.Clients.All.SendAsync("AlertCreated", dto);

                _logger.LogInformation(
                    "[{Rule}] Alerta creada: {Title} — {Msg}",
                    ruleName, action.NotifTitle, action.NotifMessage);
                break;
            }

            // ── 4. Controlar elemento (ejecutar macro o propiedad directa) ─
            case ActionKind.ControlElement:
            {
                // Si hay MacroId, ejecutar la macro
                if (!string.IsNullOrEmpty(action.MacroId))
                {
                    await ExecuteMacroAsync(action.MacroId, ruleName);
                    break;
                }

                // Si hay ElementId + Property + Value, publicar MQTT usando los bindings del elemento
                if (!string.IsNullOrEmpty(action.ElementId) &&
                    !string.IsNullOrEmpty(action.Property)  &&
                    !string.IsNullOrEmpty(action.Value))
                {
                    await ExecuteElementPropertyAsync(action.ElementId, action.Property, action.Value, ruleName);
                    break;
                }

                _logger.LogWarning("ControlElement en regla '{Rule}': sin MacroId ni propiedad/valor", ruleName);
                break;
            }

            // ── 5. Cambiar escena ───────────────────────────────────────────
            case ActionKind.ChangeScene:
            {
                if (Guid.TryParse(action.SceneId, out var sceneGuid))
                {
                    _activeSceneId = sceneGuid;
                    await _hub.Clients.All.SendAsync("SceneActivated", action.SceneId);
                    _logger.LogInformation(
                        "[{Rule}] Escena activada → {SceneId}",
                        ruleName, action.SceneId);
                }
                else
                {
                    _logger.LogWarning("[{Rule}] ChangeScene: SceneId '{SceneId}' no es un Guid válido",
                        ruleName, action.SceneId);
                }
                break;
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // Helpers de BD
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Resuelve el FriendlyName de un dispositivo a partir de su IeeeAddress
    /// (o devuelve el mismo valor si ya es un FriendlyName / no está en BD).
    /// </summary>
    private async Task<string> ResolveFriendlyNameAsync(string deviceIdOrIeee)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var device = await db.ZigbeeDevices
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.IeeeAddress == deviceIdOrIeee
                                   || d.FriendlyName == deviceIdOrIeee);
        return device?.FriendlyName ?? deviceIdOrIeee;
    }

    /// <summary>
    /// Carga un macro de la BD y publica el comando MQTT correspondiente.
    /// </summary>
    private async Task ExecuteMacroAsync(string macroId, string ruleName)
    {
        if (!Guid.TryParse(macroId, out var macroGuid)) return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var macro = await db.Set<Data.Entities.HomeElementMacro>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == macroGuid);

        if (macro == null)
        {
            _logger.LogWarning("[{Rule}] Macro {MacroId} no encontrado", ruleName, macroId);
            return;
        }

        // DevicePhysicalId es IeeeAddress; resolver a FriendlyName para el topic MQTT
        var friendlyName = await ResolveFriendlyNameAsync(macro.DevicePhysicalId);
        var topic   = $"zigbee2mqtt/{friendlyName}/set";
        var payload = JsonSerializer.Serialize(
            new Dictionary<string, string> { [macro.PropertyName] = macro.Value });

        await _mqtt.PublishAsync(topic, payload);
        _logger.LogInformation(
            "[{Rule}] ControlElement macro '{MacroName}' → {FN}.{Prop} = {Val}",
            ruleName, macro.Name, friendlyName, macro.PropertyName, macro.Value);
    }

    // ═══════════════════════════════════════════════════════════════
    // Parser cron minimalista (5 campos: min hora día mes dow)
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Busca los bindings del elemento, localiza el que corresponde a la propiedad indicada
    /// y publica el comando MQTT en todos los dispositivos vinculados a esa propiedad.
    /// </summary>
    private async Task ExecuteElementPropertyAsync(string elementId, string propertyName, string value, string ruleName)
    {
        if (!Guid.TryParse(elementId, out var elementGuid)) return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var bindings = await db.Set<Data.Entities.HomeElementBinding>()
            .AsNoTracking()
            .Where(b => b.HomeElementId == elementGuid && b.PropertyName == propertyName)
            .ToListAsync();

        if (bindings.Count == 0)
        {
            _logger.LogWarning("[{Rule}] ControlElement: no hay bindings para elemento {Id} propiedad {Prop}",
                ruleName, elementId, propertyName);
            return;
        }

        foreach (var binding in bindings)
        {
            var friendlyName = await ResolveFriendlyNameAsync(binding.DevicePhysicalId);
            var topic   = $"zigbee2mqtt/{friendlyName}/set";
            var payload = JsonSerializer.Serialize(
                new Dictionary<string, string> { [propertyName] = value });

            await _mqtt.PublishAsync(topic, payload);
            _logger.LogInformation(
                "[{Rule}] ControlElement {FN}.{Prop} = {Val}",
                ruleName, friendlyName, propertyName, value);
        }
    }

    private static bool CronMatches(string cron, DateTime dt)
    {
        var parts = cron.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5) return false;

        return CronFieldMatches(parts[0], dt.Minute)   // minuto
            && CronFieldMatches(parts[1], dt.Hour)     // hora
            && CronFieldMatches(parts[2], dt.Day)      // día del mes
            && CronFieldMatches(parts[3], dt.Month)    // mes
            && CronFieldMatches(parts[4], (int)dt.DayOfWeek); // día de semana (0=Dom)
    }

    private static bool CronFieldMatches(string field, int value)
    {
        if (field == "*") return true;

        // Lista separada por comas
        foreach (var part in field.Split(','))
        {
            // Rango: ej "1-5"
            if (part.Contains('-'))
            {
                var range = part.Split('-');
                if (range.Length == 2
                    && int.TryParse(range[0], out var lo)
                    && int.TryParse(range[1], out var hi)
                    && value >= lo && value <= hi)
                    return true;
            }
            // Step: ej "*/5"
            else if (part.StartsWith("*/"))
            {
                if (int.TryParse(part[2..], out var step) && step > 0 && value % step == 0)
                    return true;
            }
            // Valor exacto
            else if (int.TryParse(part, out var exact) && exact == value)
            {
                return true;
            }
        }
        return false;
    }
}
