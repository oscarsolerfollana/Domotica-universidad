using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class ZigbeePhysicalDevice
    {
        [Key]
        public string IeeeAddress { get; set; } = string.Empty;

        public string FriendlyName { get; set; } = string.Empty;

        public string Model { get; set; } = string.Empty;

        public string Vendor { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public DateTime PairedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
