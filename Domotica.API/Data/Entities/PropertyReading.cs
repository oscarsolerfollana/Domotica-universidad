using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    /// <summary>
    /// Lectura histórica de una propiedad de un dispositivo (RF15).
    /// Se guarda una fila cada vez que el valor cambia.
    /// </summary>
    public class PropertyReading
    {
        [Key]
        public long Id { get; set; }

        /// <summary>IEEE address del dispositivo.</summary>
        [Required]
        public string DeviceId { get; set; } = string.Empty;

        [Required]
        public string PropertyName { get; set; } = string.Empty;

        /// <summary>Valor tal como llega de Zigbee2MQTT, como texto.</summary>
        public string Value { get; set; } = string.Empty;

        /// <summary>Valor numérico para las gráficas (booleanos como 1/0); null si no es numérico.</summary>
        public double? NumericValue { get; set; }

        public DateTime TimestampUtc { get; set; }
    }
}
