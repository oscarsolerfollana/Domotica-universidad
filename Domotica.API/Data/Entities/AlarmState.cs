using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class AlertState
    {
        [Key]
        public int Id { get; set; }

        public bool Armed { get; set; }

        public bool Triggered { get; set; }

        public string? TriggerReason { get; set; }

        public DateTime? TriggeredAtUtc { get; set; }

        public DateTime LastUpdateUtc { get; set; }
    }

}
