using System.Security.Claims;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Domotica.API.Controllers
{
    /// <summary>Inicio de sesión y alta del primer administrador (RNF06).</summary>
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly AuthService _auth;

        public AuthController(AuthService auth) => _auth = auth;

        [AllowAnonymous]
        [HttpGet("status")]
        public async Task<AuthStatusDto> Status() => new() { SetupRequired = await _auth.SetupRequiredAsync() };

        /// <summary>Crea el primer administrador. Devuelve 409 si ya hay usuarios.</summary>
        [AllowAnonymous]
        [EnableRateLimiting("login")]
        [HttpPost("setup")]
        public async Task<ActionResult<LoginResponse>> Setup(LoginRequest request)
        {
            try
            {
                var r = await _auth.SetupAsync(request);
                return r == null ? Conflict(new ProblemDetails { Title = "El sistema ya tiene usuarios" }) : r;
            }
            catch (AuthValidationException ex)
            {
                return ValidationProblem(ex.Message);
            }
        }

        [AllowAnonymous]
        [EnableRateLimiting("login")]
        [HttpPost("login")]
        public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
        {
            var r = await _auth.LoginAsync(request);
            return r == null ? Unauthorized(new ProblemDetails { Title = "Usuario o contraseña incorrectos" }) : r;
        }

        [HttpPost("password")]
        public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Unauthorized();
            try
            {
                return await _auth.ChangePasswordAsync(id, request)
                    ? NoContent()
                    : ValidationProblem("La contraseña actual no es correcta.");
            }
            catch (AuthValidationException ex)
            {
                return ValidationProblem(ex.Message);
            }
        }
    }

    /// <summary>Gestión de usuarios: solo administradores.</summary>
    [ApiController]
    [Route("api/users")]
    [Authorize(Roles = Roles.Administrador)]
    public class UsersController : ControllerBase
    {
        private readonly AuthService _auth;

        public UsersController(AuthService auth) => _auth = auth;

        [HttpGet]
        public Task<List<UserDto>> GetAll() => _auth.GetUsersAsync();

        [HttpPost]
        public async Task<ActionResult<UserDto>> Create(CreateUserRequest request)
        {
            try
            {
                var u = await _auth.CreateUserAsync(request);
                return Created($"api/users/{u.Id}", new UserDto { Id = u.Id, Username = u.Username, Role = u.Role });
            }
            catch (AuthValidationException ex)
            {
                return ValidationProblem(ex.Message);
            }
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            try
            {
                return await _auth.DeleteUserAsync(id) ? NoContent() : NotFound();
            }
            catch (AuthValidationException ex)
            {
                return ValidationProblem(ex.Message);
            }
        }
    }
}
