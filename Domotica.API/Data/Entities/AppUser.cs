using System.ComponentModel.DataAnnotations;

namespace Domotica.API.Data.Entities
{
    /// <summary>Usuario de la aplicación. La contraseña se guarda como hash (PBKDF2), nunca en claro.</summary>
    public class AppUser
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public string Username { get; set; } = string.Empty;

        [Required]
        public string PasswordHash { get; set; } = string.Empty;

        /// <summary>Administrador o Residente (ver Domotica.Shared.Models.Roles).</summary>
        [Required]
        public string Role { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }
    }
}
