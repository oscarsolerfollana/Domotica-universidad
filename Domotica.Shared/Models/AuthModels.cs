namespace Domotica.Shared.Models
{
    /// <summary>Roles de la aplicación (actores del apartado 4.1.2).</summary>
    public static class Roles
    {
        public const string Administrador = "Administrador";
        public const string Residente = "Residente";

        public static bool EsValido(string? rol) => rol is Administrador or Residente;
    }

    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class LoginResponse
    {
        public string Token { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public DateTime ExpiresUtc { get; set; }
    }

    /// <summary>Indica si todavía hay que crear el primer administrador.</summary>
    public class AuthStatusDto
    {
        public bool SetupRequired { get; set; }
    }

    public class UserDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    public class CreateUserRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Role { get; set; } = Roles.Residente;
    }

    public class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }
}
