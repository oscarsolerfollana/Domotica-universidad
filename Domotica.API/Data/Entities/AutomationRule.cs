using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class AutomationRule
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        [Required]
        public string Condition { get; set; } = string.Empty;

        [Required]
        public string Action { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        /// <summary>
        /// JSON serializado del grafo blueprint (RuleBlueprintGraph)
        /// </summary>
        public string? BlueprintJson { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }
    }
}
