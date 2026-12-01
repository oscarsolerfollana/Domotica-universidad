namespace Domotica.Shared.Models
{
    // ---------------------------------------------------------------
    // Interfaces de datos de condición / acción usadas en los editors
    // ---------------------------------------------------------------

    public interface IConditionData
    {
        string Field { get; set; }
        string Operator { get; set; }
        object? Value { get; set; }
    }

    public class ConditionData : IConditionData
    {
        public string Field { get; set; } = string.Empty;
        public string Operator { get; set; } = string.Empty;
        public object? Value { get; set; }
    }

    public interface IActionData
    {
        string Name { get; set; }
        Dictionary<string, object?> Parameters { get; set; }
    }

    public class ActionData : IActionData
    {
        public string Name { get; set; } = string.Empty;
        public Dictionary<string, object?> Parameters { get; set; } = new();
    }

    /// <summary>
    /// Definición de un campo disponible en el sistema
    /// </summary>
    public class FieldDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Type { get; set; } = "text"; // text, number, time, select, boolean
        public List<string> SelectOptions { get; set; } = new(); // Para campos tipo select
    }

    /// <summary>
    /// Definición de un operador de comparación
    /// </summary>
    public class OperatorDefinition
    {
        public string Value { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public List<string> CompatibleTypes { get; set; } = new(); // Tipos de campo con los que es compatible
    }

    /// <summary>
    /// Definición de una acción disponible
    /// </summary>
    public class ActionDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public List<ParameterDefinition> Parameters { get; set; } = new();
    }

    /// <summary>
    /// Definición de un parámetro de acción
    /// </summary>
    public class ParameterDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Type { get; set; } = "text"; // text, number, time, select, boolean
        public bool Required { get; set; } = true;
        public List<string> SelectOptions { get; set; } = new();
    }

    /// <summary>
    /// Configuración general del editor de reglas
    /// </summary>
    public class RuleEditorConfig
    {
        public List<FieldDefinition> AvailableFields { get; set; } = new();
        public List<OperatorDefinition> AvailableOperators { get; set; } = new();
        public List<ActionDefinition> AvailableActions { get; set; } = new();
        public List<string> AvailableTriggers { get; set; } = new();
    }

    // ===============================================================
    //  RULE EDITOR — modelos fuertemente tipados
    // ===============================================================

    public enum TriggerKind
    {
        DeviceEvent,    // 1. Evento de dispositivo
        ElementEvent,   // 2. Elemento del hogar
        TimeSchedule,   // 3. Programación horaria
        SceneChanged    // 4. Cambio de escena
    }

    public enum ConditionKind
    {
        TimeRange,      // 1. Rango horario
        Scene,          // 2. Escena activa
        ControlElement  // 3. Propiedad de elemento
    }

    public enum ActionKind
    {
        Alert,              // 1. Alerta
        ControlElement,     // 2. Controlar elemento (macro)
        ControlDevice,      // 3. Controlar dispositivo (propiedad directa)
        ChangeScene         // 4. Cambiar escena
    }

    // --- Trigger ---
    public class Trigger
    {
        public TriggerKind Kind { get; set; } = TriggerKind.DeviceEvent;

        // DeviceEvent
        public string DeviceId   { get; set; } = string.Empty;
        public string Property   { get; set; } = string.Empty;
        public string Operator   { get; set; } = "==";
        public string Value      { get; set; } = string.Empty;

        // ElementEvent
        public string ElementId      { get; set; } = string.Empty;
        public string ElementProp    { get; set; } = string.Empty;
        public string ElementOp      { get; set; } = "==";
        public string ElementValue   { get; set; } = string.Empty;

        // TimeSchedule
        public string Cron { get; set; } = string.Empty;

        // SceneChanged
        public string SceneId { get; set; } = string.Empty;
    }

    // --- Condition ---
    public class Condition
    {
        public ConditionKind Kind { get; set; } = ConditionKind.TimeRange;

        // TimeRange
        public string TimeFrom { get; set; } = string.Empty;
        public string TimeTo   { get; set; } = string.Empty;

        // Scene
        public string SceneId { get; set; } = string.Empty;

        // ControlElement
        public string ElementId    { get; set; } = string.Empty;
        public string ElementProp  { get; set; } = string.Empty;
        public string ElementOp    { get; set; } = "==";
        public string ElementValue { get; set; } = string.Empty;
    }

    // --- Action ---
    public class Action
    {
        public ActionKind Kind { get; set; } = ActionKind.Alert;

        // Alert
        public string NotifTitle   { get; set; } = string.Empty;
        public string NotifMessage { get; set; } = string.Empty;
        public AlertSeverity AlertSeverity { get; set; } = AlertSeverity.Info;

        // ControlElement
        public string ElementId { get; set; } = string.Empty;
        public string MacroId   { get; set; } = string.Empty;

        // ControlDevice
        public string DeviceId  { get; set; } = string.Empty;
        public string Property  { get; set; } = string.Empty;
        public string Value     { get; set; } = string.Empty;

        // ChangeScene
        public string SceneId { get; set; } = string.Empty;
    }

    // --- Root ---
    public class RuleDefinition
    {
        public Trigger Trigger { get; set; } = new();
        public List<Condition> Conditions { get; set; } = new();
        public List<Action> Actions { get; set; } = new();
    }

    // ===============================================================
    // CATÁLOGO DE EVENTOS DE DISPOSITIVO
    // ===============================================================

    public enum DeviceEventValueType { None, Boolean, Numeric }

    public class DeviceEventDef
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public DeviceEventValueType ValueType { get; set; }
        public List<string> BoolOptions { get; set; } = new();
    }

    public static class DeviceEventCatalog
    {
        public static readonly List<DeviceEventDef> Door = new()
        {
            new() { Id="contact",     DisplayName="Contacto",         ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"open","closed","any"} },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
            new() { Id="tamper",      DisplayName="Manipulación",     ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"true","false","any"} },
        };
        public static readonly List<DeviceEventDef> Motion = new()
        {
            new() { Id="occupancy",   DisplayName="Movimiento",       ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"detected","clear","any"} },
            new() { Id="illuminance", DisplayName="Iluminancia (lx)", ValueType=DeviceEventValueType.Numeric },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
        };
        public static readonly List<DeviceEventDef> Temperature = new()
        {
            new() { Id="temperature", DisplayName="Temperatura (°C)", ValueType=DeviceEventValueType.Numeric },
            new() { Id="humidity",    DisplayName="Humedad (%)",      ValueType=DeviceEventValueType.Numeric },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
        };
        public static readonly List<DeviceEventDef> Blind = new()
        {
            new() { Id="position",    DisplayName="Posición (%)",     ValueType=DeviceEventValueType.Numeric },
            new() { Id="state",       DisplayName="Estado",           ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"OPEN","CLOSE","STOP","any"} },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
        };
        public static readonly List<DeviceEventDef> Switch = new()
        {
            new() { Id="state",       DisplayName="Estado",           ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"ON","OFF","any"} },
            new() { Id="action",      DisplayName="Acción",           ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"single","double","hold","any"} },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
        };
        public static readonly List<DeviceEventDef> Generic = new()
        {
            new() { Id="state",       DisplayName="Estado",           ValueType=DeviceEventValueType.Boolean, BoolOptions=new(){"ON","OFF","any"} },
            new() { Id="battery",     DisplayName="Batería (%)",      ValueType=DeviceEventValueType.Numeric },
            new() { Id="link_quality",DisplayName="Señal (LQI)",      ValueType=DeviceEventValueType.Numeric },
        };

        public static List<DeviceEventDef> ForDevice(string? friendlyName, string? kind)
        {
            var name = (friendlyName ?? "").ToLower();
            if (name.Contains("door") || name.Contains("puerta") || name.Contains("contact") || name.Contains("window") || name.Contains("ventana"))
                return Door;
            if (name.Contains("motion") || name.Contains("movim") || name.Contains("pir") || name.Contains("presence"))
                return Motion;
            if (name.Contains("temp") || name.Contains("hum") || name.Contains("climate") || name.Contains("sensor"))
                return Temperature;
            if (name.Contains("blind") || name.Contains("persiana") || name.Contains("curtain") || name.Contains("shutter"))
                return Blind;
            if (name.Contains("switch") || name.Contains("button") || name.Contains("interruptor") || name.Contains("boton"))
                return Switch;
            return Generic;
        }
    }

    /// <summary>Info de dispositivo Zigbee para el editor de reglas.</summary>
    public class ZigbeeDeviceInfo
    {
        public string FriendlyName { get; set; } = string.Empty;
        public string? IeeeAddress { get; set; }
        public string? Kind { get; set; }
    }
}
