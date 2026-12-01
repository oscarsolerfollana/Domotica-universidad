using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class HomeElementBinding
    {
        [Key]
        public Guid Id { get; set; }

        public Guid HomeElementId { get; set; }
        public HomeElement? HomeElement { get; set; }

        [Required]
        public string DevicePhysicalId { get; set; } = string.Empty;

        [Required]
        public string PropertyName { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        // Propiedad de cambio de estado: cuando el valor coincide, el elemento se considera activo/inactivo
        public bool IsStateChangeProperty { get; set; } = false;

        /// <summary>Valor que activa el estado "encendido/abierto/activo".</summary>
        public string? StateValueOn { get; set; }

        /// <summary>Operador de comparación para el estado On (=, >, <, <=, >=, !=). Por defecto "=".</summary>
        public string StateOperatorOn { get; set; } = "=";

        /// <summary>Valor que activa el estado "apagado/cerrado/inactivo".</summary>
        public string? StateValueOff { get; set; }

        /// <summary>Operador de comparación para el estado Off (=, >, <, <=, >=, !=). Por defecto "=".</summary>
        public string StateOperatorOff { get; set; } = "=";
    }
}
