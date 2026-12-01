using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class SensorStateHistory
    {
        [Key]
        public Guid Id { get; set; }

        public Guid DeviceId { get; set; }

        public string JsonData { get; set; } = string.Empty;

        public DateTime TimestampUtc { get; set; }
    }
}
