using Microsoft.AspNetCore.Authorization;
using Domotica.API.Data;
using Domotica.API.Data.Entities;
using Domotica.API.Services;
using Domotica.Shared.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Controllers
{
    [ApiController]
    [Route("api/alerts")]
    public class AlertsController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IHubContext<DomoticaHub> _hub;

        public AlertsController(AppDbContext db, IHubContext<DomoticaHub> hub)
        {
            _db = db;
            _hub = hub;
        }

        private static AlertDto ToDto(Alert a) => new AlertDto
        {
            Id          = a.Id,
            Title       = a.Title,
            Message     = a.Message,
            Severity    = a.Severity,
            RuleName    = a.RuleName,
            CreatedAt   = a.CreatedAt,
            Dismissed   = a.Dismissed,
            DismissedAt = a.DismissedAt
        };

        /// <summary>
        /// Obtiene alertas. Por defecto solo las activas (no descartadas).
        /// Usa ?all=true para obtenerlas todas.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] int? limit, [FromQuery] bool all = false)
        {
            var query = _db.Alerts.AsNoTracking()
                .Where(a => all || !a.Dismissed)
                .OrderByDescending(a => a.CreatedAt);

            var entities = limit.HasValue
                ? await query.Take(limit.Value).ToListAsync()
                : await query.ToListAsync();

            return Ok(entities.Select(ToDto));
        }

        /// <summary>
        /// Obtiene una alerta por Id.
        /// </summary>
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var a = await _db.Alerts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return NotFound();
            return Ok(ToDto(a));
        }

        /// <summary>
        /// Crea una nueva alerta.
        /// </summary>
        [Authorize(Roles = Roles.Administrador)]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateAlertDto dto)
        {
            var alert = new Alert
            {
                Title    = dto.Title,
                Message  = dto.Message,
                Severity = dto.Severity,
                RuleName = dto.RuleName
            };
            _db.Alerts.Add(alert);
            await _db.SaveChangesAsync();
            return CreatedAtAction(nameof(GetById), new { id = alert.Id }, ToDto(alert));
        }

        /// <summary>
        /// Descarta (cancela) una alerta por Id.
        /// </summary>
        [HttpPatch("{id:guid}/dismiss")]
        public async Task<IActionResult> Dismiss(Guid id)
        {
            var alert = await _db.Alerts.FirstOrDefaultAsync(x => x.Id == id);
            if (alert == null) return NotFound();

            alert.Dismissed   = true;
            alert.DismissedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            // Notificar a todos los clientes que la alerta ha sido descartada
            await _hub.Clients.All.SendAsync("AlertDismissed", id);

            return Ok(ToDto(alert));
        }

        /// <summary>
        /// Descarta todas las alertas activas.
        /// </summary>
        [HttpPost("dismiss-all")]
        public async Task<IActionResult> DismissAll()
        {
            var active = await _db.Alerts.Where(a => !a.Dismissed).ToListAsync();
            var now = DateTime.UtcNow;
            foreach (var a in active)
            {
                a.Dismissed   = true;
                a.DismissedAt = now;
            }
            await _db.SaveChangesAsync();

            // Notificar a todos los clientes que todas las alertas han sido descartadas
            await _hub.Clients.All.SendAsync("AllAlertsDismissed");

            return Ok(new { dismissed = active.Count });
        }

        /// <summary>
        /// Elimina definitivamente una alerta.
        /// </summary>
        [Authorize(Roles = Roles.Administrador)]
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var alert = await _db.Alerts.FirstOrDefaultAsync(x => x.Id == id);
            if (alert == null) return NotFound();
            _db.Alerts.Remove(alert);
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}
