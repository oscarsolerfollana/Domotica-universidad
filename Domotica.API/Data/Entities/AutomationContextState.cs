using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class AutomationContextState
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public string Key { get; set; } = string.Empty;

        public string? Value { get; set; }

        public string? ValueType { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
