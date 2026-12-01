using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domotica.API.Data.Entities
{
    /// <summary>
    /// Valor en tiempo real de una propiedad dinámica de un dispositivo.
    /// Se actualiza cada vez que llega un mensaje MQTT de un dispositivo.
    /// </summary>
    public class DevicePropertyValue
    {
        [Key]
        public int Id { get; set; }

        /// <summary>IEEE address del dispositivo.</summary>
        [Required]
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>Nombre de la propiedad MQTT (ej: "temperature", "state").</summary>
        [Required]
        public string PropertyName { get; set; } = string.Empty;

        /// <summary>Valor serializado como string (número, bool o string).</summary>
        public string? Value { get; set; }

        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        [ForeignKey(nameof(DeviceId))]
        public ZigbeePhysicalDevice? Device { get; set; }
    }
}
