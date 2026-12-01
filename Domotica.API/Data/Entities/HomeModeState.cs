using System.ComponentModel.DataAnnotations;
using Domotica.API.Services;

namespace Domotica.API.Data.Entities
{
    public class HomeModeState
    {
        [Key]
        public int Id { get; set; }

        public HomeMode Mode { get; set; }

        public DateTime UpdatedAtUtc { get; set; }
    }

}
