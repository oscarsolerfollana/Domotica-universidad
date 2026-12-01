using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class SensorState
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid DeviceId { get; set; }

        //public Device Device { get; set; } = null!;

        public string? JsonData { get; set; }

        public DateTime LastUpdateUtc { get; set; }
    }
}
