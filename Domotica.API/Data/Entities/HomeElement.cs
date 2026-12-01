using System.ComponentModel.DataAnnotations;
using Domotica.Shared.Models;

namespace Domotica.API.Data.Entities
{
    public class HomeElement
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        public HomeElementType ElementType { get; set; }

        public Guid? CameraId { get; set; }
        public Camera? Camera { get; set; }

        public ICollection<HomeElementBinding> Bindings { get; set; } = new List<HomeElementBinding>();
        public ICollection<HomeElementMacro> Macros { get; set; } = new List<HomeElementMacro>();
    }
}
