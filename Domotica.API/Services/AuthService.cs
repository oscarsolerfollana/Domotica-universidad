using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Domotica.API.Services;

/// <summary>Error de validación de una operación de usuarios (se devuelve como 400).</summary>
public class AuthValidationException(string message) : Exception(message);

/// <summary>
/// Clave con la que se firman los tokens JWT. Se toma de la configuración (Auth:JwtKey) o, si no
/// existe, se genera una aleatoria y se guarda en un fichero junto a la base de datos para que los
/// tokens sigan siendo válidos tras reiniciar la API.
/// </summary>
public class JwtKeyProvider
{
    public SymmetricSecurityKey Key { get; }

    public JwtKeyProvider(IConfiguration config)
    {
        var clave = config["Auth:JwtKey"];
        if (string.IsNullOrWhiteSpace(clave))
        {
            var fichero = config["Auth:JwtKeyFile"] ?? "data/jwt.key";
            if (File.Exists(fichero))
            {
                clave = File.ReadAllText(fichero).Trim();
            }
            else
            {
                clave = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fichero))!);
                File.WriteAllText(fichero, clave);
            }
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(clave);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Auth:JwtKey debe tener al menos 32 caracteres.");
        Key = new SymmetricSecurityKey(bytes);
    }
}

/// <summary>Usuarios, contraseñas y emisión de tokens (RNF06).</summary>
public class AuthService
{
    public const string Issuer = "Domotica.API";
    public const int MinPasswordLength = 8;

    private readonly AppDbContext _db;
    private readonly JwtKeyProvider _keys;
    private readonly TimeSpan _duracion;
    private readonly PasswordHasher<AppUser> _hasher = new();

    public AuthService(AppDbContext db, JwtKeyProvider keys, IConfiguration config)
    {
        _db = db;
        _keys = keys;
        _duracion = TimeSpan.FromHours(config.GetValue("Auth:TokenHours", 24 * 7));
    }

    public async Task<bool> SetupRequiredAsync() => !await _db.Users.AnyAsync();

    /// <summary>Crea el primer administrador. Solo funciona mientras no exista ningún usuario.</summary>
    public async Task<LoginResponse?> SetupAsync(LoginRequest request)
    {
        if (!await SetupRequiredAsync()) return null;
        var user = await CreateUserAsync(new CreateUserRequest
        {
            Username = request.Username, Password = request.Password, Role = Roles.Administrador
        });
        return CreateToken(user);
    }

    /// <summary>Comprueba usuario y contraseña. Devuelve null si no son correctos.</summary>
    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var nombre = request.Username.Trim();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == nombre);
        if (user == null)
        {
            // Mismo coste que con un usuario existente, para no revelar qué usuarios existen
            _hasher.VerifyHashedPassword(new AppUser(), _hashFicticio, request.Password);
            return null;
        }

        var resultado = _hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (resultado == PasswordVerificationResult.Failed) return null;
        if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _hasher.HashPassword(user, request.Password);
            await _db.SaveChangesAsync();
        }
        return CreateToken(user);
    }

    private static readonly string _hashFicticio = new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString());

    public async Task<List<UserDto>> GetUsersAsync() =>
        await _db.Users.OrderBy(u => u.Username)
            .Select(u => new UserDto { Id = u.Id, Username = u.Username, Role = u.Role })
            .ToListAsync();

    public async Task<AppUser> CreateUserAsync(CreateUserRequest request)
    {
        var nombre = request.Username.Trim();
        if (nombre.Length < 3)
            throw new AuthValidationException("El nombre de usuario debe tener al menos 3 caracteres.");
        if (!Roles.EsValido(request.Role))
            throw new AuthValidationException("El rol debe ser Administrador o Residente.");
        ValidarContrasena(request.Password);
        if (await _db.Users.AnyAsync(u => u.Username == nombre))
            throw new AuthValidationException("Ya existe un usuario con ese nombre.");

        var user = new AppUser { Id = Guid.NewGuid(), Username = nombre, Role = request.Role, CreatedAtUtc = DateTime.UtcNow };
        user.PasswordHash = _hasher.HashPassword(user, request.Password);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }

    /// <summary>Borra un usuario. No permite dejar el sistema sin administradores.</summary>
    public async Task<bool> DeleteUserAsync(Guid id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return false;
        if (user.Role == Roles.Administrador &&
            await _db.Users.CountAsync(u => u.Role == Roles.Administrador) == 1)
            throw new AuthValidationException("No se puede borrar el único administrador.");

        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return false;
        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return false;
        ValidarContrasena(request.NewPassword);
        user.PasswordHash = _hasher.HashPassword(user, request.NewPassword);
        await _db.SaveChangesAsync();
        return true;
    }

    private static void ValidarContrasena(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new AuthValidationException($"La contraseña debe tener al menos {MinPasswordLength} caracteres.");
    }

    public LoginResponse CreateToken(AppUser user)
    {
        var expira = DateTime.UtcNow.Add(_duracion);
        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Issuer,
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Role, user.Role)
            ],
            expires: expira,
            signingCredentials: new SigningCredentials(_keys.Key, SecurityAlgorithms.HmacSha256));

        return new LoginResponse
        {
            Token = new JwtSecurityTokenHandler().WriteToken(token),
            Username = user.Username,
            Role = user.Role,
            ExpiresUtc = expira
        };
    }
}
