using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class HomeElementMacro
    {
        [Key]
        public Guid Id { get; set; }

        public Guid HomeElementId { get; set; }
        public HomeElement? HomeElement { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        [Required]
        public string DevicePhysicalId { get; set; } = string.Empty;

        [Required]
        public string PropertyName { get; set; } = string.Empty;

        [Required]
        public string Value { get; set; } = string.Empty;
    }
}
