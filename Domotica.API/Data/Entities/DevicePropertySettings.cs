using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domotica.API.Data.Entities
{
    /// <summary>
    /// Configuración editable por el usuario para la visualización de una propiedad de dispositivo.
    /// Se crea con valores por defecto al sincronizar y el usuario la puede personalizar.
    /// </summary>
    public class DevicePropertySettings
    {
        [Key]
        public int Id { get; set; }

        /// <summary>FK a DeviceProperty.</summary>
        [Column("PropertyId")]
        public int PropertyId { get; set; }

        /// <summary>Etiqueta personalizada por el usuario (override de Label en DeviceProperty).</summary>
        public string? CustomLabel { get; set; }

        /// <summary>Indica si la propiedad es la principal del dispositivo.</summary>
        public bool IsPrincipal { get; set; } = false;

        /// <summary>Indica si la propiedad es visible en la UI.</summary>
        public bool IsVisible { get; set; } = true;

        // ── Navegación ──────────────────────────────────────────────────────
        [ForeignKey(nameof(PropertyId))]
        public DeviceProperty? Property { get; set; }
    }
}
