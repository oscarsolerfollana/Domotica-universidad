using System.ComponentModel.DataAnnotations;
using Domotica.Shared.Models;

namespace Domotica.API.Data.Entities
{
    public class Alert
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public string Title { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        public AlertSeverity Severity { get; set; } = AlertSeverity.Info;

        [Required]
        public string RuleName { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public bool Dismissed { get; set; } = false;

        public DateTime? DismissedAt { get; set; }
    }
}
