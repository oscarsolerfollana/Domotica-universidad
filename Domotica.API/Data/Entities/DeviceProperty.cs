using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domotica.API.Data.Entities
{
    /// <summary>
    /// Propiedades reales de un dispositivo, derivadas de definition.exposes de Zigbee2MQTT.
    /// Se sincroniza automáticamente al recibir zigbee2mqtt/bridge/devices.
    /// </summary>
    [Table("DeviceProperties")]
    public class DeviceProperty
    {
        [Key]
        public int Id { get; set; }

        /// <summary>IEEE address del dispositivo físico.</summary>
        [Required]
        public string DeviceId { get; set; } = string.Empty;

        /// <summary>Nombre de la propiedad MQTT (ej: "state", "temperature", "current_heating_setpoint").</summary>
        [Required]
        public string PropertyName { get; set; } = string.Empty;

        /// <summary>Etiqueta legible desde Z2M (ej: "State", "Temperature").</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Tipo de expose Z2M: binary, numeric, enum, text, composite, switch, climate, cover…</summary>
        public string Type { get; set; } = string.Empty;

        public string? Unit { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }

        /// <summary>Lista de valores posibles serializada como JSON (para enum).</summary>
        public string? ValuesJson { get; set; }

        /// <summary>Valor MQTT que representa el estado ON en propiedades binary (ej: "ON", "OPEN").</summary>
        public string? ValueOn { get; set; }

        /// <summary>Valor MQTT que representa el estado OFF en propiedades binary (ej: "OFF", "CLOSE").</summary>
        public string? ValueOff { get; set; }

        /// <summary>Valor MQTT de toggle en propiedades binary (ej: "TOGGLE").</summary>
        public string? ValueToggle { get; set; }

        /// <summary>Categoría de la propiedad (diagnostic, config, etc.) tal como la devuelve Z2M.</summary>
        public string? Category { get; set; }

        /// <summary>Máscara de acceso Z2M: 1=read, 2=write, 4=publish-only.</summary>
        public int Access { get; set; }

        // ── Navegación ──────────────────────────────────────────────────────
        [ForeignKey(nameof(DeviceId))]
        public ZigbeePhysicalDevice? Device { get; set; }

        public DevicePropertySettings? Settings { get; set; }
    }
}
