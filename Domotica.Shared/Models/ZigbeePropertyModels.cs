namespace Domotica.Shared.Models
{
    /// <summary>
    /// Propiedad real de un dispositivo derivada de definition.exposes.
    /// </summary>
    public class DevicePropertyDto
    {
        public int Id { get; set; }
        public string DeviceId { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string? Unit { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }
        public List<string>? Values { get; set; }
        public string? Category { get; set; }
        public int Access { get; set; }

        /// <summary>Configuración de visualización (puede ser null si aún no existe).</summary>
        public DevicePropertySettingsDto? Settings { get; set; }
    }

    /// <summary>
    /// Configuración editable por el usuario para una propiedad de dispositivo.
    /// </summary>
    public class DevicePropertySettingsDto
    {
        public int Id { get; set; }
        public int PropertyId { get; set; }
        public string? CustomLabel { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsPrincipal { get; set; } = false;
    }

    /// <summary>
    /// Payload para guardar los cambios de configuración de una propiedad.
    /// </summary>
    public class SavePropertySettingsRequest
    {
        public int PropertyId { get; set; }
        public string? CustomLabel { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsPrincipal { get; set; } = false;
    }

    /// <summary>
    /// Valor en tiempo real de una propiedad dinámica de un dispositivo.
    /// </summary>
    public class DevicePropertyValueDto
    {
        public string DeviceId { get; set; } = string.Empty;
        public string FriendlyName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = string.Empty;
        public string? Value { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }
}
