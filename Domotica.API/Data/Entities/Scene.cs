using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    public class Scene
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;
    }
}
