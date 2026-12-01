namespace Domotica.Shared.Models
{
    public enum AlertSeverity
    {
        Info,
        Warning,
        Critical
    }

    public class AlertDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public AlertSeverity Severity { get; set; } = AlertSeverity.Info;
        public string RuleName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public bool Dismissed { get; set; }
        public DateTime? DismissedAt { get; set; }
    }

    public class CreateAlertDto
    {
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public AlertSeverity Severity { get; set; } = AlertSeverity.Info;
        public string RuleName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Payload que devuelve GET api/sensors/states con los estados de todos los sensores
    /// y las alertas activas en una unica llamada al arranque.
    /// </summary>
    public class SensorsInitialDataDto
    {
        public Dictionary<string, SensorStateDto> SensorStates { get; set; } = new();
        public List<AlertDto> ActiveAlerts { get; set; } = new();
    }

    /// <summary>
    /// Estado de un sensor serializable entre API y Frontend.
    /// </summary>
    public class SensorStateDto
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public DateTime LastUpdate { get; set; }
        public long MonotonicTimestamp { get; set; }
        public Dictionary<string, object> Data { get; set; } = new();
    }

    public class AutomationRuleDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Condition { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        /// <summary>
        /// JSON serializado del grafo blueprint (RuleBlueprintGraph)
        /// </summary>
        public string? BlueprintJson { get; set; }
    }
}
